using Aura;
using HarmonyLib;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;

internal static class PlayerVisibilityTests
{
    private sealed class Player : EntityPlayer
    {
        public int Rebuilds;
        public override ItemSlot LeftHandItemSlot => null!;
        public override void MarkShapeModified() => Rebuilds++;
    }

    // Same hook boundaries as PML, without needing a graphics context or an optional mod.
    private sealed class Wearables(Entity entity) : EntityBehavior(entity)
    {
        public int Count;
        public override string PropertyName() => "test-wearables";
        // RC.1 accepts a missing list. The 1.22.8 contract requires a non-null result.
        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void OnTesselation(ref Shape shape, string path, ref bool cloned, [AllowNull] ref string[] removed)
            => removed ??= [];
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ProcessSlot(ItemSlot slot, IInventory inventory, ref Shape shape, ref string[] removed) => Count++;
    }

    private static ShapeElement Part(string name, params ShapeElement[] children)
    {
        var part = new ShapeElement { Name = name, Children = children, JointId = 3 };
        part.FacesResolved![0] = new ShapeElementFace();
        return part;
    }

    internal static void Run(Action<bool,string> check)
    {
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        string[] names = ["leftWing","rightWing"];
        catalog.RegisterPlayerShapePart("wings:feathers", names);
        names[0] = "changed";
        void Reject(Action action)
        {
            try { action(); throw new Exception("Invalid visibility part accepted"); }
            catch (ArgumentException) { }
        }
        Reject(() => catalog.RegisterPlayerShapePart("wings:feathers", "other"));
        Reject(() => catalog.RegisterPlayerShapePart("helmet", "head"));
        Reject(() => catalog.RegisterPlayerShapePart("other:none"));
        catalog.CloseRegistration();
        Reject(() => catalog.RegisterPlayerShapePart("other:wings", "wing"));
        Definition Spec(string code, string parts) => catalog.Compile(EffectSpec.Parse($$"""
            {"code":"test:{{code}}","duration":{"type":"permanent"},
             "operations":[{"type":"aura:hidePlayerShape","parts":[{{parts}}]}]}
            """));
        Reject(() => Spec("typo", "'wings:missing'"));
        check(true,"player parts require unique, registered and namespaced definitions before assets load");
        var effects = new Effects(catalog, () => 0, () => new(30,24,30,360), e => throw e, _ => {}, () => {});
        var player = new Player();
        using var client = new PlayerVisibilityClient(null);
        client.Attach(player);
        client.Attach(player);
        PlayerVisibility Read() => PlayerVisibilityClient.Get(player);
        int writes = 0;
        player.WatchedAttributes.RegisterModifiedListener(HidePlayerShape.Key, () => writes++);
        var first = Spec("first", "'player','tag'");
        var duplicate = Spec("duplicate", "'tag'");
        check(!effects.Apply(new TestHost(), first, "first", 1, true),"visibility is player-only");
        check(effects.Apply(player,first,"first",1,true) && Read().Mask == (HiddenParts.Player|HiddenParts.Tag)
            && writes == 1 && player.Rebuilds == 1,"combined visibility publishes and marks the shape once");
        check(effects.Apply(player,duplicate,"duplicate",1,true) && writes == 1,"redundant sources do not publish");
        effects.Remove(player,"first");
        check(Read().Mask == HiddenParts.Tag && player.Rebuilds == 2,"overlapping part survives first source removal");
        effects.Apply(player,Spec("hands","'held'"),"hands",1,true);
        effects.Enable(player,"duplicate",false);
        check(Read().Mask == HiddenParts.Held && player.Rebuilds == 2,"held items and tags avoid mesh rebuilds");
        var beforeMap=writes;
        check(effects.Apply(player,Spec("conceal","'map'"),"map",1,true) &&
            Read().Mask==(HiddenParts.Held|HiddenParts.Map) && player.Rebuilds==2 && writes==beforeMap+1,
            "map concealment is independent of the model and overhead tag");
        effects.Apply(player,Spec("second","'map'"),"othermap",1,true);
        effects.Remove(player,"map");
        check(Read().Hides(HiddenParts.Map) && writes==beforeMap+1,"stacked map sources share one visibility transition");
        effects.Enable(player,"othermap",false);
        check(Read().Mask==HiddenParts.Held && writes==beforeMap+2 && player.Rebuilds==2,
            "suppressing the final map source leaves held visibility alone");
        effects.Enable(player,"othermap",true);
        check(Read().Hides(HiddenParts.Map),"resuming a map source restores concealment");
        effects.Remove(player,"othermap");
        effects.Apply(player,Spec("wings","'wings:feathers'"),"wings",1,true);
        var original = new Shape { Elements = [Part("body",Part("leftWing",Part("feather")),Part("helmet"))] };
        var shape = original.Clone();
        PlayerVisibility.HideFaces(shape.Elements,Read().Elements);
        var root = shape.Elements![0];
        check(root.HasFaces() && !root.Children![0].HasFaces() && !root.Children[0].Children![0].HasFaces()
            && root.Children[0].JointId == 3 && root.Children[1].HasFaces() && original.Elements![0].Children![0].HasFaces(),
            "custom parts hide only the matching subtree and preserve joints and shared faces");
        var chest = new ItemSlotCharacter(EnumCharacterDressType.ArmorBody,null!);
        var shirt = new ItemSlotCharacter(EnumCharacterDressType.UpperBodyOver,null!);
        var bag = new InventoryGeneric(1,GlobalConstants.backpackInvClassName,"1",null);
        check(PlayerVisibility.SlotPart(chest)==HiddenParts.Armor && PlayerVisibility.SlotPart(shirt)==HiddenParts.Worn &&
            PlayerVisibility.SlotPart(bag[0])==HiddenParts.Backpack && PlayerVisibility.SlotPart(new ItemSlot(null!))==HiddenParts.None,
            "armor, worn, backpack and unknown inventory classification");
        var patches = new PatchGroups();
        try
        {
            patches.Install("visibility", PlayerVisibilityClient.Patch);
            patches.Install("visibilitypml", h => PlayerVisibilityClient.PatchModelLib(h, typeof(Wearables)));
            if (patches.Failed("visibility") || patches.Failed("visibilitypml")) throw new Exception(patches.Describe(""));
            check(true,"vanilla visibility hooks and optional wearable hook fixture install");
            effects.Apply(player,Spec("ghost","'player','worn','backpack'"),"ghost",1,true);
            var wearer = new Wearables(player);
            bool cloned = false;
            shape = original;
            string[] removed = [];
            wearer.OnTesselation(ref shape, "", ref cloned, ref removed);
            wearer.ProcessSlot(chest,bag,ref shape,ref removed);
            wearer.ProcessSlot(shirt,bag,ref shape,ref removed);
            wearer.ProcessSlot(bag[0],bag,ref shape,ref removed);
            check(cloned && !shape.Elements![0].HasFaces() && original.Elements![0].HasFaces() && wearer.Count == 1,
                "optional wearable path hides cloned body and skips clothing and backpacks while retaining armor");
        }
        finally { patches.Remove(); }
        client.Detach(player,null!);
        check(Read().Mask == HiddenParts.None,"client releases despawned player state");
        client.Attach(player);
        check(Read().Hides(HiddenParts.Player) && Read().Elements.Length == 2,"late observer reads current visibility");
        effects.Detach(player);
        check(Read().Mask == HiddenParts.None && Read().Elements.Length == 0,"server detach clears every hidden part");
    }
}
