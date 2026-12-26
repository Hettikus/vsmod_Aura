using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using static Aura.CommandDiagnostics;

namespace Aura;

public sealed partial class AuraSystem
{
    internal const string AdminPrivilege = "auraadmin";
    private readonly HashSet<Entity> debugTargets = new();
    // Vintage Story parses angle brackets in help and error replies as VTML tags.
    internal static IReadOnlyDictionary<string,string> CommandUsage { get; } = new Dictionary<string,string>
    {
        ["list"]="[optional target]", ["info"]="[id] [optional target]", ["types"]="[all|operation]", ["patches"]="[optional group]",
        ["equipment"]="[optional target]", ["stats"]="[optional target]", ["resistances"]="[optional target]",
        ["conditions"]="[id] [optional target]", ["cycles"]="[optional target]", ["attribute"]="[source] [key] [optional target]",
        ["remove"]="[id] [optional target]", ["enable"]="[id] [optional target]", ["disable"]="[id] [optional target]",
        ["clear"]="all|tag [tag]|code [code]|mod [domain] [optional target]",
        ["cleanse"]="[tags|-] [optional target]", ["duration"]="add|set|multiply [id] [value] [optional target] | permanent [id] [optional target]",
        ["preview"]="held|link [optional target] | json [optional target] [json]",
        ["applyjson"]="[optional target] [json]", ["validatejson"]="[json]",
        ["held"]="attributes | collectible | add [optional id] [json] | apply [id] [optional target] | remove [id] | clear | charges [id] [amount] | duration [id] [time]",
        ["status"]="", ["schedule"]="[reset]", ["watched"]="[reset]", ["debug"]="[optional target]"
    };

    private static string Pop(ref string input)
    {
        int split = input.IndexOf(' ');
        string token = split < 0 ? input : input[..split];
        input = split < 0 ? "" : input[(split+1)..].TrimStart();
        if (token.Length == 0) throw new ArgumentException("Missing argument");
        return token;
    }

    private static void End(string input)
    {
        if (input.Length != 0) throw new ArgumentException("Unexpected arguments");
    }

    private static double Number(string value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
            ? number : throw new ArgumentException("Expected a finite number");

    internal static long ParseDuration(string text, Func<Calendar> calendar, bool signed = false)
    {
        int split = text.Length;
        while (split > 0 && char.IsLetter(text[split-1])) split--;
        string unit = text[split..] switch
        {
            "" or "ms" or "milliseconds" => "milliseconds",
            "s" or "seconds" => "seconds", "m" or "minutes" => "minutes", "h" or "hours" => "hours",
            "gh" or "gameHours" => "gameHours", "gd" or "gameDays" => "gameDays",
            "gm" or "gameMonths" => "gameMonths", "gy" or "gameYears" => "gameYears",
            _ => throw new ArgumentException("Expected ms, s, m, h, gh, gd, gm or gy")
        };
        double value = Number(text[..split]);
        if (value < 0 && !signed) throw new ArgumentException("Only add accepts negative time");
        if (value == 0) return 0;
        var period = new Period(Math.Abs(value), unit);
        return Math.Sign(value) * period.Resolve(unit.StartsWith("game",StringComparison.Ordinal) ? calendar() : default);
    }

    private Entity Target(Caller caller, string token, bool admin)
    {
        if (token is "" or "@self")
            return (caller.Type == EnumCallerType.Player ? caller.Entity : null) ?? throw new ArgumentException("Specify a player name or #entityId");
        if (!admin) throw new ArgumentException("You can inspect only yourself");
        if (token.Contains(' ')) throw new ArgumentException("Expected one target");
        if (token == "@look")
            return caller.Player?.CurrentEntitySelection?.Entity ?? throw new ArgumentException("Look at an entity first");
        if (long.TryParse(token.TrimStart('#'),out long id))
            return server.World.GetEntityById(id) ?? throw new ArgumentException("Entity is not loaded");
        return server.World.AllOnlinePlayers.FirstOrDefault(p =>
            string.Equals(p.PlayerName,token.TrimStart('@'),StringComparison.OrdinalIgnoreCase))?.Entity
            ?? throw new ArgumentException("No online player with that name");
    }

    private static ItemSlot Held(Entity target) =>
        target is EntityPlayer player && player.Player?.InventoryManager?.ActiveHotbarSlot is { Itemstack: not null } slot
            ? slot : throw new ArgumentException("Target needs an item in the active hotbar slot");

    private void RequireTesting()
    {
        if (!testingEnabled) throw new InvalidOperationException("Testing commands are off. Turn on EnableTestingCommands in Aura server settings.");
    }

    internal TextCommandResult RunCommand(Caller caller, string command, string input)
    {
        if (!initialized || disposed) return TextCommandResult.Error("Wait until the world is loaded.");
        bool auraAdmin = caller.HasPrivilege(AdminPrivilege);
        if (command == "preview" && !auraAdmin) return TextCommandResult.Error("Requires auraadmin.");
        bool admin = auraAdmin || caller.HasPrivilege(Privilege.controlserver);
        if (!admin && command is not ("list" or "info")) return TextCommandResult.Error("Requires auraadmin.");
        try
        {
            input = input.Trim();
            int page = 1;
            if (input.StartsWith("--page=",StringComparison.Ordinal))
            {
                if (!int.TryParse(Pop(ref input)[7..],out page) || page < 1) throw new ArgumentException("Invalid page");
                if (command is not ("list" or "info" or "types" or "patches" or "equipment" or "stats" or "resistances" or "conditions"
                    or "cycles" or "attribute" or "preview" or "held" or "watched") || (command=="watched" && input!="") || (command=="held" && input is not ("" or "attributes" or "collectible")))
                    throw new ArgumentException("Pages are for inspection only");
            }
            var output = Execute(caller,admin,command,input);
            const int size=1400;
            int pages = Math.Max(1,(output.Length+size-1)/size);
            if (page>pages) throw new ArgumentException($"Only {pages} pages");
            if (pages>1) output = output[((page-1)*size)..Math.Min(page*size,output.Length)] +
                $"\nPage {page}/{pages}. Put --page=N immediately after /aura {command}.";
            return TextCommandResult.Success(output);
        }
        catch (AuraValidationException ex)
        {
            return TextCommandResult.Error(ex.Message);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or InvalidOperationException or OverflowException or JsonException)
        {
            return TextCommandResult.Error($"{ex.Message}\n/aura {command} {CommandUsage[command]}");
        }
        catch (Exception ex)
        {
            LogError(ex);
            return TextCommandResult.Error("Aura command failed. See the server log.");
        }
    }

    internal static string HeldPreview(EffectStorage storage, Entity target, bool link)
    {
        var lines = storage.PreviewKeys().Select(id => DescribePreview(id, target,
            link ? storage.PreviewLink(id, target, "aura:preview-" + id, details:true) :
                storage.PreviewApply(id, target, "aura:preview-" + id, details:true))).ToArray();
        return lines.Length == 0 ? "No stored effects" : string.Join("\n",lines);
    }

    private static string DescribePreview(string code, Entity target, EffectApplicationPreview p)
    {
        var lines = new List<string>
        {
            $"{code} -> #{target.EntityId} | Can apply: {p.CanApply} | Complete: {p.IsComplete}",
            $"Outcome: {p.Outcome} | Failure: {p.Failure} {p.CustomReason} | Suppressed: {p.Suppressed}",
            $"Stacks: {p.StackCount}/{p.StackLimit} -> {p.ResultingStackCount} | Replaced: {p.ReplacedCount} | Suppressed others: {p.SuppressedCount}",
            $"Magnitude: {p.MagnitudeMultiplier:G5} | Duration rate: {p.DurationRate:G5}"
        };
        if (p.BaseDurationMs != null) lines.Add($"Duration: {p.BaseDurationMs} ms -> {p.EffectiveDurationMs} ms");
        if (p.Details?.FailedConditionIndex is int index) lines.Add($"Failed condition: {index}");
        if (p.Details?.BlockingStackTag is string tag) lines.Add($"Blocking tag: {tag}");
        if (p.Hit is {} h) lines.Add($"Chance: {h.Chance:P1} | Cooldown: {h.CooldownMs} ms | Remaining: {h.CooldownRemainingMs} ms | Charges: {h.RemainingCharges?.ToString() ?? "unlimited"}");
        lines.AddRange(p.Values.Select(v => $"{v.Type} {v.Parameter}: {v.Value:G6}"));
        return string.Join("\n",lines);
    }

    private string Execute(Caller caller, bool admin, string command, string args)
    {
        if (command is not ("clear" or "remove" or "uninstall" or "held")) return ExecuteCore(caller,admin,command,args);
        bool previous = runtime.Administrative;
        runtime.Administrative = true;
        try { return ExecuteCore(caller,admin,command,args); }
        finally { runtime.Administrative = previous; }
    }

    private string ExecuteCore(Caller caller, bool admin, string command, string args)
    {
        Entity Resolve(string token) => Target(caller,token,admin);
        var now = runtime.Time;
        switch (command)
        {
            case "status":
                End(args);
                return runtime.Status()+$"\nTesting {testingEnabled}, timing {runtime.Schedule.Timing!=null}";
            case "watched":
                if (args is not ("" or "reset")) throw new ArgumentException("Expected reset or no arguments");
                if (watchedDiagnostics == null) return "Watched diagnostics off. Enable watched attribute diagnostics in Aura server Debug.";
                if (args == "") return watchedDiagnostics.Inspect();
                watchedDiagnostics.Reset();
                return "Watched diagnostics reset.";
            case "schedule":
                if (args is not ("" or "reset")) throw new ArgumentException("Expected reset or no arguments");
                return runtime.ScheduleReport(args=="reset");
            case "patches": return GameHooks.Patches.Describe(args);
            case "types":
            {
                static string Describe(OperationCapability entry) => $"{entry.Code} {entry.State}" +
                    (entry.Reason == null ? "" : $" ({entry.Reason})") +
                    (entry.ClientIntegration == null ? "" : $" [client integration: {entry.ClientIntegration}]");
                if (args.Length == 0) return string.Join(", ",catalog.RegisteredTypes);
                if (args == "all") return $"Polling: {IsPollingEnabled}\n" +
                    string.Join("\n", GetOperationCapabilities().Select(Describe));
                if (args.Contains(' ')) throw new ArgumentException("Expected one qualified operation code");
                return Describe(GetOperationCapability(args));
            }
            case "preview":
            {
                string mode = Pop(ref args);
                if (mode == "json")
                {
                    RequireTesting();
                    var previewTarget = Resolve(args.StartsWith('{') ? "" : Pop(ref args));
                    var spec = EffectSpec.Parse(args);
                    var def = catalog.Compile(spec);
                    var result = def.IsItem ? Storage(Held(previewTarget)).PreviewApplication(spec, details:true).Prediction :
                        runtime.Preview(previewTarget, def, "aura:preview", 1, false, true);
                    return DescribePreview(spec.Code, previewTarget, result);
                }
                if (mode is not ("held" or "link")) throw new ArgumentException("Expected held, link or json");
                var recipient = Resolve(args);
                return HeldPreview(Storage(Held(Resolve(""))), recipient, mode == "link");
            }
            case "validatejson":
            case "applyjson":
            {
                RequireTesting();
                var token = command=="applyjson" && !args.StartsWith('{') ? Pop(ref args) : "";
                if (command=="validatejson") return "Valid specification "+ValidateJson(args).Code;
                var spec = EffectSpec.Parse(args);
                var entity = Resolve(token);
                bool applied = ApplyDirect(entity,spec,"aura:test-"+Guid.NewGuid().ToString("N"));
                return Accepted(applied,$"Applied {spec.Code} to #{entity.EntityId}");
            }
            case "held": return HeldCommand(Held(Resolve("")),args,Resolve);
            case "attribute":
            {
                string source = Pop(ref args), key = Pop(ref args);
                var entity = Resolve(args);
                return CommandDiagnostics.Attribute(entity,source is "stackAttribute" or "collectibleAttribute"
                    ? Held(entity).Itemstack : null,source,key);
            }
            case "clear":
            {
                string mode = Pop(ref args);
                string filter = mode=="all" ? "" : Pop(ref args);
                var entity = Resolve(args);
                int removed = mode switch
                {
                    "all" => RemoveAll(entity),
                    "tag" => RemoveByTag(entity, filter),
                    "code" => RemoveByCode(entity, filter),
                    "mod" => RemoveByDomain(entity, filter),
                    _ => throw new ArgumentException("Expected all, tag, code or mod")
                };
                return $"Removed {removed} applied effects from #{entity.EntityId}";
            }
            case "cleanse":
            {
                string tags = args.Length==0 || args[0] is '@' or '#' ? "-" : Pop(ref args);
                var entity = Resolve(args);
                return $"Cleansed {Cleanse(entity,tags=="-" ? null : tags.Split(','))} effects from #{entity.EntityId}";
            }
        }

        string action = command=="duration" ? Pop(ref args) : "";
        string id = command is "duration" or "info" or "remove" or "enable" or "disable" or "conditions" ? Pop(ref args) : "";
        string value = command=="duration" && action!="permanent" ? Pop(ref args) : "";
        var target = Resolve(args);
        var entries = runtime.Inspect(target);
        switch (command)
        {
            case "list": return Lines(entries.Select(e=>Summary(e,now)),"No effects.");
            case "cycles": return Lines(Effects.Cycles(entries),"No circular groups.");
            case "resistances": return Defenses(entries,now);
            case "stats": return Stats(target);
            case "equipment": return Equipment(target,entries);
            case "debug":
                bool enabled = debugTargets.Add(target);
                if (!enabled) debugTargets.Remove(target);
                return $"Lifecycle logging for #{target.EntityId} {(enabled ? "on" : "off")}";
        }
        var effect = entries.FirstOrDefault(e=>e.Id==id || e.CommandId.ToString(CultureInfo.InvariantCulture)==id)
            ?? throw new ArgumentException("Unknown instance. Check /aura list");
        switch (command)
        {
            case "info": return Info(effect,now,admin,runtime.Count(target,effect.Definition.Code));
            case "conditions": return runtime.Conditions(effect);
            case "remove": return Accepted(RemoveInstance(target,effect.Id),"Removed "+effect.Definition.Code);
            case "enable":
            case "disable":
                if (!effect.Grant) throw new ArgumentException("Only grants can be enabled or disabled");
                return Accepted(SetEnabled(target,effect.Source,command=="enable"),"Updated "+effect.Definition.Code);
            case "duration":
                bool ok = action switch
                {
                    "add" => AddDuration(target,effect.Id,ParseDuration(value,GetCalendar,true)),
                    "set" => SetDuration(target,effect.Id,ParseDuration(value,GetCalendar)),
                    "multiply" => MultiplyDuration(target,effect.Id,Number(value)),
                    "permanent" => SetDuration(target,effect.Id,null),
                    _ => throw new ArgumentException("Unknown duration action")
                };
                return Accepted(ok, "Updated "+effect.Definition.Code+(effect.Link!=null ? " and its shared storage deadline" : ""));
            default: throw new ArgumentException("Unknown command");
        }
    }

    private static string Accepted(bool success,string message) =>
        success ? message : throw new InvalidOperationException("Aura rejected the operation");

    private string Equipment(Entity target, Effect[] entries)
    {
        if (target is not EntityPlayer player || player.Player?.InventoryManager?.GetOwnInventory(GlobalConstants.characterInvClassName) is not {} inv)
            throw new ArgumentException("Target needs a character inventory");
        var lines = new List<string>();
        for (int i=0;i<inv.Count;i++)
        {
            var slot = inv[i];
            if (slot?.Itemstack is not {} stack || !stack.Attributes.HasAttribute(EffectStorage.Key)) continue;
            foreach (var stored in Storage(slot).List())
            {
                var links = entries.Where(e=>ReferenceEquals(e.Link?.Owner,stack.Attributes) && e.Link?.Id==stored.Id)
                    .Select(e=>Summary(e,runtime.Time));
                lines.Add($"Slot {i} {stack.Collectible.Code} {Stored(stored,runtime.Time)} {string.Join(", ",links)}");
            }
        }
        return Lines(lines);
    }

    internal string HeldCommand(ItemSlot slot, string args, System.Func<string,Entity> resolve)
    {
        var stack = slot.Itemstack ?? throw new ArgumentException("Empty slot");
        var storage = Storage(slot);
        if (args.Length==0) return Lines(storage.List().Select(s=>Stored(s,runtime.Time)),"No stored effects.");
        string action = Pop(ref args);
        switch (action)
        {
            case "attributes": End(args); return stack.Attributes.ToJsonToken();
            case "collectible": End(args); return stack.Collectible.Attributes?.Token?.ToString(Formatting.None) ?? "{}";
            case "clear":
                End(args);
                int removed=0;
                foreach (var e in storage.List()) if (storage.Remove(e.Id)) removed++;
                return $"Removed {removed} stored effects.";
            case "add":
                RequireTesting();
                string? key = args.StartsWith('{') ? null : Pop(ref args);
                var spec = EffectSpec.Parse(args);
                storage.Add(key ?? spec.Code,spec);
                return "Stored "+(key ?? spec.Code);
        }
        string id = Pop(ref args);
        var entry = storage.Get(id) ?? throw new ArgumentException("Unknown storage ID");
        switch (action)
        {
            case "apply":
                RequireTesting();
                return Accepted(storage.Apply(id,resolve(args),"aura:test-"+Guid.NewGuid().ToString("N")),"Applied "+entry.Spec.Code);
            case "remove":
                End(args);
                return Accepted(storage.Remove(id),"Removed "+id);
            case "charges":
                storage.Set(entry with { Charges = args=="unlimited" ? null : Number(args) });
                return "Updated charges for "+id;
            case "duration":
                return Accepted(storage.SetDuration(id,args=="permanent" ? null : ParseDuration(args,GetCalendar)),"Updated timer for "+id);
            default: throw new ArgumentException("Unknown held item action");
        }
    }
}
