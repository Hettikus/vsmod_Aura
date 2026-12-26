using Newtonsoft.Json;

namespace AuraTestProvider;

internal record Result(string Group, string Case, Mode Mode, string Outcome, string Detail, DateTimeOffset At, string Player, string Partner);

internal sealed class Run
{
    public string Group = "", Owner = "", Partner = "", Name = "", PartnerName = "", Preset = "";
    public string Token = Guid.NewGuid().ToString("N"), Prompt = "", Boot = "", Instance = "";
    public int Index, Phase, Charges;
    public long Time, OfflineSince, Remaining;
    public float Base, OtherBase;
    public bool SawDeath, Returned, Only;
    public int[]? Beacon;
    [JsonIgnore] public Scenario[] Cases => Group == "preset" ? [Suite.Preset(Preset)] : Suite.Groups[Group];
    [JsonIgnore] public Scenario Case => Cases[Index];
    public string Status() => $"{Group} {Index+1}/{Cases.Length} [{Case.Mode}] {Case.Id} — {Prompt}";
}

internal sealed class Journal
{
    public string Id = Guid.NewGuid().ToString("N");
    public DateTimeOffset Started = DateTimeOffset.UtcNow;
    public List<Result> Results = [];
    public Run? Active;
    public HashSet<string> Cleanup = [];
    public void Record(string outcome,string detail)
    {
        var r = Active!;
        Results.Add(new(r.Group,r.Case.Id,r.Case.Mode,outcome,detail,DateTimeOffset.UtcNow,r.Name,r.PartnerName));
    }
}
