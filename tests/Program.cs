using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;

int count = 0;
void Check(bool ok, string description)
{
    if (!ok) throw new Exception(description);
    Console.WriteLine("PASS " + description);
    count++;
}

DropAggroTests.Run(Check);
PlayerVisibilityTests.Run(Check);
ReactionTests.Run(Check);
CombatApiTests.Run(Check);
PresentationProviderTests.Run(Check);
ContractTests.Run(Check);
BlockEffectTests.Run(Check);
HostOperationTests.Run(Check);
SampleTests.Run(Check);
ShowcaseTests.Run(Check);
PatchIsolationTests.Run(Check);
RemovalTests.Run(Check);
ValidationTests.Run(Check);
MemoryLeakTests.Run(Check);
CapabilityTests.Run(Check);
PreviewTests.Run(Check);
ActivationTests.Run(Check);
HostConsumptionTests.Run(Check);
HitTests.Run(Check);
var day = new Period(1, "gameDays");
var calendar = new Calendar(30, 24, 30, 360);
Check(day.Resolve(calendar) == 2880000 && day.Resolve(calendar with { Speed = 60 }) == 1440000, "calendar conversion");
var left = new StackValues(10, 601000, 5);
var right = new StackValues(5, 1801000, 2);
Check(left.Merge(right, 1, 1, 1000) == new StackValues(7.5, 1201000, 3.5), "per-item averages");
Check(left.Merge(right, 3, 1, 1000) == new StackValues(8.75, 901000, 4.25) && right.Value == 5, "partial transfer");
var catalog = new Catalog();
catalog.RegisterBuiltins();
catalog.Register<Probe>("test:count");
catalog.CloseRegistration();
Definition Build(string json) => catalog.Compile(EffectSpec.Parse(json));
var pulse = Build("""
    {code:'test:pulse',trigger:{type:'interval',value:3,unit:'seconds'},
    duration:{type:'time',value:30,unit:'seconds'},operations:[{type:'test:count'}],
    icon:'test:a.png',tags:['buff','debuff','buff']}
    """);
var grant = Build("""
    {code:'test:grant',duration:{type:'permanent'},
     operations:[{type:'aura:modifyStat',stat:'sample',valueByTier:{'1':0.05,'2':0.10,'3':0.15}}]}
    """);
var timed = Build("""
    {code:'test:fixed',duration:{type:'time',value:30,unit:'seconds'},
    operations:[{type:'aura:modifyStat',stat:'sample2',value:0.1}]}
    """);
Check(pulse.Tags.Length == 2 && pulse.Icon == "test:a.png", "mixed tags and icon");
long now = 100;
var host = new TestHost();
var changes = new List<EffectChange>();
var runtime = new Effects(catalog, () => now, () => calendar, ex => throw ex, changes.Add, () => {});
Check(runtime.Apply(host, pulse, "a", 1, false), "apply custom operation");
runtime.Schedule.Dispatch(now += 9500);
Check(Probe.Count == 1 && runtime.Schedule.First == 12100, "skip late pulses and preserve phase");
host.AuraTree.SetLong("checkpoint", now);
runtime.Detach(host);
Check(runtime.Schedule.First == null, "detach cancels callback");
now += 600000;
runtime.Restore(host, true);
Check(runtime.Schedule.First == now + 2500 && runtime.List(host, false).Single().RemainingMs == 20500, "offline freeze");
runtime.Schedule.Dispatch(now += 20500);
Check(Probe.Count == 2 && changes.Last().Reason == "expired" && runtime.Schedule.First == null, "final pulse then expiration");
runtime.Apply(host, pulse, "b", 1, false);
runtime.Schedule.Dispatch(now += 30001);
Check(Probe.Count == 2 && runtime.List(host, false).Length == 0, "no overdue damage");
host.Stats.Set("sample", "external", 0.25f, false);
Check(runtime.Apply(host, grant, "skill", 1, true), "permanent grant");
Check(Math.Abs(host.Stats.GetBlended("sample") - 1.30f) < 0.0001, "stat contribution");
var first = runtime.List(host, false).Single();
int before = changes.Count;
runtime.Apply(host, grant, "skill", 1, true);
Check(changes.Count == before && runtime.Schedule.First == null, "idempotent grant without timer");
runtime.Enable(host, "skill", false);
Check(runtime.Apply(host, grant, "skill", 3, true).Outcome == ApplicationOutcome.Updated, "updated grant result");
runtime.Detach(host);
runtime.Restore(host, true);
Check(runtime.List(host, true).Length == 0, "wait for provider after login");
Check(runtime.Apply(host, grant, "skill", 3, true).Outcome == ApplicationOutcome.Restored, "restored grant result");
Check(!runtime.List(host, true).Single().Enabled, "disabled through tier change and reload");
runtime.Enable(host, "skill", true);
Check(runtime.List(host, false).Single().Id == first.Id, "grant identity");
Check(Math.Abs(host.Stats.GetBlended("sample") - 1.40f) < 0.0001, "new tier replaces previous stat");
Check(runtime.Apply(host, grant, "skill", 0, true).Outcome == ApplicationOutcome.Removed, "removed grant result");
Check(host.Stats.GetBlended("sample") == 1.25f, "leave unrelated contributions intact");
Check(runtime.List(host, true).Length == 0, "tier zero removes grant");
runtime.Apply(host, timed, "timed", 1, false);
now += 25000;
Check(runtime.Apply(host, timed, "timed", 1, false).Outcome == ApplicationOutcome.Refreshed, "refresh result");
Check(runtime.Schedule.First == now + 30000 && runtime.List(host, false).Length == 1, "refresh reschedules one deadline");
runtime.Detach(host);
now += 31000;
runtime.Restore(host, false);
Check(!runtime.List(host, false).Any() && host.Stats.GetBlended("sample2") == 1, "unloaded creature timer keeps running");
var offline = new TestHost();
var unloaded = new TestHost();
var dormant = new TestHost();
foreach (var absent in new[] { offline, unloaded, dormant })
{
    runtime.Apply(absent, timed, "old", 1, false);
    runtime.Detach(absent);
}
runtime.Apply(host, pulse, "active", 1, false);
runtime.Apply(host, grant, "skill", 1, true);
runtime.Apply(host, grant, "other", 2, true);
runtime.Enable(host, "other", false);
Check(runtime.Uninstall([dormant, host]) == 2 && !host.Attributes.HasAttribute("aura")
    && !dormant.Attributes.HasAttribute("aura"), "purge dormant, active and disabled records");
Check(runtime.Schedule.First == null && host.Stats.GetBlended("sample") == 1.25f,
    "uninstall cancels deadlines and preserves external stats");
Check(!runtime.Apply(host, grant, "skill", 1, true) && !runtime.Apply(host, pulse, "a", 1, false),
    "reject grants and ordinary applications during uninstall");
Check(runtime.Uninstall([host]) == 0 && runtime.Generation == 1, "idempotent uninstall");
var restarted = new Effects(catalog, () => now, () => calendar, ex => throw ex, changes.Add, () => {});
restarted.InitializeWorld(runtime.Generation, runtime.Disabled);
Check(!restarted.Apply(host, grant, "skill", 1, true), "disabled after world reload");
restarted.Restore(unloaded, false);
Check(!unloaded.Attributes.HasAttribute("aura"), "unloaded creature cleaned on load");
restarted.Resume();
restarted.Restore(offline, true);
Check(!offline.Attributes.HasAttribute("aura") && !restarted.List(offline, true).Any(), "offline effects cannot return after resume");
Check(restarted.Apply(offline, timed, "fresh", 1, false), "new applications after resume");
restarted.Detach(offline);
restarted.Restore(offline, true);
Check(restarted.List(offline, false).Single().Source == "fresh", "current generation survives reload");
TagTests.Run(catalog, Check);
SpecTests.Run(Check);
SurvivalTests.Run(Check);
ConditionTests.Run(Check);
MovementConditionTests.Run(Check);
NumericInputTests.Run(Check);
StatInputTests.Run(Check);
EffectCountTests.Run(Check);
DeferredScalingTests.Run(Check);
AttributeTests.Run(Check);
PropertyTests.Run(Check);
ImmTests.Run(Check);
HudTests.Run(Check);
CastTests.Run(Check);
PlaneTests.Run(Check);
ContinuousTests.Run(Check);
AppearanceTests.Run(Check);
SoundTests.Run(Check);
AnimationTests.Run(Check);
VoiceTests.Run(Check);
ShaderTests.Run(Check);
HighlightTests.Run(Check);
TooltipTests.Run(Check);
NightVisionTests.Run(Check);
ActionSpeedTests.Run(Check);
SteppingTests.Run(Check);
ClimbingTests.Run(Check);
GroundMovementTests.Run(Check);
FallGravityTests.Run(Check);
FallDamageTests.Run(Check);
WatchedAttributeTests.Run(Check);
ItemTests.Run(Check);
WearerTests.Run(Check);
EntityModifierTests.Run(Check);
HotItemTests.Run(Check);
AltitudeTests.Run(Check);
PositionTrackerTests.Run(Check);
AreaTests.Run(Check);
ExternalTests.Run(Check);
DeathTests.Run(Check);
CleanseTests.Run(Check);
PartialCleanseTests.Run(Check);
DurationTests.Run(Check);
DefenseTests.Run(Check);
CommandTests.Run(Check);
Console.WriteLine($"{count} checks passed");

sealed class TestHost : Entity
{
    internal ITreeAttribute AuraTree => Attributes.GetTreeAttribute("aura")
        ?? throw new InvalidOperationException("Expected a persisted Aura tree on the test host");
}
sealed class Probe : IAuraOperation
{
    internal static int Count, Last, Limit;
    public void Configure(JObject settings, bool periodic) { }
    public void Pulse(EffectContext context)
    {
        Count++;
        Last = context.StackCount;
        Limit = context.StackLimit ?? 0;
    }
}
