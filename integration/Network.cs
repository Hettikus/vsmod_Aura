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
    public async Task C_ProviderEvents()
    {
        var site = World.Spawn.AddCopy(-4,1,-2);
        var locust = World.SpawnEntity("game:locust-bronze-hacked",site.AddCopy(1,0,0));
        var bird = World.SpawnEntity("game:chicken-rooster",site.AddCopy(-1,0,0));
        var hits = new List<AuraCombatContext>();
        var kills = new List<AuraCombatContext>();
        var scoped = new List<AuraCombatContext>();
        var source = new DamageSource { SourceEntity=locust, Source=EnumDamageSource.Entity, Type=EnumDamageType.BluntAttack };
        void Hit(AuraCombatContext e) { if (e.DamageSource==source) hits.Add(e); }
        void Kill(AuraCombatContext e) { if (e.DamageSource==source) kills.Add(e); }
        Aura.CombatResolved += Hit;
        Aura.EntityKilled += Kill;
        using var watch = Aura.SubscribeCombat(locust,e=>{ if (e.DamageSource==source) scoped.Add(e); });
        try
        {
            locust.WatchedAttributes.SetString("guardedPlayerUid",a.Player.PlayerUID);
            Assert.True(bird.ReceiveDamage(source,1000));
            var hit = Assert.Single(hits);
            Assert.Same(hit,Assert.Single(scoped));
            Assert.Same(bird,hit.Victim);
            Assert.Same(locust,hit.Attacker);
            Assert.Equal(a.Player.PlayerUID,hit.SourceEntity!.WatchedAttributes.GetString("guardedPlayerUid"));
            Assert.True(hit.Lethal && hit.HealthLost>0 && hit.HealthLost<1000);
            Assert.Equal(hit.HealthLost,Assert.Single(kills).HealthLost);

            var before = Snapshots(b).Length;
            var visual = EffectSpec.Parse("""
                {"code":"integration:beacon","duration":{"type":"permanent"},"presentation":{"whileActive":[
                    {"type":"auratestprovider:signal","audience":"self","color":"private"},
                    {"type":"auratestprovider:signal","audience":"others","color":"public"}]}}
                """);
            Assert.True(Aura.ApplyDirect(a.Entity,visual,Source).Success);
            await World.Until(()=>Snapshots(a).LastOrDefault()?.Any(s=>s.Contains("auratestprovider:signal"))==true,150);
            var self = Assert.Single(Snapshots(a).Last(), s => s.Contains("auratestprovider:signal"));
            Assert.Contains("private",self);
            var seen = a.Entity.WatchedAttributes.GetString("aura:activeVisuals");
            Assert.Contains("public",seen);
            Assert.DoesNotContain("private",seen);
            Assert.DoesNotContain(Snapshots(b).Skip(before).SelectMany(rows=>rows),s=>s.Contains("private"));
            World.SetBlock("aurafixture:station",site);
            await World.Ticks(4);
            var store = Aura.Storage(World.Api.World.BlockAccessor.GetBlockEntity(site)!);
            store.Add("rotor",EffectSpec.Parse("""
                {"code":"integration:rotor","target":"block","duration":{"type":"time","value":2,"unit":"seconds"},
                 "presentation":{"whileActive":[{"type":"auratestprovider:rotor","speed":1}]}}
                """));
            Assert.True(store.IsActive("rotor"));
            await World.Until(()=>!store.IsActive("rotor"),180);
        }
        finally
        {
            Aura.CombatResolved -= Hit;
            Aura.EntityKilled -= Kill;
            Aura.RemoveBySource(a.Entity,Source);
            World.SetBlock("game:air",site);
            if (bird.Alive) bird.Die(EnumDespawnReason.Removed);
            if (locust.Alive) locust.Die(EnumDespawnReason.Removed);
        }
    }

    [AtlasScenario]
    public async Task C_SneakingTogglesPrivateHunterVision()
    {
        var host = a.Entity;
        var controls = host.ServerControls;
        bool original = controls.Sneak;
        int observer = Snapshots(b).Length;
        var data = Preset("hunter-vision").ToJson();
        data["conditions"] = JArray.Parse("""[{"source":"movement","key":"sneaking","value":true}]""");
        bool Visible() => Snapshots(a).LastOrDefault()?.Any(row => row.Contains("highlightEntities")) == true;
        try
        {
            controls.Sneak = false;
            var result = Aura.ApplyDirect(host,new EffectSpec(data),Source);
            Assert.True(result.Success && result.Suppressed);
            Assert.False(Visible());
            controls.Sneak = true;
            await World.Until(Visible, 90);
            Assert.Equal(result.InstanceId,Assert.Single(Aura.GetActiveEffects(host)).Id);
            controls.Sneak = false;
            await World.Until(() => !Visible(), 90);
            Assert.True(Assert.Single(Aura.GetRetainedEffects(host)).IsSuppressed);
            controls.Sneak = true;
            await World.Until(Visible, 90);
            Assert.Equal(result.InstanceId,Assert.Single(Aura.GetActiveEffects(host)).Id);
            Assert.DoesNotContain(Snapshots(b).Skip(observer).SelectMany(rows => rows),s => s.Contains("highlightEntities"));
        }
        finally
        {
            controls.Sneak = original;
            Aura.RemoveBySource(host,Source);
        }
        await World.Until(() => !Visible(), 90);
    }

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
        var layer=data["presentation"]!["whileActive"]!.Single(l=>(string?)l["occlusion"]=="vegetation");
        layer["spawnGroups"]=new JArray("hostile");
        layer["conditions"]=JArray.Parse("""[{"source":"healthPercent","max":50}]""");
        static IEnumerable<Dictionary<string,string>> Tables(ITestPlayer player) =>
            Messages<Dictionary<string,string>>(player,"HudSnapshot","SpawnGroups").Where(table=>table is { Count:>0 });
        data["presentation"]!["onCast"]=JArray.Parse("""
            [{"type":"aura:particles","shape":"burst","color":"#CAF4FF","quantity":12},
             {"type":"aura:vignette","color":"#4488FF"},
             {"type":"aura:voice","response":"Laugh","pitchVariation":0.1},
             {"type":"aura:voice","notes":[{"duration":0.2,"pitch":[1.2,0.9]}],"audience":"self"}]
            """);
        var result=Aura.ApplyDirect(a.Entity,new EffectSpec(data),Source);
        try
        {
            Assert.True(result.Success,result.Failure.ToString());
            await World.Until(()=>Snapshots(a).Length>before && Casts(b).Any(x=>x.Contains("Laugh")) &&
                Casts(a).Any(x=>x.Contains("Laugh")),150);
            int VoiceSeed(ITestPlayer player) => Messages<int>(player,"CastPacket","VoiceSeed")
                .Zip(Casts(player)).Last(row=>row.Second.Contains("Laugh")).First;
            Assert.True(VoiceSeed(a)>0);
            Assert.Equal(VoiceSeed(a),VoiceSeed(b));
            Assert.Contains(Casts(a),s=>s.Contains("Laugh") && s.Contains("notes"));
            Assert.DoesNotContain(Casts(b),s=>s.Contains("Laugh") && s.Contains("notes"));
            Assert.Contains(Snapshots(a).Last(),s=>s.Contains("highlightEntities") && s.Contains("vegetation") && s.Contains("healthPercent"));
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
