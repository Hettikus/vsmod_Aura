using Aura;
using AuraShowcase;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

internal static class ShowcaseTests
{
    internal static void Run(Action<bool,string> check)
    {
        var player = new HitTests.Player();
        using var server = new SimulatedServer(player:player);
        using var hooks = new GameHooks(server.Runtime, () => server.Time);
        server.Registry.CloseRegistration();
        var api = server.System;
        var specs = Showcase.Load(api);
        check(VtmlParser.Tokenize(null!, Showcase.Help) is [VtmlTextToken token] && token.Text == Showcase.Help,
            "showcase help survives multiplayer chat");
        check(Showcase.Plan("?",1) == null && Showcase.Plan("hud",0) == null && Showcase.Plan("ward",6) == null,
            "showcase rejects unknown scenes and invalid repeats");
        var reel = Showcase.Plan("reel",2)!.ToArray();
        check(reel.Select(x => x.Second).SequenceEqual([6,21,36,51,66,81]) &&
            reel.Select(x => x.Key).SequenceEqual(["fire","streams","ward","fire","streams","ward"]),
            "showcase lead-in and repeat spacing");
        var other = EffectSpec.Parse("""
          {"code":"other:boots","duration":{"type":"permanent"},
           "operations":[{"type":"aura:modifyStat","stat":"walkspeed","value":0.1}]}
          """);
        api.ApplyDirect(player,other,"other:provider");
        var seen = new HashSet<string>();
        foreach (var scene in new[]{"fire","streams","ward","frost","hunt","echo","climb","ghost","deflect","hud"})
        {
            long start = server.Time;
            foreach (var cue in Showcase.Plan(scene,1)!)
            {
                server.Runtime.Schedule.Dispatch(server.Time = start + cue.Second * 1000);
                var result = api.ApplyDirect(player, specs[cue.Key], $"{Showcase.Domain}:take-{cue.Second}");
                if (!result || result.Suppressed) throw new Exception($"Showcase {cue.Key}: {result.Failure}");
                seen.Add(cue.Key);
                server.Flush();
            }
            if (scene == "deflect")
                check(player.Hp.Hit(new DamageSource { Source = EnumDamageSource.Player,
                    SourceEntity = new EntityProjectile(), Type = EnumDamageType.PiercingAttack }) == 0,
                    "showcase deflects a projectile during the take");
            if (scene == "hud")
                check(api.GetStackCount(player,specs["stride"].Code)==3 && api.HasEffect(player,specs["chill"].Code),
                    "showcase HUD combines three stacks with a debuff");
            server.Runtime.Schedule.Dispatch(server.Time = start + 19000);
            server.Flush();
            check(api.GetRetainedEffects(player) is [{ Code:"other:boots" }], $"showcase {scene} expires independently");
        }
        check(seen.SetEquals(specs.Keys) && api.ApplyDirect(player,specs["stride"],"test") &&
            api.RemoveByDomain(player,Showcase.Domain)==1 && api.HasEffect(player,other.Code),
            "all showcase specs exercised and stop preserves unrelated effects");
    }
}
