using HarmonyLib;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

namespace Aura;

[Flags]
internal enum SpeedAction { Smithing = 1 }

internal sealed class ActionSpeed : ScaledMultiplier
{
    internal SpeedAction Actions { get; private set; }

    public override void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Properties().Any(p => p.Name is not ("type" or "actions" or "multiplier" or "scaling"))
            || settings["actions"] is not JArray { Count: > 0 } actions)
            throw AuraValidationException.ForField(settings, "actions", "actionSpeed requires whileEnabled and a nonempty actions array");
        foreach (var token in actions)
        {
            var action = token.Type == JTokenType.String && (string?)token == "smithing"
                ? SpeedAction.Smithing : throw new ArgumentException("Unknown action. Supported actions: smithing");
            if ((Actions & action) != 0) throw new ArgumentException("Duplicate speed action");
            Actions |= action;
        }
        Multiplier = Definition.Number(settings, "multiplier");
        if (Multiplier <= 0) throw AuraValidationException.ForField(settings, "multiplier", "Expected a positive speed multiplier");
        Scale = Scaling.Read(settings["scaling"]);
    }
}

internal sealed partial class Effects
{
    private bool actionSpeedEnabled = true;

    internal void SetActionSpeed(bool enabled)
    {
        if (actionSpeedEnabled == enabled) return;
        actionSpeedEnabled = enabled;
        RefreshSwitch(e => e.HasActionSpeed);
    }
}

internal static class SmithingSpeed
{
    internal const string Key = "aura:smithingSpeed";

    internal static void Publish(Entity host, float value)
    {
        var tree = host.WatchedAttributes;
        if (value == 1)
        {
            if (tree.HasAttribute(Key)) tree.RemoveAttribute(Key);
        }
        else if (tree.GetFloat(Key, 1) != value) tree.SetFloat(Key, value);
    }

    internal static void Patch(Harmony harmony)
    {
        var start = AccessTools.DeclaredMethod(typeof(ItemHammer), "startHitAction",
            [typeof(ItemSlot), typeof(EntityAgent), typeof(bool)]);
        if (start == null) throw new MissingMethodException(nameof(ItemHammer), "startHitAction");
        harmony.Patch(start, postfix: new HarmonyMethod(typeof(SmithingSpeed), nameof(AfterStart)));
    }

    // Only vanilla's anvil and welding paths call this. Both callbacks are already registered.
    private static void AfterStart(ItemHammer __instance, ItemSlot __0, EntityAgent __1)
    {
        if (__1 is not EntityPlayer player) return;
        float speed = player.WatchedAttributes.GetFloat(Key, 1);
        if (speed == 1 || !float.IsFinite(speed)) return;
        string code = __instance.GetHeldTpHitAnimation(__0, player);
        if (string.IsNullOrEmpty(code)) return;
        Adjust(player.TpAnimManager, code, speed);
        if (player.World is Vintagestory.API.Client.IClientWorldAccessor world && world.Player?.Entity == player &&
            !ReferenceEquals(player.TpAnimManager, player.SelfFpAnimManager))
            Adjust(player.SelfFpAnimManager, code, speed);
    }

    // Mirror 1.23's held-hit multiplier on both APIs, preserving vanilla's configured
    // callback frames, current progress and any speed adjustment made before the strike.
    internal static void Adjust(PlayerAnimationManager? manager, string code, float speed)
    {
        if (manager == null || speed == 1) return;
        var active = manager.ActiveAnimationsByAnimCode;
        foreach (var (animation, meta) in active)
        {
            if (meta.Code == null || !meta.Code.StartsWith(code, StringComparison.OrdinalIgnoreCase) ||
                meta.Code.AsSpan(code.Length) is not ("" or "-fp" or "-ifp")) continue;
            var adjusted = meta.Clone();
            adjusted.AnimationSpeed *= speed;
            active[animation] = adjusted;
            if (manager.Animator?.GetAnimationState(animation) is { Active: true } running)
                running.meta = adjusted;
            manager.AnimationsDirty = true;
            return;
        }
    }
}
