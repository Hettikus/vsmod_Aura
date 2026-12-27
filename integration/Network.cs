using System.Collections;
using Newtonsoft.Json.Linq;
using Vintagestory.GameContent;

namespace AuraIntegration;

public partial class Scenarios
{
    // Atlas needs the registered CLR message type. Read the actual server DTO
    // without making private Aura protocol types part of the provider API.
    private static IEnumerable<T> Messages<T>(ITestPlayer player,string packet,string property)
    {
        var type=typeof(AuraSystem).Assembly.GetType("Aura."+packet,true)!;
        var method=typeof(IClientObservations).GetMethod("Packets")!.MakeGenericMethod(type);
        var field=type.GetProperty(property)!;
        foreach (var value in (IEnumerable)method.Invoke(player.Client,["aura-status"])!)
            yield return (T)field.GetValue(value)!;
    }
    private static string[][] Snapshots(ITestPlayer player)=>Messages<string[]>(player,"HudSnapshot","Active").ToArray();
    private static string[] Casts(ITestPlayer player)=>Messages<string>(player,"CastPacket","Layers").ToArray();

    [AtlasScenario]
    public async Task C_PrivateSnapshotsPublicCastsAndRemoval()
    {
        await a.TeleportTo(World.Spawn.AddCopy(1,1,0));
        await b.TeleportTo(World.Spawn.AddCopy(2,1,0));
        await World.Ticks(4);
        await a.Say("/aura list");
        Assert.Contains(a.Client.ChatLines(),s=>s.Contains("No effects."));
        var before=Snapshots(a).Length;
        var observer=Snapshots(b).Length;
        Assert.True(observer>0);
        // Keep the private hunter outline and add a cast visible to nearby players.
        var data=Preset("hunter-vision").ToJson();
        data["presentation"]!["whileActive"]![0]!["spawnGroups"]=new JArray("hostile");
        static IEnumerable<Dictionary<string,string>> Tables(ITestPlayer player) =>
            Messages<Dictionary<string,string>>(player,"HudSnapshot","SpawnGroups").Where(table=>table is { Count:>0 });
        data["presentation"]!["onCast"]=JArray.Parse("""
            [{"type":"aura:particles","shape":"burst","color":"#CAF4FF","quantity":12},
             {"type":"aura:vignette","color":"#4488FF"}]
            """);
        var result=Aura.ApplyDirect(a.Entity,new EffectSpec(data),Source);
        try
        {
            Assert.True(result.Success,result.Failure.ToString());
            await World.Until(()=>Snapshots(a).Length>before && Casts(b).Length>0,150);
            Assert.Contains(Snapshots(a).Last(),s=>s.Contains("highlightEntities") && s.Contains("vegetation"));
            var groups=Assert.Single(Tables(a));
            Assert.Equal("hostile",groups["game:drifter-normal"]);
            Assert.Equal("hostile",groups["game:wolf-eurasian-adult-male"]);
            Assert.Equal("neutral",groups["game:chicken-rooster"]);
            Assert.Empty(Tables(b));
            Assert.Contains(Casts(a),s=>s.Contains("vignette"));
            Assert.Contains(Casts(b),s=>s.Contains("particles"));
            Assert.DoesNotContain(Casts(b),s=>s.Contains("vignette"));
            Assert.DoesNotContain(Snapshots(b).Skip(observer).SelectMany(l=>l),s=>s.Contains("highlightEntities"));
            await a.Say("/aura list");
            Assert.Contains(a.Client.ChatLines(),s=>s.Contains("auratestprovider:hunter-vision"));
        }
        finally { Aura.RemoveBySource(a.Entity,Source); }
        await World.Until(()=>Snapshots(a).Last().Length==0,150);
        Assert.Empty(Aura.GetActiveEffects(a.Entity));
        try
        {
            Assert.True(Aura.ApplyDirect(a.Entity,new EffectSpec(data),Source).Success);
            await World.Until(()=>Snapshots(a).Last().Length>0,150);
            Assert.Single(Tables(a));
        }
        finally { Aura.RemoveBySource(a.Entity,Source); }
    }

    [AtlasScenario]
    public async Task C_TrackedMapVisibility()
    {
        const string first="integration:first",second="integration:second",tag="integration:tag";
        var config=World.Api.World.Config;
        Assert.True(config.GetBool("allowMap"),"Test world needs the vanilla remote player tracker");
        Assert.False(config.GetBool("mapHideOtherPlayers"));
        PacketPlayerPosition[] Positions(ITestPlayer viewer)=>viewer.Client
            .Packets<PacketPlayerPosition>("remoteplayertracker").Where(p=>p.PlayerUid==a.Player.PlayerUID).ToArray();
        void Conceal(string code,string part)
        {
            var spec=EffectSpec.Parse($$"""
                {"code":"{{code}}","duration":{"type":"permanent"},
                 "operations":[{"type":"aura:hidePlayerShape","parts":["{{part}}"]}]}
                """);
            var result=Aura.ApplyDirect(a.Entity,spec,code);
            Assert.True(result.Success,result.Failure.ToString());
        }
        try
        {
            var before=Positions(b).Length;
            Conceal(tag,"tag");
            await World.Until(()=>Positions(b).Length>before,120);
            Assert.False(Positions(b).Last().Despawn);
            var own=Positions(a).Length;
            Conceal(first,"map");
            await World.Until(()=>Positions(b).Last().Despawn,120);
            var hidden=Positions(b).Length;
            Conceal(second,"map");
            Aura.RemoveBySource(a.Entity,first);
            await World.Until(()=>Positions(b).Length>hidden && Positions(a).Length>own,120);
            Assert.All(Positions(b).Skip(hidden-1),p=>{
                Assert.True(p.Despawn);
                Assert.Equal(0,p.PosX);
                Assert.Equal(0,p.PosZ);
            });
            Assert.All(Positions(a).Skip(own),p=>Assert.False(p.Despawn));
            Aura.RemoveBySource(a.Entity,second);
            await World.Until(()=>!Positions(b).Last().Despawn,120);
            Assert.True(Aura.HasEffect(a.Entity,tag));

            // Restoring an effect must respect vanilla's server-wide map policy.
            Conceal(first,"map");
            await World.Until(()=>Positions(b).Last().Despawn,120);
            config.SetBool("mapHideOtherPlayers",true);
            hidden=Positions(b).Length;
            Aura.RemoveBySource(a.Entity,first);
            await World.Until(()=>Positions(b).Length>hidden,120);
            Assert.All(Positions(b).Skip(hidden),p=>Assert.True(p.Despawn));
        }
        finally
        {
            config.SetBool("mapHideOtherPlayers",false);
            foreach (var source in new[]{first,second,tag}) Aura.RemoveBySource(a.Entity,source);
        }
    }
}
