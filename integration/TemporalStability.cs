using Vintagestory.GameContent;

namespace AuraIntegration;

// Vanilla only adds the player's meter in a world with temporal stability enabled.
[AtlasDataFiles("fixtures/stratum.json")]
[AtlasWorld(Seed=737373,PlayStyle="surviveandbuild")]
public sealed class TemporalStability : AtlasScenarioBase
{
    [AtlasScenario(TimeoutMs=120000)]
    public async Task ScaledDrain()
    {
        var aura=World.Api.ModLoader.GetModSystem<AuraSystem>()!;
        var player=await World.JoinPlayer("Traveler");
        var host=player.Entity;
        var meter=host.GetBehavior<EntityBehaviorTemporalStabilityAffected>();
        Assert.NotNull(meter);
        var spec=EffectSpec.Parse("""
            {"code":"integration:exposure","duration":{"type":"permanent"},"operations":[
              {"type":"aura:temporalStabilityDrain","value":2,
               "scaling":{"source":"watchedAttribute","key":"integrationExposure"}}]}
            """);
        // Control the input velocity so local stability and world seed do not affect the result.
        void Tick(double velocity,double expected)
        {
            meter.OwnStability=.5;
            meter.TempStabChangeVelocity=velocity;
            meter.OnGameTick(.1f);
            Assert.InRange(meter.OwnStability,expected-.0001,expected+.0001);
        }
        Tick(-8,.49);
        host.WatchedAttributes.SetDouble("integrationExposure",.5);
        Assert.True(aura.ApplyDirect(host,spec,"integration:case").Success);
        Tick(-8,.485);
        Tick(8,.54);
        host.WatchedAttributes.SetDouble("integrationExposure",1);
        await World.Ticks(2);
        Tick(-8,.48);
        aura.RemoveBySource(host,"integration:case");
        Tick(-8,.49);
    }
}
