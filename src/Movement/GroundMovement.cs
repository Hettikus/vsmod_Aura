using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.IO.Enumeration;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;

namespace Aura;

// A terrain filter belongs to one movement contribution. Crossing a block boundary
// never changes the effect's activation, its stacking slots or its lifetime.
internal sealed record TerrainFilter(string Layer, string[]? Blocks, EnumBlockMaterial[]? Materials,
    float? MinSpeed, float? MaxSpeed)
{
    private Dictionary<Block,bool>? matches;

    internal static TerrainFilter? Read(JToken? token)
    {
        if (token == null) return null;
        if (token is not JObject obj || !obj.HasValues || obj.Properties().Any(p =>
            p.Name is not ("blocks" or "materials" or "minSpeed" or "maxSpeed" or "layer")))
            throw AuraValidationException.At(token,"A terrain filter with layer, blocks, materials or speed bounds");
        string layer = obj["layer"] == null ? "both" : obj["layer"]!.ToString();
        if (layer is not ("below" or "inside" or "both"))
            throw AuraValidationException.ForField(obj,"layer","below, inside or both");
        string[]? List(string key, System.Func<string,bool> valid)
        {
            if (obj[key] == null) return null;
            if (obj[key] is not JArray { Count: > 0 } list ||
                list.Any(v => v.Type != JTokenType.String || !valid(v.ToString())))
                throw AuraValidationException.ForField(obj,key,"A nonempty array of valid " + key);
            return list.Select(v => v.ToString()).ToArray();
        }
        var blocks = List("blocks",s => Regex.IsMatch(s,@"\A[\w.*?-]+:[\w./*?-]+\z"));
        var materials = List("materials",s => Enum.IsDefined(typeof(EnumBlockMaterial),s));
        float? min = obj["minSpeed"] == null ? null : Definition.Number(obj,"minSpeed");
        float? max = obj["maxSpeed"] == null ? null : Definition.Number(obj,"maxSpeed");
        if (min < 0 || max < 0 || min > max)
            throw AuraValidationException.At(obj,"Nonnegative terrain speed bounds with minSpeed <= maxSpeed");
        return new(layer,blocks,materials?.Select(Enum.Parse<EnumBlockMaterial>).ToArray(),min,max);
    }

    internal bool Matches(Block block)
    {
        if (Materials != null && !Materials.Contains(block.BlockMaterial)) return false;
        if (Blocks == null) return true;
        matches ??= new();
        if (matches.TryGetValue(block,out bool found)) return found;
        if (block.Code != null)
        {
            string code = block.Code.ToString();
            foreach (string pattern in Blocks)
                if (FileSystemName.MatchesSimpleExpression(pattern,code,ignoreCase:true)) return matches[block] = true;
        }
        return matches[block] = false;
    }
}

internal sealed record GroundRule(bool Resistance, string Subject, TerrainFilter? Terrain, double Value)
{
    internal static GroundRule Read(JObject settings, bool resistance)
    {
        string subject = settings["subject"] == null ? "self" : settings["subject"]!.ToString();
        if (subject is not ("self" or "mount" or "both"))
            throw AuraValidationException.ForField(settings,"subject","self, mount or both");
        return new(resistance,subject,TerrainFilter.Read(settings["terrain"]),0);
    }
}

internal static class GroundMovement
{
    internal const string Key = "aura:groundMovement";
    private static readonly bool DryColliders = GameVersion.IsCompatibleApiVersion("1.23.0");
    // Mounted seats change. Cache only the behavior, never its current controller.
    private sealed class Mount(Entity host)
    {
        internal readonly IMountable? Seats = host.GetInterface<IMountable>();
    }
    private static readonly ConditionalWeakTable<Entity,Mount> mounts = new();
    private static readonly ConditionalWeakTable<string,GroundRule[]> rules = new();

    // TreeAttribute.GetString interns values. Scaled rules can change frequently.
    private static string? Read(Entity host) => (host.WatchedAttributes[Key] as StringAttribute)?.value;

    internal static void Publish(Entity host, List<GroundRule>? active = null)
    {
        var attrs = host.WatchedAttributes;
        if (active == null)
        {
            if (attrs.HasAttribute(Key)) attrs.RemoveAttribute(Key);
            return;
        }
        string json = JsonConvert.SerializeObject(active);
        if (Read(host) != json) attrs.SetString(Key,json);
    }

    internal static void Patch(Harmony harmony) =>
        harmony.Patch(AccessTools.DeclaredMethod(typeof(PModuleOnGround),nameof(PModuleOnGround.DoApply)),
            transpiler:new HarmonyMethod(typeof(GroundMovement),nameof(Insert)));

    // Retain the block vanilla already reads for drag. GetWalkSpeedMultiplier
    // fills insideBlock. Adjust only the multiplier consumed by ground movement.
    private static IEnumerable<CodeInstruction> Insert(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
    {
        var below = generator.DeclareLocal(typeof(Block));
        int reads = 0, calls = 0;
        foreach (var instruction in instructions)
        {
            yield return instruction;
            if (instruction.operand is not MethodInfo method) continue;
            if (method.Name == nameof(IBlockAccessor.GetBlockRaw) && method.ReturnType == typeof(Block))
            {
                reads++;
                yield return new(OpCodes.Dup);
                yield return new(OpCodes.Stloc,below);
            }
            if (method.Name == nameof(EntityAgent.GetWalkSpeedMultiplier) && reads == 1)
            {
                calls++;
                yield return new(OpCodes.Ldarg_2);
                yield return new(OpCodes.Castclass,typeof(EntityAgent));
                yield return new(OpCodes.Dup);
                yield return CodeInstruction.LoadField(typeof(EntityAgent),"insideBlock");
                yield return new(OpCodes.Ldloc,below);
                yield return CodeInstruction.Call(typeof(GroundMovement),nameof(Adjust));
            }
        }
        if (calls != 1 || reads != 1) throw new InvalidOperationException("Unexpected ground movement calculation");
    }

    private static double Adjust(double vanilla, EntityAgent host, Block? inside, Block below)
    {
        var own = Read(host);
        var controller = host is EntityPlayer ? null : mounts.GetValue(host,static h => new(h)).Seats?.Controller;
        var rider = controller is EntityAgent agent && agent.MountedOn?.Entity == host
            ? Read(agent) : null;
        if (own == null && rider == null || vanilla == 0) return vanilla;

        double y = host.Pos.InternalY;
        bool same = (int)(y - 0.05f) == (int)(y + 0.01f);
        if (same) inside = below;
        bool dry = DryColliders && !host.FeetInLiquid;
        float lower = dry && below.IsLiquid() ? 1 : below.WalkSpeedMultiplier;
        float upper = inside == null || dry && inside.IsLiquid() ? 1 : inside.WalkSpeedMultiplier;
        var factors = new Factors();
        if (own != null) factors.Apply(own,false,below,inside,same,lower,upper);
        if (rider != null) factors.Apply(rider,true,below,inside,same,lower,upper);
        double speed = vanilla * factors.Speed;
        // Creative players already cancel vanilla terrain multipliers.
        if (host is EntityPlayer player && player.Player?.WorldData.CurrentGameMode == EnumGameMode.Creative) return speed;
        return speed * Repair(lower,factors.Lower) * (same ? 1 : Repair(upper,factors.Upper));
    }

    // Work on each penalty separately. Bonuses, hard stops and unrelated
    // multipliers (gear, sprint, gait, etc.) retain their vanilla contributions.
    private static double Repair(float raw, double remaining) =>
        raw is > 0 and < 1 && remaining < 1 ? 1 + (1 - remaining) * (1 - raw) / raw : 1;

    private struct Factors()
    {
        internal double Speed = 1, Lower = 1, Upper = 1;
        internal void Apply(string json, bool mounted, Block below, Block? inside, bool same, float lower, float upper)
        {
            foreach (var rule in rules.GetValue(json,static s => JsonConvert.DeserializeObject<GroundRule[]>(s)!))
            {
                if (mounted ? rule.Subject == "self" : rule.Subject == "mount") continue;
                var filter = rule.Terrain;
                float raw = filter?.Layer switch { "below" => lower, "inside" => upper, _ => same ? lower : lower * upper };
                if (raw < filter?.MinSpeed || raw > filter?.MaxSpeed) continue;
                bool first = filter?.Layer != "inside" && (filter == null || filter.Matches(below));
                bool second = inside != null && filter?.Layer != "below" && (filter == null || filter.Matches(inside));
                if (!first && !second) continue;
                if (!rule.Resistance) Speed *= rule.Value;
                else
                {
                    if (first || same) Lower *= 1 - rule.Value;
                    if (second && !same) Upper *= 1 - rule.Value;
                }
            }
        }
    }
}
