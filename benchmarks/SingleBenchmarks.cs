internal static partial class Bench
{
    private static void SingleCases()
    {
        foreach (int existing in new[] { 0, 5, 10, 20, 50 })
        foreach (int providers in new[] { 0, existing / 5, existing / 2, existing }.Distinct())
        {
            var runtime = Runtime();
            var host = new EntityPlayer();
            int writes = 0;
            host.WatchedAttributes.RegisterModifiedListener("stats", () => writes++);
            PreloadGrants(runtime, host, existing, providers, mix: true);
            Require(writes == 0);

            void CheckBaseline()
            {
                var grants = runtime.Inspect(host);
                Require(runtime.Schedule.Count == 0 && grants.Length == existing &&
                    grants.All(e => e.Grant && e.Enabled && e.Count == 1) &&
                    Math.Abs(host.Stats.GetBlended("walkspeed") - 1) < 0.00001);
            }

            CheckBaseline();
            foreach (bool hit in providers == 0 ? new[] { false } : new[] { false, true })
            {
                string tag = hit ? "resist0" : "neutral";
                var dose = Def($$"""
                    {code:'bench:single',tags:['{{tag}}'],duration:{type:'time',unit:'hours',value:1},
                     operations:[{type:'aura:modifyStat',stat:'walkspeed',value:0.02}]}
                    """);
                string name = $"single/existing-{existing}/wards-{providers}/" + (hit ? "hit" : "miss");
                void ApplyOne() => Require(runtime.Apply(host, dose, dose.Code, 1, false).Outcome == ApplicationOutcome.Applied);
                void RemoveOne() => Require(runtime.Remove(host, dose.Code));
                void CheckApplied()
                {
                    var all = runtime.Inspect(host);
                    var e = all.Single(x => x.Source == dose.Code);
                    Require(writes == 1 && runtime.Schedule.Count == 1 && all.Length == existing + 1 &&
                        !e.Grant && e.Count == 1 && e.Response.Magnitude == (hit ? 0.5f : 1f) &&
                        e.Rate == (hit ? 1.5 : 1) && e.Remaining(now) == (hit ? 2400000 : 3600000) &&
                        Math.Abs(host.Stats.GetBlended("walkspeed") - (hit ? 1.01f : 1.02f)) < 0.00001);
                }

                // Both rows start and end each sample with exactly the preloaded grants.
                int measured = 0;
                Run(name + "/apply", 1, ApplyOne, () => writes = 0, () =>
                {
                    measured = writes;
                    CheckApplied();
                    RemoveOne();
                    CheckBaseline();
                }, statWrites: () => measured);
                Run(name + "/remove", 1, RemoveOne, () =>
                {
                    writes = 0;
                    ApplyOne();
                    CheckApplied();
                    writes = 0;
                }, () =>
                {
                    measured = writes;
                    Require(measured == 1);
                    CheckBaseline();
                }, statWrites: () => measured);
            }
            runtime.Clear();
        }
    }
}
