using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;

internal static class ActivationTests
{
    internal static void Run(Action<bool,string> check)
    {
        long now = 100;
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var effects = new Effects(catalog,()=>now,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
        var player = new EntityPlayer();
        var item = new Item { Code=new("example:sword"), Durability=100 };
        var first = new ItemStack(item);
        var second = new ItemStack(item);
        var a = new DummySlot(first);
        var b = new DummySlot(second);
        ItemSlot main = a;
        var off = new ItemSlotOffhand(null!);
        var skill = new ItemSlotSkill(null!) { Itemstack = new ItemStack(item) };
        var hot = new List<ItemSlot>{ a,b,skill,off };
        var bag = new List<ItemSlot>();
        var handlers = new Dictionary<string,Action<int>?>();
        IInventory Inventory(List<ItemSlot> list,string name) => SurvivalTests.Stub.Create<IInventory>((method,args) =>
        {
            switch(method)
            {
                case "get_Count": return list.Count;
                case "get_Item": return list[(int)args![0]!];
                case "GetSlotId": return list.IndexOf((ItemSlot)args![0]!);
                case "add_SlotModified": handlers[name] = handlers.GetValueOrDefault(name)+(Action<int>)args![0]!; break;
                case "remove_SlotModified": handlers[name] -= (Action<int>)args![0]!; break;
            }
            return null;
        });
        var hotbar = Inventory(hot,"hot");
        var backpack = Inventory(bag,"bag");
        var manager = SurvivalTests.Stub.Create<IPlayerInventoryManager>((m,args)=>m switch {
            "GetHotbarInventory"=>hotbar, "get_ActiveHotbarSlot"=>main, "get_OffhandHotbarSlot"=>off,
            "GetOwnInventory" when (string)args![0]! == GlobalConstants.backpackInvClassName=>backpack, _=>null
        });
        EffectStorage Store(ItemStack s) => new(effects,s.Attributes,new("item",item.Code.ToString()),()=>{},_=>{},null,s);
        var sample = JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","duelist.json")));
        var store = Store(first);
        store.Add("stance",new(sample));
        using var gear = new PlayerEquipment(effects,player);
        gear.Bind(manager);
        int Count() => effects.List(player,false).Length;
        void Set(string activation)
        {
            sample["activation"]=JObject.Parse(activation);
            store.Set(new("stance",new(sample)));
        }
        check(Count()==1,"held main with empty other hand");
        var fallback = new PatchGroups();
        fallback.Install("inventory", _ => throw new MissingMethodException());
        using (var hooks = new GameHooks(effects,()=>now,fallback))
        {
            var gated = (JObject)sample.DeepClone();
            gated["wearerEffects"]![0]!["conditions"]=JArray.Parse("[{source:'stackAttribute',key:'ready',min:1}]");
            first.Attributes.SetInt("ready",1);
            store.Set(new("stance",new(gated)));
            check(Count()==1,"fallback binds existing grant");
            first.Attributes.SetInt("ready",0);
            handlers["hot"]!(0);
            check(Count()==0,"vanilla slot update rechecks inputs without MarkDirty postfix");
            first.Attributes.SetInt("ready",1);
            handlers["hot"]!(0);
            check(Count()==1,"fallback resumes existing grant");
            a.Itemstack=null;
            handlers["hot"]!(0);
            check(Count()==0,"fallback removes grant from empty slot");
            a.Itemstack=first;
            handlers["hot"]!(0);
            store.Set(new("stance",new(sample)));
        }
        main=b;
        gear.SelectionChanged();
        check(Count()==0,"scrolling withdraws main-hand effect");
        main=a;
        gear.SelectionChanged();
        off.Itemstack=new ItemStack(item);
        handlers["hot"]!(3);
        check(Count()==0,"offhand change rechecks selected stack");
        Set("{location:'held',hand:'both'}");
        Store(off.Itemstack!).Add("pair",new(sample));
        check(Count()==1,"matching pair supplies only one grant");
        off.Itemstack=new ItemStack(new Item { Code=new("example:shield") });
        handlers["hot"]!(3);
        check(Count()==0,"different codes fail paired requirement");
        var registry=SurvivalTests.Stub.Create<ITagRegistry<TagSet>>(name=>name=="SlowEnumerateTagNames" ? new[]{"shield"} : null);
        player.Api=SurvivalTests.Stub.Create<ICoreAPI>(name=>name=="get_CollectibleTagRegistry" ? registry : null);
        Set("{location:'held',hand:'main',otherHandTags:['shield','buckler']}");
        check(Count()==1,"opposite collectible tag activates main hand");
        Set("{location:'held',hand:'off'}");
        off.Itemstack=first;
        a.Itemstack=null;
        handlers["hot"]!(0);
        check(Count()==1,"offhand grant survives source move");
        main=off;
        gear.SelectionChanged();
        check(Count()==1,"offhand selection never duplicates a grant");
        main=skill;
        Set("{location:'held',hand:'either'}");
        Store(skill.Itemstack!).Add("skill",new(sample));
        gear.SelectionChanged();
        off.Itemstack=null;
        a.Itemstack=first;
        handlers["hot"]!(0);
        check(Count()==0,"skill slot excluded");
        Set("{location:'hotbar'}");
        check(Count()==1,"unselected hotbar activation");
        a.Itemstack=null;
        handlers["hot"]!(0);
        bag.Add(new DummySlot(first));
        handlers["bag"]!(0);
        check(Count()==0,"hotbar grant stops in backpack");
        Set("{location:'backpack'}");
        check(Count()==1,"backpack activation");
        Set("{location:'inventory'}");
        gear.Suspend(true);
        check(Count()==0,"carried effects withdraw on death");
        gear.Suspend(false);
        check(Count()==1,"inventory activation resumes on respawn");
        bag.Clear();
        handlers["bag"]!(0);
        check(Count()==0,"bag shrink drops old grant");
        a.Itemstack=first;
        handlers["hot"]!(0);
        check(Count()==1,"inventory activation follows item to hotbar");
        gear.Dispose();
        check(Count()==0 && handlers.Values.All(h=>h==null),"inventory teardown releases grants and listeners");
        foreach (var bad in new[]{"{location:'hotbar',hand:'off'}","{location:'held',hand:'both',otherHand:'empty'}",
            "{location:'held',otherHandTags:[]}","{location:'chest'}"})
        {
            bool invalid=false;
            try { Set(bad); } catch(ArgumentException) { invalid=true; }
            check(invalid,"reject invalid activation "+bad);
        }
    }
}
