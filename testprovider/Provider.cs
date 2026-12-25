using Aura;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace AuraTestProvider;

public sealed class Marker : IAuraOperation
{
    private float value;
    public void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings["value"]?.Type is not (JTokenType.Integer or JTokenType.Float) ||
            !float.IsFinite(value = (float)settings["value"]!)) throw new ArgumentException("Expected a finite marker value.");
    }
    public void Activate(EffectContext c) => c.Host.Stats.Set("auratestmarker",c.Key,value*c.MagnitudeFactor,false);
    public void Deactivate(EffectContext c) => c.Host.Stats.Remove("auratestmarker",c.Key);
}

public sealed partial class Provider : ModSystem
{
    private const string Domain = "auratestprovider", Prefix = Domain+":", SaveKey = Prefix+"session-v1";
    private const string Usage = "/auratest list | start <group>[/case] [partner] | presets | preset <name> | status | next | repeat | pass | fail <reason> | report | reset";
    private readonly string boot = Guid.NewGuid().ToString("N");
    private readonly Dictionary<string,EffectSpec> presets = new();
    private ICoreServerAPI api = null!;
    private AuraSystem aura = null!;
    private Journal journal = new();
    private Run? Current => journal.Active;
    private long? listener;
    private bool ready;
    private static long Utc => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public override void Start(ICoreAPI core)
    {
        if (core is not ICoreServerAPI server) return;
        api = server;
        aura = api.ModLoader.GetModSystem<AuraSystem>()
            ?? throw new InvalidOperationException("Aura must be loaded before AuraTestProvider.");
        aura.RegisterEffectType<Marker>(Prefix+"marker");
    }

    public override void StartServerSide(ICoreServerAPI server)
    {
        var commands = server.ChatCommands;
        commands.Create("auratest").WithDescription("Run Aura tests in a disposable world")
            .RequiresPrivilege("auraadmin").WithArgs(commands.Parsers.OptionalAll("command")).HandleWith(Command);
        var events = server.Event;
        events.ServerRunPhase(EnumServerRunPhase.RunGame,Load);
        events.GameWorldSave += Save;
        events.PlayerNowPlaying += Joined;
        events.PlayerDisconnect += Left;
        events.PlayerDeath += Died;
        events.PlayerRespawn += Respawn;
        events.DidPlaceBlock += Placed;
    }

    private void Load()
    {
        using var reader = new StreamReader(typeof(Provider).Assembly.GetManifestResourceStream("presets.json")!);
        foreach (var pair in JObject.Parse(reader.ReadToEnd()))
            presets.Add(pair.Key, new EffectSpec((JObject)pair.Value!));
        var json = api.WorldManager.SaveGame.GetData<string>(SaveKey);
        if (!string.IsNullOrEmpty(json)) journal = JsonConvert.DeserializeObject<Journal>(json) ?? throw new InvalidDataException(SaveKey);
        ready = true;
        if (Current?.Group == "automatic") StartCase();
        else if (Current != null) Watch();
        api.Logger.Notification("[AuraTest] Ready with {0} presets. Use /auratest list.",presets.Count);
    }

    private void Save()
    {
        if (!ready) return;
        if (Current is {} r && r.Boot==boot && r.Case.Id is "offline" or "restart" &&
            !r.Returned && r.OfflineSince==0 && Player(r.Owner) is {} p) Snapshot(r,p);
        api.WorldManager.SaveGame.StoreData(SaveKey,JsonConvert.SerializeObject(journal));
    }

    private IEnumerable<IServerPlayer> Players => api.World.AllOnlinePlayers.OfType<IServerPlayer>();
    private IServerPlayer? Player(string uid) => uid == "" ? null : Players.FirstOrDefault(p=>p.PlayerUID==uid && p.Entity!=null);
    private static void Tell(IServerPlayer? p,string text) =>
        p?.SendMessage(GlobalConstants.GeneralChatGroup,"[AuraTest] "+text,EnumChatType.Notification);
    private void Say(Run r,string text)
    {
        api.Logger.Notification("[AuraTest] {0}",text);
        Tell(Player(r.Owner),text);
        Tell(Player(r.Partner),text);
    }

    private TextCommandResult Command(TextCommandCallingArgs args)
    {
        if (!ready) return TextCommandResult.Error("Wait for the server to enter RunGame.");
        var words = ((string?)args[0]??"").Trim().Split(' ',2,StringSplitOptions.RemoveEmptyEntries);
        string cmd=words.FirstOrDefault()?.ToLowerInvariant()??"", tail=words.ElementAtOrDefault(1)?.Trim()??"";
        var caller = args.Caller.Player as IServerPlayer;
        bool console = args.Caller.Type == EnumCallerType.Console;
        try
        {
            if (cmd=="") return TextCommandResult.Success(Usage);
            if (cmd=="list") return TextCommandResult.Success(string.Join("\n",Suite.Groups.Select(g=>
                $"{g.Key}{(Suite.RequiresPartner(g.Key)?" <partner>":"")} — {string.Join(", ",g.Value.Select(c=>c.Id))}")));
            if (cmd=="presets") return TextCommandResult.Success(string.Join(", ",presets.Keys.Order())+
                "\nUse a test world. Instant changes, teleport and health costs cannot be undone.");
            if (cmd=="report") return TextCommandResult.Success(Report());
            if (cmd=="status") return TextCommandResult.Success(Current?.Status() ?? $"Idle. {Summary()}");
            if (cmd=="reset")
            {
                if (Current is {} old) { journal.Record("Cancelled","Reset"); Clean(old); }
                journal.Active=null;
                StopWatching();
                string path=Report();
                journal=new Journal { Cleanup=journal.Cleanup };
                Save();
                return TextCommandResult.Success("Test session reset. "+path);
            }
            if (cmd is "start" or "preset")
            {
                if (Current!=null) return TextCommandResult.Error("Finish or reset the current group first. "+Current.Status());
                var parts=tail.Split(' ',2,StringSplitOptions.RemoveEmptyEntries);
                string key=parts.FirstOrDefault()?.ToLowerInvariant()??"";
                bool single=cmd=="preset";
                int index=0;
                bool oneCase=!single && key.Contains('/');
                if (oneCase)
                {
                    var path=key.Split('/',2);
                    key=path[0];
                    if (!Suite.Groups.TryGetValue(key,out var cases) ||
                        (index=Array.FindIndex(cases,c=>c.Id==path[1]))<0)
                        return TextCommandResult.Error("Unknown group or case. Use /auratest list.");
                }
                if (single ? !presets.ContainsKey(key) : !Suite.Groups.ContainsKey(key))
                    return TextCommandResult.Error(single?"Use /auratest presets.":"Use /auratest list.");
                if ((single || key!="automatic") && caller?.Entity==null)
                    return TextCommandResult.Error("Start this scenario in game as a player.");
                var other=parts.Length==2 ? Players.FirstOrDefault(p=>string.Equals(p.PlayerName,parts[1].Trim(),StringComparison.OrdinalIgnoreCase)) : null;
                if ((parts.Length==2 || !single && Suite.RequiresPartner(key)) &&
                    (other?.Entity==null || other.PlayerUID==caller?.PlayerUID))
                    return TextCommandResult.Error("Specify a different online player by name.");
                journal.Active=new Run {Group=single?"preset":key, Preset=single?key:"", Index=index, Only=oneCase,
                    Owner=caller?.PlayerUID??"", Name=caller?.PlayerName??"Console",
                    Partner=other?.PlayerUID??"", PartnerName=other?.PlayerName??""};
                StartCase();
                return TextCommandResult.Success(Current?.Status()??Summary());
            }
            if (Current is not {} r) return TextCommandResult.Error("No active test. "+Usage);
            if (!console && caller?.PlayerUID!=r.Owner) return TextCommandResult.Error("Only the session owner or server console can advance this test.");
            if (cmd=="repeat")
            {
                journal.Record("Retried",r.Prompt);
                Clean(r);
                StartCase();
            }
            else if (cmd=="next") Finish("Skipped",r.Prompt);
            else if (cmd=="fail" && tail.Length>0) Finish("Failed",tail[..Math.Min(tail.Length,500)]);
            else if (cmd=="pass" && r.Case.Mode==Mode.Manual) Finish("Passed","Confirmed by operator.");
            else return TextCommandResult.Error("Use pass only for manual steps, fail <reason> or next to skip.");
            return TextCommandResult.Success(Current?.Status()??Summary());
        }
        catch (Exception e) { api.Logger.Error("[AuraTest] {0}",e); return TextCommandResult.Error(e.Message); }
    }

    private void StartCase()
    {
        var r=Current!;
        r.Token=Guid.NewGuid().ToString("N");
        r.Phase=0; r.OfflineSince=0; r.SawDeath=r.Returned=false; r.Instance=""; r.Boot=boot;
        r.Prompt=r.Case.Task;
        try
        {
            if (r.Group=="automatic") { Automatic(r); return; }
            var p=Player(r.Owner);
            var peer=Player(r.Partner);
            if (p==null || r.Partner!="" && peer==null) throw new InvalidOperationException("Participants must be online.");
            Prepare(r,p,peer);
            if (r.Case.Mode==Mode.Manual) r.Prompt+=" Use /auratest pass or /auratest fail <reason>.";
            Say(r,r.Status());
            Watch();
            Save();
        }
        catch (Exception e) { Finish("Failed",e.Message); }
    }

    private void Finish(string outcome,string detail)
    {
        var r=Current!;
        journal.Record(outcome,detail);
        Say(r,$"{outcome} — {r.Case.Id}. {detail}");
        Clean(r);
        if (!r.Only && ++r.Index < r.Cases.Length) { StartCase(); return; }
        journal.Active=null;
        StopWatching();
        Save();
        Say(r,Summary());
        try { Say(r,Report()); }
        catch (Exception e) { api.Logger.Error("[AuraTest] Report failed: {0}",e); }
    }

    private string Summary() => journal.Results.Count==0 ? "No recorded results." :
        string.Join(", ",journal.Results.GroupBy(x=>x.Outcome).Select(g=>$"{g.Count()} {g.Key}"));

    private string Report()
    {
        string folder=api.GetOrCreateDataPath("AuraTestReports");
        string file=Path.Combine(folder,journal.Id);
        var versions = new SortedDictionary<string,string>();
        foreach (var mod in api.ModLoader.Mods)
            if (mod.Info is { ModID: { } modId } info) versions[modId]=info.Version ?? "unknown";
        var server = File.Exists(Path.Combine(AppContext.BaseDirectory,".stratum-patched-files")) ?
            "Stratum "+File.ReadAllText(Path.Combine(AppContext.BaseDirectory,".stratum-patched-files")).Trim() : "Vintage Story";
        var report=new { server, game=GameVersion.LongGameVersion, mods=versions, journal.Started,
            exported=DateTimeOffset.UtcNow, active=Current?.Status(), summary=Summary(), results=journal.Results };
        File.WriteAllText(file+".json",JsonConvert.SerializeObject(report,Formatting.Indented,new StringEnumConverter()));
        File.WriteAllLines(file+".txt",new[] {server+" / "+report.game, string.Join(", ",versions.Select(k=>$"{k.Key} {k.Value}")),
            $"Started {journal.Started:u}",Summary(),report.active??"Complete"}.Concat(journal.Results.Select(x=>
            $"{x.At:u} {x.Group}/{x.Case} [{x.Mode}] {x.Player} {x.Partner} — {x.Outcome} — {x.Detail}")));
        return $"Reports saved in AuraTestReports/{journal.Id} (.txt and .json).";
    }

    public override void Dispose()
    {
        if (api==null) return;
        StopWatching();
        ready=false;
        var events=api.Event;
        events.GameWorldSave -= Save;
        events.PlayerNowPlaying -= Joined;
        events.PlayerDisconnect -= Left;
        events.PlayerDeath -= Died;
        events.PlayerRespawn -= Respawn;
        events.DidPlaceBlock -= Placed;
    }
}
