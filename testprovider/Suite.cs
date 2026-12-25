using Newtonsoft.Json;

namespace AuraTestProvider;

internal enum Mode { Automatic, Guided, Manual }
internal record Scenario(string Id, Mode Mode, string Task, string? Preset = null);
internal record Result(string Group, string Case, Mode Mode, string Outcome, string Detail, DateTimeOffset At, string Player, string Partner);

internal static class Suite
{
    internal static readonly Dictionary<string,Scenario[]> Groups = new()
    {
        ["automatic"] = new[]{"catalog","operation","preview","stacking","resistance","immunity","charge","coating","grant","duration","expiry"}
            .Select(id => new Scenario(id,Mode.Automatic,"Run on isolated server objects.")).ToArray(),
        ["equipment"] = [
            new("footwear", Mode.Guided, "Equip the issued commoner boots, then wait for the removal prompt.", "boots"),
            new("hand", Mode.Guided, "Select the supplied weapon in your main hand. Wait before switching away.", "weapon"),
            new("offhand", Mode.Guided, "Put the supplied stick in the offhand. Wait before removing it.", "shield"),
            new("split", Mode.Guided, "Split the four marked sticks into two stacks of two. Keep both in your inventory."),
            new("different", Mode.Manual, "Try to merge the two supplied sticks with different doses. Verify they stay separate and both tooltips retain the correct charges.")
        ],
        ["transfer"] = [new("handoff",Mode.Guided,"Equip the issued commoner boots first. Wait for instructions before transferring them.","boots")],
        ["persistence"] = [
            new("offline",Mode.Guided,"Disconnect for at least 60 seconds, then return. Avoid projectile hits."),
            new("restart",Mode.Guided,"Save and restart the server, then rejoin this world. Avoid projectile hits."),
            new("death",Mode.Guided,"Die and respawn in this test world. Check the surviving status after respawn."),
            new("chest",Mode.Guided,"Put the supplied stick in a chest, leave it there until prompted, then retrieve it.")
        ],
        ["movement"] = [
            new("step",Mode.Manual,"Walk up a two-block ledge. Check ascent speed, observer motion and rubber-banding.","high-step"),
            new("climb",Mode.Manual,"Try a ladder, then hold forward and jump against a rough wall. Verify smooth surfaces stay excluded.","wall-climber"),
            new("fall",Mode.Manual,"Try a short drop onto level ground. Check slower descent and landing corrections.","feather-falling"),
            new("smith",Mode.Manual,"Use a hammer on an anvil. Check the 1.5x swing speed and actual smithing progress.","master-smith")
        ],
        ["combat"] = [
            new("projectile",Mode.Guided,"Have your partner shoot one low-damage projectile. You should deflect it with no HP loss.","arrow-catch"),
            new("armor",Mode.Manual,"Equip the supplied body armor. Have your partner land projectile hits. Check the struck piece, wear, remaining charges and coating removal after three attempts.","armor"),
            new("fire",Mode.Manual,"Compare a controlled fire damage event with baseline. Check the reduced damage.","damage-resistance")
        ],
        ["synchronization"] = [
            new("isolation",Mode.Guided,"Leave both inventories alone while Aura checks each player's speed."),
            new("light",Mode.Manual,"Both players check the light in darkness. Only the recipient should see the buff.","emit-light"),
            new("halo",Mode.Manual,"Both check particles. Only the recipient should see the vignette. Leave and re-enter visibility range.","active-halo"),
            new("frost",Mode.Manual,"Check the initial frost and burst. Only the recipient should see the screen overlay.","frost-cast")
        ],
        ["area"] = new[]{"cuboid","column","room"}.Select(shape=>new Scenario(shape,Mode.Guided,
            $"Place the supplied {shape} beacon in a clear test area. Enter its area, wait, then follow the prompts.")).ToArray(),
        ["administration"] = [
            new("rights",Mode.Manual,"Have an ordinary player try /auratest status and /aura preview held. Verify access is denied and /aura list still works."),
            new("preferences",Mode.Manual,"Change separate IMM preferences, reconnect and verify each player retains their own settings.")
        ],
        ["stability"] = [new("session",Mode.Manual,"Observe normal gameplay through reconnects. Check server errors, duplicate HUD entries and stale bonuses.")]
    };

    internal static bool RequiresPartner(string group) => group is "transfer" or "combat" or "synchronization" or "administration";
    internal static Scenario Preset(string key) => new("preset-"+key,Mode.Manual,"Observe the selected preset and record the result.",key);
}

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
