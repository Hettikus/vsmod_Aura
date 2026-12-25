using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

internal static partial class Bench
{
    private static void Equipment()
    {
        var runtime=Runtime();
        var sword=new Item { Code=new("bench:sword"), Durability=1000000, AttackPower=5 };
        var bare=new ItemStack(sword);
        var stack=new ItemStack(sword);
        var slot=new DummySlot(stack);
        var player=new EntityPlayer();
        var vanilla=Run("equipment/vanilla-lookup",1,()=>sink+=sword.GetAttackPower(bare),repeat:5000);
        using var hooks=new ItemHooks(runtime,()=>now);
        Require(ItemHooks.Patches.Describe("").Contains("failed: 0"));
        Run("equipment/unaffected-lookup",1,()=>sink+=sword.GetAttackPower(bare),repeat:5000,target:0,allocBaseline:vanilla);
        EffectStorage Store(ItemStack s)=>new(runtime,s.Attributes,new("item","bench:sword"),()=>{},_=>{},null,s);
        var store=Store(stack);
        stack.Attributes.SetFloat("craftsmanship",75);
        store.Add("stat",EffectSpec.Parse(Example("craftsmanship")));
        Require(sword.GetAttackPower(stack)==8);
        Run("equipment/modified-lookup",1,()=>sink+=sword.GetAttackPower(stack),repeat:1000);
        var oil=EffectSpec.Parse(Example("flexibility"));
        store.Add("oil",oil);
        Run("equipment/replace-coating",1,()=>store.Set(new("oil",oil)));
        Run("equipment/durability",1,()=>sword.DamageItem(null!,player,slot,1,false),repeat:10);
        var garment=new ItemStack(new Item{Code=new("bench:shirt")});
        garment.Attributes.SetFloat("condition",1);
        var clothing=Store(garment);
        clothing.Add("oil",oil);
        Run("equipment/condition-loss",1,()=>clothing.RecordLoss(.000001),repeat:10);
        foreach(int count in new[]{1,5})
        {
            var gear=new ItemStack(sword);
            var settings=JObject.Parse(Example("duelist"));
            var child=(JObject)settings["wearerEffects"]![0]!;
            settings["wearerEffects"]=new JArray(Enumerable.Range(0,count).Select(i=>new JObject(child){["code"]="bench:bonus"+i}));
            settings.Remove("activation");
            var view=Store(gear);
            view.Add("bonus",new(settings));
            ItemSlot[] slots=[new SimulatedArmorSlot{Itemstack=gear},new SimulatedArmorSlot{Itemstack=bare}];
            Action<int>? dirty=null;
            var inv=GameProxy.Make<IInventory>((name,args)=>{
                switch(name){
                    case "get_Count":return slots.Length;
                    case "get_Item":return slots[(int)args![0]!];
                    case "GetSlotId":return Array.IndexOf(slots,args![0]);
                    case "add_SlotModified":dirty+=(Action<int>)args![0]!;break;
                    case "remove_SlotModified":dirty-=(Action<int>)args![0]!;break;
                }
                return null;
            });
            using(var worn=new GearTimers(inv,runtime,player))
            {
                Require(runtime.List(player,false).Length==count);
                Run("equipment/unequip-equip",count,()=>{
                    slots[0].Itemstack=null;dirty!(0);
                    slots[0].Itemstack=gear;dirty(0);
                },target:count==1?.25:null);
                Run("equipment/slot-transfer",count,()=>{
                    int from=slots[0].Itemstack==null?1:0;
                    slots[from].Itemstack=null;dirty!(from);
                    slots[1-from].Itemstack=gear;dirty(1-from);
                });
            }
            Require(dirty==null && runtime.List(player,true).Length==0);
            settings["activation"]=JObject.Parse("{location:'held',hand:'main'}");
            view.Set(new("bonus",new(settings)));
            slots[0]=new DummySlot(gear); slots[1]=new DummySlot(bare);
            int index=0;
            var manager=GameProxy.Make<IPlayerInventoryManager>((m,_)=>m=="get_ActiveHotbarSlot"?slots[index]:null);
            using var hand=new GearTimers(inv,runtime,player,"hotbar",manager);
            Require(runtime.List(player,false).Length==count);
            Run("equipment/hotbar-cycle",count,()=>{
                index=1;hand.HandsChanged();index=0;hand.HandsChanged();
            });
            Require(runtime.List(player,false).Length==count);
        }
    }
}
