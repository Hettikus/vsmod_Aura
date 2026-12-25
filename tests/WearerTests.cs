using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;

internal static class WearerTests
{
    private sealed class Slot() : ItemSlotCharacter(EnumCharacterDressType.ArmorBody, null!)
    {
        public override void MarkDirty() { }
    }

    internal static void Run(Action<bool,string> check)
    {
        long now = 100;
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var effects = new Effects(catalog, () => now, () => new(30,24,30,360), e => throw e, _ => {}, () => {});
        var wearer = new EntityPlayer();
        var item = new Item { Code = new("example:armor"), Durability = 100 };
        var slots = Enumerable.Range(0,3).Select(_ => new Slot { Itemstack = new ItemStack(item) }).ToArray();
        var inv = SurvivalTests.Stub.Create<IInventory>((name,args) => name switch
        {
            "get_Item" => slots[(int)args![0]!], "get_Count" => slots.Length, _ => null
        });
        EffectStorage Store(ItemStack s) => new(effects,s.Attributes,new("item",item.Code.ToString()),()=>{},_=>{},null,s);
        var baseSpec = EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","quiet-coating.json")));
        var armor = slots[0].Itemstack!;
        var view = Store(armor);
        view.Add("a",baseSpec);
        int Count() => effects.List(wearer,false).Length;
        bool Silent() => ItemModifiers.ReadStack(armor,now,0).Silent();
        check(Count()==0 && Silent(),"stored item operation without wearer");
        using var gear = new GearTimers(inv,effects,wearer);
        check(Count()==1 && effects.List(wearer,false)[0].Origin?.HostType=="item","grant on equip");
        var first = effects.List(wearer,false)[0].Id;
        effects.RefreshItem(armor);
        check(effects.List(wearer,false).Single().Id==first,"gear refresh is idempotent");
        foreach (var slot in slots.Skip(1)) Store(slot.Itemstack!).Add("a",baseSpec);
        check(Count()==3 && Math.Abs(wearer.Stats.GetBlended("animalSeekingRange")-.7)<.0001,
            "three independent wearer grants");
        view.RecordLoss(10);
        check(!Silent() && Count()==2,"wear removes both operations");
        var permanent = baseSpec.ToJson();
        permanent["duration"]=JObject.Parse("{type:'permanent'}");
        view.Add("p",new(permanent));
        var incoming = (JObject)permanent.DeepClone();
        incoming["code"]="example:other";
        incoming.Remove("wearerEffects");
        incoming["duration"]=JObject.Parse("{type:'time',value:100,unit:'milliseconds'}");
        incoming["operations"]=JArray.Parse("[{type:'aura:modifyItemStat',stat:'walkSpeed',operation:'add',value:1}]");
        view.Add("block",new(incoming));
        check(!Silent() && Count()==2 && view.IsSuppressed("p"),"suppression unlinks only the displaced piece");
        now+=100;
        effects.Schedule.Dispatch(now);
        check(Silent() && Count()==3,"deadline restores both operations");
        view.Set(view.Get("p")! with { Enabled=false });
        check(Count()==2 && !Silent(),"disabled parent unlinks");
        view.Remove("p");
        var only=baseSpec.ToJson();
        only.Remove("operations");
        view.Add("only",new(only));
        check(Count()==3 && !Silent(),"wearer-only parent");
        view.Set(new("only",new(incoming)));
        check(Count()==2,"same ID replacement withdraws grant");
        view.Set(new("only",baseSpec));
        view.Add("timed",new(incoming));
        check(Count()==2 && view.Get("only")==null,"temporary replacement unlinks permanently");
        var timed = (JObject)permanent.DeepClone();
        timed["duration"] = incoming["duration"]!.DeepClone();
        timed["conditions"]=JArray.Parse("[{source:'stackAttribute',key:'quality',min:2}]");
        view.Set(new("conditional",new(timed)));
        check(Count()==2 && !view.IsActive("conditional") && !view.IsSuppressed("conditional"),"parent condition reserves slot");
        armor.Attributes.SetInt("quality",2);
        effects.RefreshItem(armor);
        check(Count()==3 && Silent(),"parent condition restores both");
        var linked = effects.List(wearer,false).Single(e => e.RemainingMs.HasValue);
        check(effects.Edit(wearer,linked.Id,new(Add:50)) && view.Get("conditional")!.ExpiresAtMs == now+150,
            "editing wearer timer extends the item");
        now+=100;
        effects.Schedule.Dispatch(now);
        check(Count()==3,"parent and wearer both survive old deadline");
        now+=50;
        effects.Schedule.Dispatch(now);
        check(Count()==2 && !Silent(),"parent and wearer expire together");
        gear.Suspend(true);
        check(Count()==0,"death unlinks wearable grants");
        gear.Suspend(false);
        check(Count()==2,"respawn rechecks slots");
        slots[1].Itemstack=null;
        gear.Suspend(false);
        check(Count()==1,"unequip withdraws only one grant");
        gear.Dispose();
        check(Count()==0 && effects.Schedule.Count==0,"teardown clears links and wakes");
        // Independent item sources with no sameEffect or category stacking overrides.
        ItemStack HotGear(string name)
        {
            var stack = new ItemStack(item);
            var permission = JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
                "specs","heat-resist-"+name+".json")));
            var parent = JObject.Parse("{code:'example:smith-gear',duration:{type:'permanent'}}");
            parent["wearerEffects"] = new JArray(permission);
            Store(stack).Add("heat",new EffectSpec(parent));
            return stack;
        }
        slots[0].Itemstack=HotGear("hold");
        slots[1].Itemstack=HotGear("craft");
        slots[2].Itemstack=null;
        bool Hold() => effects.Modifiers.AllowsHotItem(wearer,false);
        bool Craft() => effects.Modifiers.AllowsHotItem(wearer,true);
        using (var hotGear = new GearTimers(inv,effects,wearer))
        {
            check(Count()==2 && Hold() && Craft(),"two items grant hot holding and crafting with default stacking");
            slots[0].Itemstack=null;
            hotGear.Suspend(false);
            check(Count()==1 && !Hold() && Craft(),"taking off holding gear preserves crafting");
            slots[0].Itemstack=HotGear("hold");
            slots[1].Itemstack=null;
            hotGear.Suspend(false);
            check(Count()==1 && Hold() && !Craft(),"taking off crafting gear preserves holding");
        }
        check(!Hold() && !Craft(),"no hot item permissions after gear cleanup");
        var child=(JObject)only["wearerEffects"]![0]!;
        foreach(var invalid in new[]{ "time", "instant", "durability" })
        {
            child["duration"]=JObject.Parse("{type:'"+invalid+"',unit:'seconds',value:1}");
            try { catalog.Compile(new(only)); throw new Exception("accepted nonpermanent wearer spec"); }
            catch (ArgumentException) { check(true,"reject "+invalid+" child"); }
        }
    }
}
