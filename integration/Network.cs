using System.Collections;
using Newtonsoft.Json.Linq;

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
    }
}
