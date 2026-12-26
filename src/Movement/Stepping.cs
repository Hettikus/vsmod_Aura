using HarmonyLib;
using Newtonsoft.Json.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace Aura;

internal enum MovementKind { StepHeight, StepSpeed, ClimbSpeed, FallGravity, GroundSpeed, TerrainResistance }

internal sealed class MovementModifier : IAuraOperation
{
    internal MovementKind Kind { get; private set; }
    internal bool Multiply { get; private set; }
    internal Scaling? Scale { get; private set; }
    internal GroundRule? Ground { get; private set; }
    private double value;

    public void Configure(JObject settings, bool periodic)
    {
        Kind = (string?)settings["type"] switch
        {
            "aura:stepHeight" => MovementKind.StepHeight,
            "aura:stepUpSpeed" => MovementKind.StepSpeed,
            "aura:climbingSpeed" => MovementKind.ClimbSpeed,
            "aura:groundSpeed" => MovementKind.GroundSpeed,
            "aura:terrainPenaltyResistance" => MovementKind.TerrainResistance,
            "aura:fallGravity" => MovementKind.FallGravity,
            _ => throw new ArgumentException("Unknown movement modifier")
        };
        bool terrain = Kind is MovementKind.GroundSpeed or MovementKind.TerrainResistance;
        if (periodic || settings.Properties().Any(p => p.Name is not ("type" or "operation" or "value" or "scaling")
            && !(terrain && p.Name is "terrain" or "subject")))
            throw new ArgumentException("Movement modifiers require a continuous numeric operation");
        if (terrain) Ground = GroundRule.Read(settings,Kind == MovementKind.TerrainResistance);
        if (Kind == MovementKind.TerrainResistance)
        {
            value = Definition.Number(settings,"value");
            if (value is < 0 or > 1 || settings["operation"] != null)
                throw AuraValidationException.ForField(settings,"value","A resistance from 0 to 1 without an operation field");
            Scale = Scaling.Read(settings["scaling"]);
            return;
        }
        bool factorOnly = Kind != MovementKind.StepHeight;
        Multiply = ((string?)settings["operation"] ?? (factorOnly ? "multiply" : "add")) switch
        {
            "add" when !factorOnly => false,
            "multiply" => true,
            _ => throw AuraValidationException.ForField(settings, "operation", "Expected add or multiply for height, multiply only for speed and fall gravity")
        };
        value = Definition.Number(settings, "value");
        if (Multiply && (value < 0 || factorOnly && value == 0))
            throw AuraValidationException.ForField(settings, "value", "Expected a nonnegative height multiplier or positive speed or gravity multiplier");
        Scale = Scaling.Read(settings["scaling"]);
    }

    internal double Scaled(double factor) => Kind == MovementKind.TerrainResistance ? Math.Clamp(value * factor,0,1) :
        Multiply ? 1 + (value - 1) * factor : value * factor;

    internal bool Sample(Effect e, double? factor = null)
    {
        double next = Scaled((factor ?? Scale?.Factor(e.Link?.Stack, e.Host) ?? 1) * e.Response.Magnitude);
        if (Multiply) next = Math.Max(0, next);
        var values = e.MovementValues ??= new();
        if (values.TryGetValue(this, out double previous) && previous == next) return false;
        values[this] = next;
        return true;
    }
}

internal sealed partial class Effects
{
    private bool steppingEnabled = true;

    internal void SetStepping(bool enabled)
    {
        if (enabled == steppingEnabled) return;
        steppingEnabled = enabled;
        RefreshSwitch(d => d.HasStepping);
    }

    private bool MovementEnabled(MovementModifier op) => op.Kind switch
    {
        MovementKind.ClimbSpeed => climbingEnabled,
        MovementKind.FallGravity or MovementKind.GroundSpeed or MovementKind.TerrainResistance => true,
        _ => steppingEnabled
    };

    private void SyncMovement(Entity host)
    {
        List<GroundRule>? ground = null;
        double add = 0, heightLog = 0, speedLog = 0, climbLog = 0, gravityLog = 0;
        if (active.TryGetValue(host, out var map))
            foreach (var e in map.Values)
            {
                if (e.Count == 0 || e.MovementValues == null) continue;
                foreach (var (op, value) in e.MovementValues)
                    if (op.Ground is {} rule)
                    {
                        if (value != (rule.Resistance ? 0 : 1)) (ground ??= new()).Add(rule with { Value = value });
                    }
                    else if (op.Kind == MovementKind.FallGravity) gravityLog += Math.Log(value);
                    else if (op.Kind == MovementKind.ClimbSpeed) climbLog += Math.Log(value);
                    else if (op.Kind == MovementKind.StepSpeed) speedLog += Math.Log(value);
                    else if (op.Multiply) heightLog += Math.Log(value);
                    else add += value;
            }
        GroundMovement.Publish(host,ground);
        FallGravity.Publish(host, (float)Math.Clamp(Math.Exp(gravityLog), .05, 3));
        Climbing.SetSpeed(host, (float)Math.Clamp(Math.Exp(climbLog), .5, 2));
        Stepping.Publish(host, add, Math.Exp(Math.Min(700, heightLog)), (float)Math.Clamp(Math.Exp(speedLog), .5, 2));
    }
}

internal static class Stepping
{
    internal const string Key = "aura:stepping";

    internal static void Publish(Entity host, double add = 0, double height = 1, float speed = 1)
    {
        var attrs = host.WatchedAttributes;
        var old = attrs.GetTreeAttribute(Key);
        if (add == 0 && height == 1 && speed == 1)
        {
            if (old != null) attrs.RemoveAttribute(Key);
            return;
        }
        if (old != null && old.GetDouble("add") == add && old.GetDouble("height") == height &&
            old.GetFloat("speed") == speed) return;
        var tree = new TreeAttribute();
        tree.SetDouble("add", add);
        tree.SetDouble("height", height);
        tree.SetFloat("speed", speed);
        attrs[Key] = tree;
        attrs.MarkPathDirty(Key);
    }

    internal static void Patch(Harmony harmony)
    {
        var basic = typeof(EntityBehaviorControlledPhysics);
        var player = typeof(EntityBehaviorPlayerPhysics);
        HarmonyMethod Hook(string name) => new(typeof(Stepping), name);
        foreach (var type in new[] { basic, player })
            harmony.Patch(AccessTools.DeclaredMethod(type, "HandleSteppingOnBlocks"),
                prefix: Hook(nameof(Begin)), finalizer: Hook(nameof(End)));
        harmony.Patch(AccessTools.DeclaredMethod(basic, "FindSteppableCollisionboxSmooth"), postfix: Hook(nameof(FilterPlayer)));
        harmony.Patch(AccessTools.DeclaredMethod(basic, "FindSteppableCollisionBox"), postfix: Hook(nameof(FilterCreature)));
        harmony.Patch(AccessTools.DeclaredMethod(player, "TryStepSmooth"), transpiler: Hook(nameof(ScaleLift)));
        // In 1.23 the additional collider path uses the same speed helper.
        var colliders = player.GetMethod("tryStepOnColliders", BindingFlags.Instance | BindingFlags.NonPublic);
        if (colliders != null) harmony.Patch(colliders, transpiler: Hook(nameof(ScaleLift)));
    }

    // Only the current synchronous stepping call owns the temporary field values.
    internal readonly record struct Frame(EntityBehaviorControlledPhysics? Owner, float Height, float Speed, float Factor);
    [ThreadStatic] private static Frame current;
    internal readonly record struct Scope(bool Changed, Frame Previous);

    internal static void Begin(EntityBehaviorControlledPhysics __instance, EntityControls __3, out Scope __state)
    {
        __state = default;
        if (__3.IsClimbing || (__instance is EntityBehaviorPlayerPhysics && !__3.TriesToMove) ||
            __instance.entity.WatchedAttributes.GetTreeAttribute(Key) is not {} tree) return;
        __state = new(true, current);
        float speed = tree.GetFloat("speed", 1);
        current = new(__instance, __instance.StepHeight, __instance.stepUpSpeed, speed);
        double add = tree.GetDouble("add"), height = tree.GetDouble("height", 1);
        if (add != 0 || height != 1)
            __instance.StepHeight = (float)Math.Clamp((current.Height + add) * height, 0, 3.1251);
        if (__instance is not EntityBehaviorPlayerPhysics) __instance.stepUpSpeed *= speed;
    }

    internal static void End(EntityBehaviorControlledPhysics __instance, Scope __state)
    {
        if (!__state.Changed) return;
        __instance.StepHeight = current.Height;
        __instance.stepUpSpeed = current.Speed;
        current = __state.Previous;
    }

    // Only test actual candidates above the original height. Vanilla keeps its ordinary steps.
    private static bool Exclude(EntityBehaviorControlledPhysics physics, Cuboidd box, double foot)
    {
        if (box.Y2 - foot <= current.Height) return false;
        var pos = new BlockPos((int)Math.Floor((box.X1 + box.X2) / 2), (int)Math.Ceiling(box.Y2) - 1,
            (int)Math.Floor((box.Z1 + box.Z2) / 2), physics.entity.Pos.Dimension);
        return physics.entity.World.BlockAccessor.GetBlock(pos).IsClimbable(pos);
    }

    private static void FilterPlayer(EntityBehaviorControlledPhysics __instance, Cuboidd __0, List<Cuboidd>? __result)
    {
        if (__result == null || current.Owner != __instance || __instance.StepHeight <= current.Height) return;
        for (int i = __result.Count - 1; i >= 0; i--)
            if (Exclude(__instance, __result[i], __0.Y1)) __result.RemoveAt(i);
    }

    private static void FilterCreature(EntityBehaviorControlledPhysics __instance, Cuboidd __0, ref Cuboidd? __result)
    {
        if (__result != null && current.Owner == __instance && __instance.StepHeight > current.Height &&
            Exclude(__instance, __result, __0.Y1)) __result = null;
    }

    internal static double Adjust(double amount, EntityBehaviorControlledPhysics physics) =>
        current.Owner == physics ? amount * current.Factor : amount;

    // Scale only upward motion. Changing dtFac itself would also change horizontal collision handling.
    private static IEnumerable<CodeInstruction> ScaleLift(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        bool helper = code.Any(i => i.operand is MethodInfo { Name: "getStepUpSpeed" });
        int matches = 0;
        for (int i = 0; i < code.Count; i++)
        {
            yield return code[i];
            // 1.22 computes elevateFactor * dtFac inline. Leave the speed constants to other mods.
            if (helper ? code[i].operand is MethodInfo { Name: "getStepUpSpeed" } :
                i >= 2 && code[i].opcode == OpCodes.Mul && code[i-1].opcode == OpCodes.Conv_R8 && code[i-2].IsLdarg(4))
            {
                matches++;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return CodeInstruction.Call(typeof(Stepping), nameof(Adjust));
            }
        }
        if (matches == 0) throw new InvalidOperationException("Aura could not locate the vanilla stepping speed calculation");
    }
}
