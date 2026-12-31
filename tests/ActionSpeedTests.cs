using Aura;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

internal static class ActionSpeedTests
{
    private sealed class Smith : EntityPlayer
    {
        public Smith() => Properties = new() { Client = new([], new()) };
    }

    private sealed class Hammer : ItemHammer
    {
        public override string GetHeldTpHitAnimation(ItemSlot slot, Entity byEntity) => "smithingwide";
    }

    internal static void Run(Action<bool,string> check)
    {
        long now = 0;
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var effects = new Effects(catalog,()=>now,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
        var smith = new Smith();
        var file = File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","master-smith.json"));
        var data = JObject.Parse(file);
        Definition Spec(string code,double multiplier,string? scale=null)
        {
            var json = (JObject)data.DeepClone();
            json["code"]="test:"+code;
            var op=json["operations"]![0]!;
            op["multiplier"]=multiplier;
            if (scale!=null) op["scaling"]=JObject.Parse(scale);
            return catalog.Compile(new(json));
        }
        bool Apply(Definition def) => effects.Apply(smith,def,def.Code,1,false);
        float Speed() => smith.WatchedAttributes.GetFloat(SmithingSpeed.Key,1);
        var speed=catalog.Compile(new(data));
        foreach (var invalid in new[]{"{actions:[]}","{actions:['attack']}","{actions:['smithing','smithing']}",
            "{scaling:{source:'watchedAttribute',key:'aura:smithingSpeed'}}",
            "{multiplier:0}","{multiplier:-1}","{multiplier:'1.5'}","{action:'smithing'}"})
        {
            var json=(JObject)data.DeepClone();
            foreach(var p in JObject.Parse(invalid).Properties()) json["operations"]![0]![p.Name]=p.Value;
            try { catalog.Compile(new(json)); throw new Exception("Accepted "+invalid); }
            catch (ArgumentException) { check(true,"reject speed "+invalid); }
        }
        check(new ServerSettings().EnableActionSpeedEffects &&
            ImmTests.Settings("movement").Any(s=>(string?)s["Map"]=="EnableActionSpeedEffects" &&
                (string?)s["Type"]=="Boolean"),"action speed server switch defaults on");
        check(!effects.Apply(new TestHost(),speed,"x",1,false) && Apply(speed) && Speed()==1.5f,"players only and synced smithing bonus");
        int writes=0;
        smith.WatchedAttributes.RegisterModifiedListener(SmithingSpeed.Key,()=>writes++);
        check(Apply(Spec("fast",2)) && Speed()==2 && Apply(Spec("extra",2)) && writes==1,"upper limit and no redundant writes");
        check(Apply(Spec("slow",.25)) && Speed()==1.5f,"multiply before clamping");
        effects.Remove(smith,"test:fast");
        effects.Remove(smith,"test:extra");
        check(Speed()==.5f,"lower limit");
        effects.Remove(smith,"test:slow");
        var resistance=catalog.Compile(EffectSpec.Parse("""
        {code:'test:ward',duration:{type:'permanent'},operations:[{type:'aura:effectResistance',tags:['smithing'],magnitude:0.5}]}
        """));
        check(Apply(resistance) && Speed()==1.25f,"resistance interpolates around one");
        effects.Remove(smith,resistance.Code);
        effects.SetActionSpeed(false);
        check(Speed()==1 && effects.List(smith,false).Length==0 && !smith.WatchedAttributes.HasAttribute(SmithingSpeed.Key),
            "IMM suppresses action-only effects without deleting them");
        effects.SetActionSpeed(true);
        check(Speed()==1.5f,"IMM reactivates speed");
        using var hooks=new GameHooks(effects,()=>now);
        var hammer=new Hammer {Code=new("example:hammer")};
        var slot=new DummySlot(new ItemStack(hammer));
        var manager=smith.TpAnimManager;
        manager.UseFpAnmations=false;
        var state=new RunningAnimation {Active=true,CurrentFrame=3};
        manager.Animator=SurvivalTests.Stub.Create<IAnimator>(m=>m=="GetAnimationState"?state:null);
        var original=new AnimationMetaData {Code="smithingwide",Animation="smithingwide",AnimationSpeed=.8f};
        smith.Properties.Client.AnimationsByMetaCode[original.Code]=original;
        var combat=new AnimationMetaData {Code="hammerhit",Animation="hammerhit",AnimationSpeed=1};
        manager.ActiveAnimationsByAnimCode["hammerhit"]=combat;
        foreach(bool weld in new[]{false,true})
        {
            manager.ActiveAnimationsByAnimCode["smithingwide"]=original;
            manager.AnimationsDirty=false;
            AccessTools.DeclaredMethod(typeof(ItemHammer),"startHitAction").Invoke(hammer,[slot,smith,weld]);
            check(Math.Abs(state.meta.AnimationSpeed-1.2)<.00001 && state.CurrentFrame==3 &&
                original.AnimationSpeed==.8f && ReferenceEquals(manager.ActiveAnimationsByAnimCode["hammerhit"],combat) &&
                ReferenceEquals(manager.ActiveAnimationsByAnimCode["smithingwide"],state.meta) && manager.AnimationsDirty,
                weld ? "welding starts fresh with no compounding" : "patched smithing preserves combat, configured speed and frame");
        }
        check(manager.Triggers?.Count==4,"vanilla registers exactly two callbacks per strike");
        effects.Remove(smith,speed.Code);
        check(Speed()==1 && Math.Abs(state.meta.AnimationSpeed-1.2)<.00001,"removal does not retime current swing");
        foreach(var suffix in new[]{"-fp","-ifp"})
        {
            var fp = new Smith().SelfFpAnimManager;
            var meta = new AnimationMetaData{Code="smithingwide"+suffix,Animation="variant",AnimationSpeed=1};
            fp.ActiveAnimationsByAnimCode["variant"]=meta;
            SmithingSpeed.Adjust(fp,"smithingwide",1.25f);
            check(fp.ActiveAnimationsByAnimCode["variant"].AnimationSpeed==1.25f && meta.AnimationSpeed==1,"isolated "+suffix+" animation");
        }
        var scaled=Spec("skill",2,"{source:'watchedAttribute',key:'skill',zeroEffectAt:100,fullEffectAt:0}");
        smith.WatchedAttributes.SetFloat("skill",75);
        check(Apply(scaled) && Speed()==1.25f,"reverse speed scaling");
        smith.WatchedAttributes.SetFloat("skill",50);
        check(Speed()==1.5f,"speed tracks watched values");
        effects.Remove(smith,scaled.Code);
        var stack=new ItemStack(hammer);
        stack.Attributes.SetFloat("skill",.25f);
        var fromItem=Spec("item",1.5,"{source:'stackAttribute',key:'skill'}");
        check(Apply(effects.Sample(fromItem,stack)!) && Speed()==1.125f,"detached stack samples around neutral speed");
        effects.Remove(smith,fromItem.Code);
        var altitude=(JObject)data.DeepClone();
        altitude["conditions"]=JArray.Parse("[{any:[{source:'altitude',min:0},{source:'watchedAttribute',key:'skill',min:1}]}]");
        altitude["operations"]![0]!["scaling"]=JObject.Parse("{source:'altitude'}");
        var blocks=SurvivalTests.Stub.Create<IBlockAccessor>(m=>m=="get_MapSizeY" ? 201 : null);
        smith.World=SurvivalTests.Stub.Create<IWorldAccessor>(m=>m switch
        {
            "get_SeaLevel"=>100, "get_BlockAccessor"=>blocks, _=>null
        });
        smith.Pos.Y=150;
        check(Apply(catalog.Compile(new(altitude))) && Speed()==1.25f,"altitude scales speed");
        effects.SetPolling(false);
        check(Speed()==1 && effects.List(smith,false).Length==1 && effects.Schedule.Count==0,
            "non-polled condition keeps effect but drops altitude multiplier");
        effects.SetPolling(true);
        check(Speed()==1.25f,"polling restores altitude multiplier");
        effects.Remove(smith,speed.Code);
        var mixed=(JObject)data.DeepClone();
        ((JArray)mixed["operations"]!).Add(JObject.Parse("{type:'aura:modifyStat',stat:'walkspeed',value:0.5}"));
        check(Apply(catalog.Compile(new(mixed))) && Speed()==1.5f,"mixed operations enabled");
        effects.SetActionSpeed(false);
        check(Speed()==1 && smith.Stats.GetBlended("walkspeed")==1.5f,"mixed stat survives disabled action speed");
        effects.SetActionSpeed(true);
        effects.Detach(smith);
        check(Speed()==1,"detaching clears synchronized speed");
    }
}
