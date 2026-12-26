using HarmonyLib;
using System.Runtime.CompilerServices;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.GameContent;

namespace Aura;

// Publish whole immutable snapshots. Player Model Lib can assemble a mesh on a worker thread.
internal sealed record PlayerVisibility(HiddenParts Mask, string[] Elements)
{
    internal static readonly PlayerVisibility Visible = new(HiddenParts.None, []);
    internal bool Hides(HiddenParts part) => (Mask & part) != 0;

    internal bool MeshChanged(PlayerVisibility next) =>
        ((Mask ^ next.Mask) & HiddenParts.Mesh) != 0 || !Elements.AsSpan().SequenceEqual(next.Elements);

    internal static HiddenParts SlotPart(ItemSlot slot) => slot switch
    {
        ItemSlotCharacter { Type: EnumCharacterDressType.ArmorHead or EnumCharacterDressType.ArmorBody
            or EnumCharacterDressType.ArmorLegs } => HiddenParts.Armor,
        ItemSlotCharacter { Type: >= EnumCharacterDressType.Head and <= EnumCharacterDressType.UpperBodyOver } => HiddenParts.Worn,
        _ when slot.Inventory?.ClassName == GlobalConstants.backpackInvClassName => HiddenParts.Backpack,
        _ => HiddenParts.None
    };

    // Preserve all joints, attachment points and parents. Only change the per-instance face arrays.
    internal static void HideFaces(ShapeElement[]? elements, string[]? names = null)
    {
        if (elements == null) return;
        foreach (var element in elements)
        {
            bool hidden = names == null || Array.IndexOf(names, element.Name) >= 0;
            if (hidden && element.FacesResolved is {} faces) Array.Clear(faces);
            HideFaces(element.Children, hidden ? null : names);
        }
    }
}

internal sealed class PlayerVisibilityClient : IDisposable
{
    private readonly ICoreClientAPI? api;
    private readonly Dictionary<EntityPlayer,Action> listeners = new();
    private sealed class State { internal volatile PlayerVisibility Current = PlayerVisibility.Visible; }
    private static readonly ConditionalWeakTable<EntityPlayer,State> players = new();

    internal PlayerVisibilityClient(ICoreClientAPI? api)
    {
        this.api = api;
        if (api == null) return;
        GameHooks.Patches.Install("visibility", Patch);
        if (api.ModLoader.IsModEnabled("playermodellib"))
            GameHooks.Patches.Install("visibilitypml", harmony =>
                PatchModelLib(harmony, AccessTools.TypeByName("PlayerModelLib.WearablesTesselatorBehavior")
                    ?? throw new TypeLoadException("Player Model Lib wearable behavior unavailable")));
        api.Event.OnEntityLoaded += Attach;
        api.Event.OnEntitySpawn += Attach;
        api.Event.OnEntityDespawn += Detach;
    }

    internal static PlayerVisibility Get(Entity? entity) =>
        entity is EntityPlayer player && players.TryGetValue(player, out var state) ? state.Current : PlayerVisibility.Visible;

    internal void Attach(Entity entity)
    {
        if (entity is not EntityPlayer player || listeners.ContainsKey(player) || api?.World.Player?.Entity == player) return;
        var state = players.GetOrCreateValue(player);
        void Read()
        {
            var tree = player.WatchedAttributes.GetTreeAttribute(HidePlayerShape.Key);
            var next = tree == null ? PlayerVisibility.Visible :
                new PlayerVisibility(HidePlayerShape.Read(tree), HidePlayerShape.Names(tree));
            var previous = state.Current;
            state.Current = next;
            if (previous.MeshChanged(next)) player.MarkShapeModified();
        }
        listeners.Add(player, Read);
        player.WatchedAttributes.RegisterModifiedListener(HidePlayerShape.Key, Read);
        Read();
    }

    internal void Detach(Entity entity, EntityDespawnData reason)
    {
        if (entity is not EntityPlayer player || !listeners.Remove(player, out var listener)) return;
        player.WatchedAttributes.UnregisterListener(listener);
        players.Remove(player);
    }

    public void Dispose()
    {
        if (api != null)
        {
            api.Event.OnEntityLoaded -= Attach;
            api.Event.OnEntitySpawn -= Attach;
            api.Event.OnEntityDespawn -= Detach;
        }
        foreach (var player in listeners.Keys.ToArray()) Detach(player, null!);
    }

    private static HarmonyMethod Hook(string name) => new(typeof(PlayerVisibilityClient), name);

    internal static void Patch(Harmony h)
    {
        h.Patch(AccessTools.DeclaredMethod(typeof(EntityBehaviorPlayerInventory), "OnTesselation"),
            prefix: Hook(nameof(BeforeWearables)));
        var attach = AccessTools.GetDeclaredMethods(typeof(EntityBehaviorContainer)).Single(m =>
            m.Name == "addGearToShape" && m.GetParameters()[1].ParameterType == typeof(ItemSlot));
        h.Patch(attach, prefix: Hook(nameof(BeforeGear)));
        h.Patch(AccessTools.DeclaredMethod(typeof(EntityBehaviorTexturedClothing), "reloadSkin"),
            prefix: Hook(nameof(BeforeSkin)), finalizer: Hook(nameof(RestoreSkin)));
        h.Patch(AccessTools.DeclaredMethod(typeof(EntityPlayer), "OnTesselation"),
            postfix: Hook(nameof(AfterPlayer)));
        h.Patch(AccessTools.DeclaredMethod(typeof(EntityPlayerShapeRenderer), "RenderHeldItem"),
            prefix: Hook(nameof(BeforeHeld)));
        h.Patch(AccessTools.DeclaredMethod(typeof(EntityBehaviorNameTag), "OnRenderFrame"),
            prefix: Hook(nameof(BeforeTag)));
    }

    internal static void PatchModelLib(Harmony h, Type wearables)
    {
        // PML replaces vanilla inventory tesselation. ProcessSlot handles both clothing and backpacks.
        h.Patch(AccessTools.DeclaredMethod(wearables, "OnTesselation"), prefix: Hook(nameof(BeforeWearables)));
        h.Patch(AccessTools.DeclaredMethod(wearables, "ProcessSlot"), prefix: Hook(nameof(BeforeModelSlot)));
    }

    private static void BeforeWearables(EntityBehavior __instance, ref Shape __0, ref bool __2)
    {
        if (!Get(__instance.entity).Hides(HiddenParts.Player) || __0 == null) return;
        if (!__2) { __0 = __0.Clone(); __2 = true; }
        PlayerVisibility.HideFaces(__0.Elements);
    }

    private static bool BeforeGear(EntityBehaviorContainer __instance, Shape __0, ItemSlot __1, ref Shape __result)
    {
        if (!Get(__instance.entity).Hides(PlayerVisibility.SlotPart(__1))) return true;
        __result = __0;
        return false;
    }

    private static bool BeforeModelSlot(EntityBehavior __instance, ItemSlot __0) =>
        !Get(__instance.entity).Hides(PlayerVisibility.SlotPart(__0));

    private static void BeforeSkin(EntityBehaviorTexturedClothing __instance, out bool __state)
    {
        __state = __instance.hideClothing;
        if (Get(__instance.entity).Hides(HiddenParts.Worn)) __instance.hideClothing = true;
    }

    private static void RestoreSkin(EntityBehaviorTexturedClothing __instance, bool __state) =>
        __instance.hideClothing = __state;

    private static void AfterPlayer(EntityPlayer __instance, ref Shape __0)
    {
        var names = Get(__instance).Elements;
        if (names.Length == 0 || __0 == null) return;
        // A custom behavior may have replaced the shape. Never edit a shared asset or another player's gear.
        __0 = __0.Clone();
        PlayerVisibility.HideFaces(__0.Elements, names);
    }

    private static bool BeforeHeld(EntityPlayer ___entityPlayer) => !Get(___entityPlayer).Hides(HiddenParts.Held);
    private static bool BeforeTag(EntityBehaviorNameTag __instance) => !Get(__instance.entity).Hides(HiddenParts.Tag);
}
