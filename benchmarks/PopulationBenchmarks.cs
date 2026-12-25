internal static partial class Bench
{
    private const int Players = 200, Bonuses = 10, Matched = 5;
    private static readonly string[] Categories =
    [
        "walkspeed", "hungerrate", "rangedWeaponsAcc", "rangedWeaponsSpeed", "rangedWeaponsDamage",
        "meleeWeaponsDamage", "animalLootDropRate", "forageDropRate", "wildCropDropRate", "miningSpeedMul"
    ];

    // Restore gives the ten effects IDs "0" through "9". Use identical modifier keys
    // and player stat trees in the direct calls, including the base game categories.
    private static readonly string[] Keys = Enumerable.Range(0, Bonuses).Select(i => $"aura-{i}-0").ToArray();

    private sealed class PlayerGroup
    {
        internal readonly EntityPlayer[] Hosts = Enumerable.Range(0, Players).Select(_ => new EntityPlayer()).ToArray();
        internal int Writes;
        internal void CountWrites()
        {
            foreach (var host in Hosts)
                host.WatchedAttributes.RegisterModifiedListener("stats", () => Writes++);
        }

        internal void VerifyWrites(int perPlayer)
        {
            if (Writes != Players * perPlayer)
                throw new Exception($"{current}: expected {Players * perPlayer} stats notifications, got {Writes}");
        }
    }

    private static void StatControls()
    {
        foreach (bool shared in new[] {true, false})
        {
            string layout = shared ? "one-stat" : "ten-stats";
            string[] stats = shared ? Enumerable.Repeat("walkspeed", Bonuses).ToArray() : Categories;
            var definitions = stats.Select((stat, i) => Def($$"""
                {code:'bench:scaled{{i}}',duration:{type:'permanent'},operations:[
                 {type:'aura:modifyStat',stat:'{{stat}}',value:0.02,
                  scaling:{source:'watchedAttribute',key:'benchInput'} }]}
                """)).ToArray();

            foreach (string mode in new[] {"vanilla", "aura", "unchanged"})
            {
                var group = new PlayerGroup();
                var runtime = Runtime();
                foreach (var host in group.Hosts)
                {
                    host.WatchedAttributes.SetFloat("benchInput", 0.5f);
                    if (mode == "vanilla")
                    {
                        for (int i = 0; i < Bonuses; i++)
                        {
                            host.Stats.Set(stats[i], Keys[i], 0.01f);
                            // Match listener scans on stats writes without invoking Aura.
                            host.WatchedAttributes.RegisterModifiedListener("benchInput", static () => {});
                        }
                    }
                    else Restore(runtime, host, definitions);
                }
                group.CountWrites();
                bool high = false;
                void Change()
                {
                    if (mode != "unchanged") high = !high;
                    foreach (var host in group.Hosts)
                    {
                        if (mode == "vanilla")
                        {
                            for (int i = 0; i < Bonuses; i++)
                                host.Stats.Set(stats[i], Keys[i], high ? 0.02f : 0.01f);
                        }
                        else host.WatchedAttributes.SetFloat("benchInput", high ? 1f : 0.5f);
                    }
                }
                void Check()
                {
                    group.VerifyWrites(mode == "unchanged" ? 0 : Bonuses);
                    float value = high ? 0.02f : 0.01f;
                    foreach (var host in group.Hosts)
                        for (int i = 0; i < (shared ? 1 : Bonuses); i++)
                            Require(Math.Abs(host.Stats.GetBlended(stats[i]) - (1 + value * (shared ? Bonuses : 1))) < 0.00001);
                }
                Run($"statcost/{layout}/{mode}", Players, Change, () => group.Writes = 0, Check,
                    statWrites: () => group.Writes);
                runtime.Clear();
            }
        }
    }

    private static void ResistancePopulation()
    {
        var indices = Enumerable.Range(0, Bonuses).ToArray();
        var sources = indices.Select(i => i.ToString()).ToArray();
        var wards = indices.Select(i => Def($$"""
            {code:'bench:ward{{i}}',duration:{type:'permanent'},operations:[
             {type:'aura:effectResistance',tags:['resist{{i}}'],magnitude:0.5,duration:0.5}]}
            """)).ToArray();
        Definition[] Doses(string value) => indices.Select(i => Def($$"""
            {code:'bench:bonus{{i}}',duration:{type:'time',unit:'hours',value:1},
             tags:['{{(i < Matched ? "resist" : "neutral")}}{{i}}'],
             operations:[{type:'aura:modifyStat',stat:'{{Categories[i]}}',value:{{value}}}]}
            """)).ToArray();
        var low = Doses("0.01");
        var high = Doses("0.02");

        foreach (bool vanilla in new[] {true, false})
        {
            var group = new PlayerGroup();
            var runtime = Runtime();
            bool strong = false;

            static float Amount(int i, bool strong, bool protectedState) =>
                (strong ? 0.02f : 0.01f) * (protectedState && i < Matched ? 0.5f : 1f);

            foreach (var host in group.Hosts)
            {
                if (vanilla)
                {
                    foreach (int i in indices) host.Stats.Set(Categories[i], Keys[i], Amount(i, false, true));
                    continue;
                }
                Restore(runtime, host, low, now + 3600000);
                foreach (var ward in wards) Require(runtime.Apply(host, ward, ward.Code, 1, true));
            }
            group.CountWrites();

            void Replace(EntityPlayer host, int i, bool protectedState)
            {
                host.Stats.Remove(Categories[i], Keys[i]);
                host.Stats.Set(Categories[i], Keys[i], Amount(i, strong, protectedState));
            }
            void RefreshAll()
            {
                strong = !strong;
                var doses = strong ? high : low;
                foreach (var host in group.Hosts)
                    foreach (int i in indices)
                    {
                        if (vanilla) Replace(host, i, true);
                        else Require(runtime.Apply(host, doses[i], sources[i], 1, false).Outcome == ApplicationOutcome.Refreshed);
                    }
            }
            void SetWards(bool enable)
            {
                foreach (var host in group.Hosts)
                    for (int i = 0; i < Matched; i++)
                    {
                        if (vanilla) Replace(host, i, enable);
                        else if (enable) Require(runtime.Apply(host, wards[i], wards[i].Code, 1, true));
                        else Require(runtime.Remove(host, wards[i].Code));
                    }
            }
            void Verify(bool protectedState)
            {
                foreach (var host in group.Hosts)
                {
                    foreach (int i in indices)
                        Require(Math.Abs(host.Stats.GetBlended(Categories[i]) - (1 + Amount(i, strong, protectedState))) < 0.00001);
                    if (vanilla) continue;
                    var live = runtime.Inspect(host);
                    Require(live.Length == 2 * Bonuses - (protectedState ? 0 : Matched));
                    foreach (var e in live.Where(e => !e.Grant))
                    {
                        bool matched = protectedState && int.Parse(e.Source) < Matched;
                        Require(e.Count == 1 && e.Response.Magnitude == (matched ? 0.5f : 1f) &&
                            e.Rate == (matched ? 1.5 : 1) && e.Remaining(now) == (matched ? 2400000 : 3600000));
                    }
                }
                Require(runtime.Schedule.Count == (vanilla ? 0 : Players * Bonuses));
            }
            void Phase(string phase, Action work, int writes, bool removeFirst = false, bool restoreAfter = false)
            {
                void Prepare()
                {
                    if (removeFirst) SetWards(false);
                    group.Writes = 0;
                }
                int measured = 0;
                void Check()
                {
                    group.VerifyWrites(writes);
                    measured = group.Writes;
                    Verify(!restoreAfter);
                    if (restoreAfter) SetWards(true);
                }
                Run($"population/{phase}/{(vanilla ? "vanilla" : "aura")}", Players, work, Prepare, Check,
                    statWrites: () => measured);
            }

            Verify(true);
            Phase("refresh", RefreshAll, 2 * Bonuses);
            Phase("remove", () => SetWards(false), 2 * Matched, restoreAfter: true);
            Phase("reapply", () => SetWards(true), 2 * Matched, removeFirst: true);
            Phase("combined", () => { RefreshAll(); SetWards(false); SetWards(true); }, 2 * Bonuses + 4 * Matched);
            runtime.Clear();
        }
    }
}
