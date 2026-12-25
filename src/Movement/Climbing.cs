using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.IO.Enumeration;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace Aura;

internal sealed record WallRule(bool Jump, bool Forward, double Reach, bool FallCatch, bool Hang);
internal sealed record WallSettings(string Exclusions, WallRule[] Rules);

internal sealed class WallClimbing : IAuraOperation
{
    internal WallRule Rule { get; private set; } = null!;

    public void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Properties().Any(p => p.Name is not
            ("type" or "requireJump" or "requireForward" or "touchDistance" or "allowFallCatch" or "allowHanging")))
            throw new ArgumentException("Expected continuous wall climbing settings");
        bool Flag(string key, bool fallback) => settings[key] == null ? fallback :
            settings[key]!.Type == JTokenType.Boolean ? (bool)settings[key]! : throw new ArgumentException(key+" must be boolean");
        double reach = settings["touchDistance"] == null ? .1 : Definition.Number(settings["touchDistance"]);
        if (reach < 0 || reach > 1) throw AuraValidationException.ForField(settings, "touchDistance", "touchDistance must be between 0 and 1 block");
        Rule = new(Flag("requireJump",true), Flag("requireForward",true), reach,
            Flag("allowFallCatch",false), Flag("allowHanging",true));
    }
}

internal sealed class WallFilter(string exclusions)
{
    internal const string Defaults = "game:rockpolished-*, game:polishedrockold-*, game:polishedrockslab-*, " +
        "game:lichenrockpolished-*, game:mossyrockpolished-*, game:ice-*, game:lakeice, game:glacierice, " +
        "game:packedglacierice, game:glass-*, game:glassslab-*, game:glasspane-*, game:metalblock-*, game:metalsheet-*, " +
        "game:tile-*, game:tileslab-*";

    private readonly string[] patterns = exclusions.Split(',',StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(p => p.Contains(':') || p == "*" ? p : "game:"+p).ToArray();
    private readonly Dictionary<Block,bool> cache = new();

    internal bool Excluded(Block block)
    {
        if (patterns.Length == 0) return false;
        if (cache.TryGetValue(block,out bool result)) return result;
        string code = block.Code.ToString();
        return cache[block] = patterns.Any(p => FileSystemName.MatchesSimpleExpression(p,code,ignoreCase:true));
    }
}

internal sealed partial class Effects
{
    private bool climbingEnabled = true;
    private string wallExclusions = WallFilter.Defaults;

    internal void SetClimbing(bool enabled, string exclusions)
    {
        bool changed = exclusions != wallExclusions;
        wallExclusions = exclusions;
        if (enabled != climbingEnabled)
        {
            climbingEnabled = enabled;
            RefreshSwitch(d => d.HasClimbing);
        }
        else if (changed && enabled)
            foreach (var host in active.Keys.ToArray()) SyncWalls(host);
    }

    private void SyncWalls(Entity host)
    {
        if (host is not EntityPlayer) return;
        List<WallRule>? rules = null;
        if (climbingEnabled && active.TryGetValue(host,out var map))
            foreach (var e in map.Values)
            {
                if (e.Count == 0 || !e.Definition.HasClimbing) continue;
                foreach (var op in e.Definition.Operations)
                    if (op is WallClimbing wall) (rules ??= new()).Add(wall.Rule);
            }
        var attrs = host.WatchedAttributes;
        if (rules == null)
        {
            if (attrs.HasAttribute(Climbing.Key)) attrs.RemoveAttribute(Climbing.Key);
            return;
        }
        string json = JsonConvert.SerializeObject(new WallSettings(wallExclusions,rules.ToArray()));
        if (attrs.GetString(Climbing.Key) != json) attrs.SetString(Climbing.Key,json);
    }
}

internal static class Climbing
{
    internal const string Key = "aura:wallClimbing", SpeedKey = "aura:climbingSpeed";
    private static readonly ConditionalWeakTable<EntityControls,Grip> grips = new();

    internal static void SetSpeed(Entity host, float speed)
    {
        var attrs = host.WatchedAttributes;
        if (speed == 1)
        {
            if (attrs.HasAttribute(SpeedKey)) attrs.RemoveAttribute(SpeedKey);
        }
        else if (attrs.GetFloat(SpeedKey,1) != speed) attrs.SetFloat(SpeedKey,speed);
    }

    internal static void Clear(Entity host)
    {
        SetSpeed(host,1);
        if (host.WatchedAttributes.HasAttribute(Key)) host.WatchedAttributes.RemoveAttribute(Key);
    }

    // One state per physics controller. A new snapshot invalidates previous grips and block matches.
    private sealed class Grip
    {
        internal string? Json;
        internal WallSettings Settings = null!;
        internal WallFilter Filter = null!;
        internal readonly BlockPos Cell = new(0);
        internal BlockFacing? Face;
        internal int Dimension;
    }

    internal static bool Resolve(EntityControls controls, EntityBehaviorControlledPhysics physics, EntityPos pos)
    {
        if (physics.entity is not EntityPlayer player) return controls.IsClimbing;
        string? json = player.WatchedAttributes.GetString(Key);
        if (json == null)
        {
            if (grips.TryGetValue(controls,out _)) grips.Remove(controls);
            return controls.IsClimbing;
        }
        if (controls.IsClimbing || controls.IsFlying || controls.Gliding || controls.Backward ||
            !player.Alive || player.Properties?.CanClimb != true)
        {
            if (grips.TryGetValue(controls,out var old)) old.Face = null;
            return controls.IsClimbing;
        }

        var grip = grips.GetOrCreateValue(controls);
        if (grip.Json != json)
        {
            grip.Settings = JsonConvert.DeserializeObject<WallSettings>(json)!;
            grip.Filter = new(grip.Settings.Exclusions);
            grip.Json = json;
            grip.Face = null;
        }
        var previous = grip.Dimension == pos.Dimension ? grip.Face : null;
        grip.Face = null;
        grip.Dimension = pos.Dimension;
        foreach (var rule in grip.Settings.Rules)
        {
            if (previous == null)
            {
                if (rule.Jump && !controls.Jump || rule.Forward && !controls.Forward ||
                    !rule.FallCatch && !player.OnGround && pos.Motion.Y < 0) continue;
            }
            else if (!rule.Hang && !controls.Jump && !controls.Sneak) continue;

            foreach (var face in BlockFacing.HORIZONTALS)
            {
                if (previous != null && face != previous) continue;
                var normal = face.Normali;
                if (previous == null && rule.Forward &&
                    controls.WalkVector.X * normal.X + controls.WalkVector.Z * normal.Z <= 1e-8) continue;
                if (!Touches(player,pos,face,grip,rule.Reach)) continue;
                grip.Face = face;
                player.ClimbingOnFace = face;
                controls.IsClimbing = true;
                if (!controls.Jump && !controls.Sneak) pos.Motion.Y = 0;
                return true;
            }
        }
        return false;
    }

    // Check vertical faces beside the body, excluding the floor, ceiling and horizontal ladder contacts.
    private static bool Touches(EntityPlayer player, EntityPos pos, BlockFacing face, Grip grip, double reach)
    {
        var body = player.CollisionBox;
        var blocks = player.World.BlockAccessor;
        var cell = grip.Cell;
        cell.SetDimension(pos.Dimension);
        int dx = face.Normali.X, dz = face.Normali.Z;
        double edge = dx != 0 ? pos.X + (dx > 0 ? body.X2 : body.X1) : pos.Z + (dz > 0 ? body.Z2 : body.Z1);
        int sign = dx + dz;
        const double epsilon = 1e-5;
        int from = (int)Math.Floor(edge + sign * epsilon);
        int to = (int)Math.Floor(edge + sign * (reach + epsilon));
        double bottom = pos.Y + body.Y1, top = pos.Y + body.Y2;
        for (int plane = from; sign * (to - plane) >= 0; plane += sign)
        for (int y = (int)Math.Floor(bottom); y < top; y++)
        {
            cell.Set(dx == 0 ? (int)Math.Floor(pos.X) : plane,y,dz == 0 ? (int)Math.Floor(pos.Z) : plane);
            var block = blocks.GetBlock(cell,BlockLayersAccess.Default);
            var boxes = block.GetCollisionBoxes(blocks,cell);
            if (boxes == null) continue;
            foreach (var box in boxes)
            {
                if (cell.Y + box.Y2 <= bottom + epsilon || cell.Y + box.Y1 >= top - epsilon) continue;
                if (dx == 0 ? cell.X + box.X2 <= pos.X + body.X1 || cell.X + box.X1 >= pos.X + body.X2
                            : cell.Z + box.Z2 <= pos.Z + body.Z1 || cell.Z + box.Z1 >= pos.Z + body.Z2) continue;
                double surface = plane + (dx > 0 ? box.X1 : dx < 0 ? box.X2 : dz > 0 ? box.Z1 : box.Z2);
                double gap = sign * (surface - edge);
                if (gap < -epsilon || gap > reach + epsilon) continue;
                if (block.IsClimbable(cell) || grip.Filter.Excluded(block)) return false;
                player.ClimbingOnCollBox = box;
                return true;
            }
        }
        return false;
    }

    internal static void Patch(Harmony harmony)
    {
        harmony.Patch(AccessTools.DeclaredMethod(typeof(EntityBehaviorControlledPhysics),"ApplyTests"),
            transpiler:new HarmonyMethod(typeof(Climbing),nameof(Physics)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Block),nameof(Block.OnEntityCollide)),
            transpiler:new HarmonyMethod(typeof(Climbing),nameof(LadderPush)));
    }

    // Vanilla finishes ladder detection immediately before checking IsClimbing for local vertical movement.
    // Keep gravity, stepping, fall tracking and the original movement calculation in the same physics pass.
    private static IEnumerable<CodeInstruction> Physics(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var type = typeof(EntityBehaviorControlledPhysics);
        var up = AccessTools.Field(type,"climbUpSpeed");
        var down = AccessTools.Field(type,"climbDownSpeed");
        var flag = AccessTools.Field(typeof(EntityControls),nameof(EntityControls.IsClimbing));
        int speed = code.FindIndex(i => i.LoadsField(up));
        int check = speed < 0 ? -1 : code.FindLastIndex(speed,i => i.LoadsField(flag));
        if (check < 0 || !code.Any(i => i.LoadsField(down)))
            throw new InvalidOperationException("Aura could not locate vanilla climbing controls");
        for (int i=0; i<code.Count; i++)
        {
            if (i == check)
            {
                yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[i]);
                yield return new CodeInstruction(OpCodes.Ldarg_1);
                yield return CodeInstruction.Call(typeof(Climbing),nameof(Resolve));
                continue;
            }
            yield return code[i];
            if (code[i].LoadsField(up) || code[i].LoadsField(down))
            {
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return CodeInstruction.Call(typeof(Climbing),nameof(ScaleSpeed));
            }
        }
    }

    internal static float ScaleSpeed(float amount, EntityBehaviorControlledPhysics physics) =>
        amount * physics.entity.WatchedAttributes.GetFloat(SpeedKey,1);

    // Vanilla also pushes an entity up on horizontal ladder collision, independently of Jump.
    private static IEnumerable<CodeInstruction> LadderPush(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var i in instructions)
        {
            yield return i;
            if (i.opcode == OpCodes.Ldc_R8 && i.operand is double value && value == .04)
            {
                yield return new CodeInstruction(OpCodes.Ldarg_2);
                yield return CodeInstruction.Call(typeof(Climbing),nameof(ScalePush));
            }
        }
    }

    private static double ScalePush(double amount, Entity entity) => amount * entity.WatchedAttributes.GetFloat(SpeedKey,1);
}
