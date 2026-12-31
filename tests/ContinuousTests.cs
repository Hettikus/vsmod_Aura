using Aura;
using System.Numerics;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

internal static class ContinuousTests
{
    internal static void Run(Action<bool,string> check)
    {
        // No HUD draw is invoked. One world frame must advance emitters exactly once.
        long wall=100;
        bool paused=false;
        int frames=0;
        var renderer=new WorldPresentationRenderer(()=>wall,()=>paused,()=>frames++);
        void Frame()=>renderer.OnRenderFrame(.016f,Vintagestory.API.Client.EnumRenderStage.AfterBlit);
        Frame();
        renderer.Start();
        wall+=150;
        Frame();
        renderer.OnRenderFrame(.016f,Vintagestory.API.Client.EnumRenderStage.Ortho);
        check(frames==1 && renderer.Elapsed==150,"world presentation advances once without GUI drawing");
        paused=true;
        wall+=1000;
        Frame();
        paused=false;
        wall+=30;
        Frame();
        check(frames==3 && renderer.Elapsed==180,"hidden HUD clock excludes pause time");
        renderer.Dispose();
        wall+=6000;
        Frame();
        check(frames==3 && renderer.Elapsed==180,"world leave stops presentation updates");
        var hand=new AttachmentPointAndPose { AttachPoint=new AttachmentPoint { PosX=8 } };
        hand.AnimModelMatrix[13]=2;
        var handMatrix=StatusHud.HandMatrix(new Vintagestory.API.Client.Matrixf().Identity().Translate(0f,0f,3f).Values,
            hand,ModelTransform.NoTransform);
        check(Vector3.Distance(handMatrix.Translation,new Vector3(.5f,2,3))<.0001f,
            "hidden hand follows player, animation and item attachment without drawing a tool");
        var config=new HudConfig();
        check(config.EnableContinuousEffects && config.ContinuousParticleBudget==256 && config.ParticleLodStart==8,"continuous defaults");
        config.ContinuousParticleBudget=-1;
        config.ParticleLodStart=0;
        check(config.ContinuousParticleBudget==0 && config.ParticleLodStart==1,"continuous client clamps");
        check(new[]{0,7,8,15,16,24,32}.Select(d=>ContinuousBudget.Lod(d*d,8)).SequenceEqual([1,1,2,2,4,8,0]),"LOD cutoffs");
        var budget=new ContinuousBudget();
        budget.Charge(0,20,3);
        check(budget.Available(999,20)==0 && budget.Available(1000,20)==20,"continuous one second window");
        budget.Charge(1000,20,3);
        check(budget.Available(2000,20)==0 && budget.Available(3000,20)==20,"conservative live particle limit");

        var catalog=new Catalog();
        catalog.RegisterBuiltins();
        long now=0;
        var runtime=new Effects(catalog,()=>now,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
        EffectSpec Sample(string name)=>EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs",name+".json")));
        var spec=Sample("active-halo");
        var host=new SurvivalTests.Subject();
        var hp=host.Attach(new EntityBehaviorHealth(host));
        host.WatchedAttributes.GetOrAddTreeAttribute("health");
        hp.MaxHealth=40;
        hp.Health=20;
        var json=spec.ToJson();
        json["conditions"]=Sample("recovery").ToJson()["conditions"];
        var def=catalog.Compile(new(json));
        bool Visible()=>host.WatchedAttributes.GetString(ActiveLayer.Key) is string s && s.Contains("aura:particles");
        check(runtime.Apply(host,def,"halo",1,false) && Visible() &&
            host.WatchedAttributes.GetString(ActiveLayer.Key)?.Contains("vignette")==false,"active visible particles, private overlay");
        hp.Health=21;
        check(!Visible(),"active stops on suppression");
        hp.Health=20;
        check(Visible(),"active resumes with condition");
        runtime.Schedule.Dispatch(now=30000);
        check(!Visible(),"active clears on expiry");
        var spear=Sample("dripping-spear");
        var stack=new ItemStack(new Item {Code=new("game:spear-generic-iron")});
        var store=new EffectStorage(runtime,stack.Attributes,new("item","game:spear-generic-iron"),()=>{},_=>{},null,stack);
        store.Add("oil",spear);
        int Layers()
        {
            int n=0;
            foreach (var entry in ItemModifiers.ReadStack(stack,now,0).Visuals) n+=entry.Spec.Continuous.Length;
            return n;
        }
        check(Layers()==1,"item layer attached");
        var suppress = spear.ToJson(); suppress["overflow"]="suppress";
        store.Add("second",new(suppress));
        check(Layers()==1,"suppressed item layers skipped");
        now+=60000;
        check(Layers()==0,"item layer expires without polling");

        var cube=new ShapeElement {Name="tip",From=[0,0,0],To=[16,16,16],
            FacesResolved=Enumerable.Range(0,6).Select(_=>new ShapeElementFace()).ToArray()};
        var shape=new Shape { Elements=[cube] };
        var anchor=ToolAnchor.Build(shape,JObject.Parse("{element:'tip'}"));
        var emitter=spear.Continuous.Single().Tool!;
        var matrix=Matrix4x4.CreateRotationZ(MathF.PI);
        var random=new Random(33);
        Vector3 Point(ToolEmitter t)
        {
            if (!anchor.Sample(t,anchor.Prepare(t,matrix),matrix,random,out var pos,out _)) throw new Exception("No point");
            return pos;
        }
        check(Math.Abs(Point(emitter).Y+1)<.00001 && Math.Abs(Point(emitter with {World=false}).Y)<.00001,
            "upside-down tool changes world surface and keeps local face");
        var clipped=ToolAnchor.Build(shape,JObject.Parse("{element:'tip',excludeFaces:['tip.down']}"));
        check(clipped.Prepare(emitter with {World=false},matrix)[^1]==0,"excluded face has no weight");
        var item=JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"assets/aura/config/auramodels/spears.json")));
        check(item.Count==7 && item["game:spear-generic-iron"]!["anchors"]!["tip"]!["element"]!.ToString()=="Point3","seven spear maps");
        foreach (var invalid in new[]{"{type:'aura:particles',interval:0}","{type:'aura:particles',attachment:'item'}",
            "{type:'aura:particles',attachment:'item',anchor:'blade',distribution:'face'}","{type:'aura:tint',interval:1}"})
        {
            try { ActiveLayer.ReadOne(JObject.Parse(invalid)); throw new Exception("invalid layer accepted"); }
            catch (ArgumentException) { check(true,"reject invalid active layer "+invalid); }
        }
    }
}
