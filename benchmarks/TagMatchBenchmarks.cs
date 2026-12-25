internal static partial class Bench
{
    // Keep an ordinary grant active without changing the vanilla stat tree.
    private sealed class PassiveOp : IAuraOperation
    {
        public void Configure(JObject settings, bool periodic) { }
    }

    private static void MixCases() => PopulationCases(false);

    private static void PopulationCases(bool profile)
    {
        foreach (var (ordinary, providers) in new[] { (0,0), (5,0), (0,5), (10,0), (5,5), (0,10) })
            MeasureApplications(ordinary, providers, mix: true, profile: profile);
    }

    private static void TagMatchCases()
    {
        foreach (int providers in new[] { 10, 5, 0 })
            MeasureApplications(0, providers, mix: false);
    }

    private static void PreloadGrants(Effects runtime, EntityPlayer host, int existing, int providers, bool mix)
    {
        for (int i = 0; i < existing; i++)
        {
            string code = mix ? $"bench:prior{i}" : $"bench:ward{i}";
            string tagsField = mix ? $"tags:['existing{i}']," : "";
            string operation = i < providers
                ? $"{{type:'aura:effectResistance',tags:['resist{i}'],magnitude:0.5,duration:0.5}}"
                : "{type:'bench:passive'}";
            var grant = Def($$"""
                {code:'{{code}}',{{tagsField}}duration:{type:'permanent'},operations:[{{operation}}]}
                """);
            Require(runtime.Apply(host, grant, grant.Code, 1, true));
        }
    }

    private static void MeasureApplications(int ordinary, int providers, bool mix, bool profile = false)
    {
        var runtime = Runtime();
        var host = new EntityPlayer();
        int writes = 0;
        host.WatchedAttributes.RegisterModifiedListener("stats", () => writes++);
        int existing = ordinary + providers;
        PreloadGrants(runtime, host, existing, providers, mix);

        void VerifyBaseline()
        {
            var grants = runtime.Inspect(host);
            Require(runtime.Schedule.Count == 0 && grants.Length == existing &&
                grants.All(e => e.Grant && e.Enabled && e.Count == 1));
            foreach (string stat in Categories)
                Require(Math.Abs(host.Stats.GetBlended(stat) - 1) < 0.00001);
        }

        Require(writes == 0);
        VerifyBaseline();
        foreach (int tags in mix ? new[] { 1 } : new[] { 3, 2, 1 })
        foreach (int matches in profile && providers > 0 ? new[] { 0, 10 } : mix || providers == 0 ? new[] { 0 } : new[] { 10, 5, 0 })
        {
            // Place the only possible match last. With five providers the second
            // group of five effects reuses the same five resistance tags.
            var doses = Enumerable.Range(0, Bonuses).Select(i =>
            {
                string key = i < matches ? $"resist{i % providers}" : $"neutral{i}";
                var labels = new JArray();
                for (int t = 1; t < tags; t++) labels.Add($"extra{t}");
                labels.Add(key);
                var spec = JObject.Parse($$"""
                    {code:'bench:bonus{{i}}',duration:{type:'time',unit:'hours',value:1},
                     operations:[{type:'aura:modifyStat',stat:'{{Categories[i]}}',value:0.02}]}
                    """);
                spec["tags"] = labels;
                return Registry.Compile(new(spec));
            }).ToArray();
            void ApplyTen()
            {
                foreach (var dose in doses)
                    Require(runtime.Apply(host, dose, dose.Code, 1, false).Outcome == ApplicationOutcome.Applied);
            }
            int measured = 0;
            void VerifyAndRemove()
            {
                measured = writes;
                Require(measured == Bonuses && runtime.Schedule.Count == Bonuses);
                var live = runtime.Inspect(host);
                Require(live.Length == existing + Bonuses);
                for (int i = 0; i < Bonuses; i++)
                {
                    var e = live.Single(x => x.Source == doses[i].Code);
                    bool hit = i < matches;
                    Require(!e.Grant && e.Count == 1 && e.Definition.Tags.Length == tags &&
                        e.Response.Magnitude == (hit ? 0.5f : 1f) && e.Rate == (hit ? 1.5 : 1) &&
                        e.Remaining(now) == (hit ? 2400000 : 3600000) &&
                        Math.Abs(host.Stats.GetBlended(Categories[i]) - (hit ? 1.01f : 1.02f)) < 0.00001);
                }
                Require(runtime.RemoveMatching(host, static e => !e.Grant) == Bonuses);
                VerifyBaseline();
            }
            string name = mix ? $"mix/ordinary-{ordinary}/wards-{providers}"
                : $"tagmatch/wards-{providers}/tags-{tags}/matches-{matches}";
            if (profile) name = $"profile/ordinary-{ordinary}/wards-{providers}/matches-{matches}";
            Run(name, Bonuses,
                ApplyTen, () => writes = 0, VerifyAndRemove, statWrites: () => measured);
        }
        runtime.Clear();
    }
}
