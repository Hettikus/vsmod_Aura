using Aura;
using AuraSample;

internal static class SampleTests
{
    internal static void Run(Action<bool,string> check)
    {
        using var server = new SimulatedServer();
        var aura = server.System;
        StrideSystem.Register(aura);
        server.Registry.CloseRegistration();
        var player = server.Player;
        player.Stats.Set("walkspeed", "other:boots", .15f, false);
        float speed = player.Stats.GetBlended("walkspeed");
        bool Near(float expected) => Math.Abs(player.Stats.GetBlended("walkspeed") - expected) < .00001f;
        bool Apply() => aura.ApplyDirect(player, StrideSystem.Example, "aurasample:command");

        check(aura.IsOperationRegistered("aurasample:stride") && Apply() && Near(speed + .10f),
            "sample registers and adds its speed bonus");
        server.Time = 10000;
        check(Apply() && Near(speed + .10f) && aura.GetActiveEffects(player).Length == 1,
            "sample refresh keeps one contribution");
        server.Runtime.Schedule.Dispatch(server.Time = 20000);
        check(Near(speed + .10f), "sample survives its original deadline");
        server.Runtime.Schedule.Dispatch(server.Time = 30000);
        check(Near(speed) && aura.GetActiveEffects(player).Length == 0,
            "sample expires without removing the boots bonus");
        var bad = StrideSystem.Example.ToJson();
        bad["operations"]![0]!["bonus"] = 2;
        try { aura.Validate(new EffectSpec(bad)); throw new Exception("Invalid stride bonus accepted"); }
        catch (AuraValidationException) { check(Near(speed), "sample rejects invalid configuration without mutation"); }
    }
}
