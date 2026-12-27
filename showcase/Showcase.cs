using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace AuraShowcase;

public sealed class Showcase : ModSystem
{
    internal const string Domain = "aurashowcase";
    internal const string Help = "/aurashow reel | fire | streams | ward | frost | hunt | echo | climb | hud | ghost | deflect\n" +
        "Optional take count 1-5, e.g. /aurashow fire 3. Use /aurashow stop to clear.";
    private static readonly string[] Reel = ["fire", "streams", "ward"];
    private readonly Dictionary<string,long> pending = new();
    private ICoreServerAPI api = null!;
    private AuraSystem aura = null!;
    private Dictionary<string,EffectSpec> effects = null!;

    internal static Dictionary<string,EffectSpec> Load(AuraSystem system)
    {
        using var reader = new StreamReader(typeof(Showcase).Assembly.GetManifestResourceStream("scenes.json")!);
        var scenes = new Dictionary<string,EffectSpec>();
        foreach (var pair in JObject.Parse(reader.ReadToEnd()))
        {
            var spec = new EffectSpec((JObject)pair.Value!);
            if (spec.Code != Domain + ":" + pair.Key) throw new InvalidDataException(pair.Key);
            system.Validate(spec, Domain);
            scenes.Add(pair.Key, spec);
        }
        return scenes;
    }

    public override void StartServerSide(ICoreServerAPI api)
    {
        this.api = api;
        aura = api.ModLoader.GetModSystem<AuraSystem>() ?? throw new InvalidOperationException("Aura is required.");
        effects = Load(aura);
        api.Event.PlayerDisconnect += Cancel;
        api.Event.PlayerDeath += Died;
        api.Event.PlayerNowPlaying += Clear;
        var commands = api.ChatCommands;
        commands.Create("aurashow").WithDescription("Play short Aura scenes on yourself.")
            .RequiresPrivilege("auraadmin").WithArgs(commands.Parsers.OptionalAll("scene")).HandleWith(Command);
    }

    // One callback per player, scheduled only when there is another cue to play.
    internal record struct Cue(int Second, string Key);
    internal static Queue<Cue>? Plan(string name, int takes)
    {
        if (takes is < 1 or > 5) return null;
        string[] shots = name switch
        {
            "reel" => Reel,
            "fire" or "streams" or "ward" or "frost" or "hunt" or "echo" or "climb" or "hud" or "ghost" or "deflect" => [name],
            _ => []
        };
        if (shots.Length == 0) return null;
        var plan = new Queue<Cue>();
        int start = 6;
        for (int i = 0; i < takes; i++)
        foreach (var shot in shots)
        {
            if (shot == "hud")
            {
                plan.Enqueue(new(start, "stride"));
                plan.Enqueue(new(start + 1, "guard"));
                plan.Enqueue(new(start + 2, "stride"));
                plan.Enqueue(new(start + 3, "chill"));
                plan.Enqueue(new(start + 4, "stride"));
            }
            else plan.Enqueue(new(start, shot));
            start += 15;
        }
        return plan;
    }

    private TextCommandResult Command(TextCommandCallingArgs args)
    {
        var words = ((string?)args[0] ?? "").ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || words[0] is "help" or "list") return TextCommandResult.Success(Help);
        if (args.Caller.Player is not IServerPlayer player || player.Entity == null)
            return TextCommandResult.Error("Use /aurashow in player chat.");
        if (words is ["stop"])
        {
            Clear(player);
            return TextCommandResult.Success("Showcase cleared.");
        }
        int takes = 1;
        if (words.Length > 2 || (words.Length == 2 && !int.TryParse(words[1], out takes)) ||
            Plan(words[0], takes) is not { } plan) return TextCommandResult.Error(Help);
        if (!player.Entity.Alive) return TextCommandResult.Error("Respawn first.");
        Clear(player);
        Schedule(player, plan, 0);
        return TextCommandResult.Success($"Aura — {words[0]} x{takes} in 6 seconds.");
    }

    private void Schedule(IServerPlayer player, Queue<Cue> plan, int previous)
    {
        var uid = player.PlayerUID;
        var cue = plan.Dequeue();
        long callback = 0;
        callback = api.Event.RegisterCallback(_ =>
        {
            if (!pending.TryGetValue(uid, out var current) || current != callback) return;
            pending.Remove(uid);
            if (player.Entity is not { Alive:true } target) return;
            var result = aura.ApplyDirect(target, effects[cue.Key], $"{Domain}:take-{cue.Second}");
            if (!result.Success || result.Suppressed)
            {
                Clear(player);
                var reason = result.Suppressed ? "suppressed" : result.Failure.ToString();
                player.SendMessage(GlobalConstants.GeneralChatGroup,$"Aura — {cue.Key} {reason}.",EnumChatType.Notification);
                return;
            }
            if (plan.Count > 0) Schedule(player, plan, cue.Second);
        }, (cue.Second - previous) * 1000);
        pending[uid] = callback;
    }

    private void Cancel(IServerPlayer player)
    {
        if (pending.Remove(player.PlayerUID, out long id)) api.Event.UnregisterCallback(id);
    }

    private void Clear(IServerPlayer player)
    {
        Cancel(player);
        if (player.Entity != null) aura.RemoveByDomain(player.Entity, Domain);
    }

    private void Died(IServerPlayer player, DamageSource source) => Cancel(player);

    public override void Dispose()
    {
        if (api == null) return;
        api.Event.PlayerDisconnect -= Cancel;
        api.Event.PlayerDeath -= Died;
        api.Event.PlayerNowPlaying -= Clear;
        foreach (var id in pending.Values) api.Event.UnregisterCallback(id);
        pending.Clear();
    }
}
