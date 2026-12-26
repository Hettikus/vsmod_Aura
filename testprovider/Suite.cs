namespace AuraTestProvider;

internal enum Mode { Automatic, Guided, Manual }
internal record Scenario(string Id, Mode Mode, string Task, string? Preset = null);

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
            new("frost",Mode.Manual,"Both players should see ice bursts around the caster every 3 seconds for 20 seconds. Only the caster sees frost and blue screen edges once at the start.","frost-cast")
        ],
        ["area"] = new[]{"cuboid","column","room"}.Select(shape=>new Scenario(shape,Mode.Guided,
            $"Place the supplied {shape} beacon in a clear test area. Enter its area, wait, then follow the prompts.")).ToArray(),
        ["administration"] = [
            new("rights",Mode.Manual,"Have an ordinary player try /auratest status and /aura preview held. Verify access is denied and /aura list still works."),
            new("preferences",Mode.Manual,"Change separate IMM preferences, reconnect and verify each player retains their own settings.")
        ],
        ["stability"] = [new("session",Mode.Manual,"Observe normal gameplay through reconnects. Check server errors, duplicate HUD entries and stale bonuses.")]
    };

    // Player chat interprets angle brackets as VTML, even in command examples.
    internal const string Usage = "/auratest list | start [group] or [group/case] [partner if required] | presets | preset [name] | status | next | repeat | pass | fail [reason] | report | reset";
    internal const string NoActiveTest = "No active test. "+Usage;
    internal const string InvalidAction = "Use pass only for manual steps, fail [reason] or next to skip.";
    internal const string ManualHint = " Use /auratest pass or /auratest fail [reason].";
    internal static string ListGroups() => string.Join("\n",Groups.Select(g =>
        $"{g.Key}{(RequiresPartner(g.Key)?" [partner]":"")} — {string.Join(", ",g.Value.Select(c=>c.Id))}"));

    internal static bool RequiresPartner(string group) => group is "transfer" or "combat" or "synchronization" or "administration";
    internal static Scenario Preset(string key) => new("preset-"+key,Mode.Manual,"Observe the selected preset and record the result.",key);
}
