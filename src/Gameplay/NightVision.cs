using System.Linq.Expressions;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace Aura;

internal sealed class NightVision : IAuraOperation
{
    internal float Strength { get; private set; }
    public void Configure(JObject settings, bool periodic)
    {
        Strength = Definition.Number(settings, "strength");
        if (periodic || settings.Count != 2 || Strength is < 0 or > 1)
            throw AuraValidationException.ForField(settings, "strength", "nightVision requires whileEnabled and strength from 0 to 1");
    }
}

internal sealed class NightVisionProsequor : IAuraOperation
{
    internal int Bonus { get; private set; }
    public void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Count != 2 || settings["perceptionBonus"] is not { Type: JTokenType.Integer } value ||
            !int.TryParse(value.ToString(), out int bonus))
            throw AuraValidationException.ForField(settings, "perceptionBonus", "nightVisionProsequor requires whileEnabled and an integer perceptionBonus");
        Bonus = bonus;
    }

    // Prosequor 1.1.7, stats/perception.json. The linear curve saturates at PER 18.
    internal static float Capacity(int perception, int bonus) =>
        (Math.Clamp((long)perception + bonus, 14, 18) - 13) / 18f;
}

internal sealed partial class Effects
{
    internal HudSnapshot ClientSnapshot(EntityPlayer player)
    {
        var packet = new HudSnapshot { WorldMs = clock(), Generation = Generation };
        long now = clock();
        // Cat Eyes has five possible output steps. Combine each curve after
        // applying magnitude, without sending the player's Perception.
        var running = Participants(player).Where(e=>e.Count>0).ToArray();
        packet.Active = running.Where(e=>e.Definition.Spec.Continuous.Length>0).SelectMany(e=>ActiveLayer.Visible(e,true)).ToArray();
        var counts = running.CountBy(e => e.Definition.Code).ToDictionary();
        packet.Items = running.Select(e =>
        {
            if (!packet.NeedsSpawnGroups && e.PausedAt==null)
                foreach (var layer in e.Definition.Spec.Continuous)
                    if (layer.Visual is HighlightLayer { Filter.UsesGroups:true }) { packet.NeedsSpawnGroups=true; break; }
            foreach (var op in e.Definition.Operations)
            {
                if (op is NightVision fixedVision)
                    packet.Strength = Math.Max(packet.Strength, Math.Min(1, fixedVision.Strength * e.Response.Magnitude));
                if (op is NightVisionProsequor per)
                {
                    packet.PerceptionBonus = Math.Max(packet.PerceptionBonus ?? int.MinValue, per.Bonus);
                    packet.VisionFactors.Add(new() { Bonus = per.Bonus, Factor = e.Response.Magnitude });
                }
            }
            return new HudStatus
            {
                Code = e.Definition.Code, Icon = e.Definition.Icon, IconUV = e.Definition.IconUV, Tags = e.Definition.Tags,
                Preview = e.Definition.Spec.Preview, Source = e.Origin?.HostCode,
                MaxCharges = e.Definition.Charges ?? 0, Stacks = counts[e.Definition.Code],
                StackLimit = e.Limit ?? 1, Tier = e.Tier, IntervalMs = e.Timer.Interval ?? 0,
                Charges = e.RemainingUses, CooldownMs = e.Budget?.Interval ?? 0, CooldownRemainingMs = e.CooldownLeft(now),
                RemainingMs = e.Remaining(now), Paused = e.PausedAt != null
            };
        }).ToArray();
        return packet;
    }
}

internal sealed class VisionRenderer : IRenderer
{
    private readonly ICoreClientAPI api;
    private readonly CatEyesBridge? bridge;
    private float strength;
    public double RenderOrder => 0.01;
    public int RenderRange => 1;

    internal VisionRenderer(ICoreClientAPI api)
    {
        this.api = api;
        api.Event.RegisterRenderer(this, EnumRenderStage.Before, "aura-nightvision");
        api.Event.LeaveWorld += Reset;
        if (!api.ModLoader.IsModEnabled("prosequor")) return;
        try
        {
            var system = api.ModLoader.GetModSystem("Prosequor.ProsequorModSystem");
            if (system == null)
            {
                api.Logger.Warning("[Aura] Cat Eyes disabled because ProsequorModSystem is unavailable");
                return;
            }
            bridge = new CatEyesBridge(system.GetType(), () => api.World?.Player,
                message => api.Logger.Warning("[Aura] Cat Eyes disabled: {0}", message));
        }
        catch (Exception ex) { api.Logger.Warning("[Aura] Could not bind Prosequor Cat Eyes: {0}", ex.Message); }
    }

    internal void Receive(HudSnapshot packet)
    {
        strength = packet.Strength;
        if (bridge != null) { bridge.Bonus = packet.PerceptionBonus; bridge.Factors = packet.VisionFactors; }
    }

    private void Reset() => Receive(new());

    public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
    {
        if (strength <= 0) return;
        // The goggles renderer refreshes this every frame at order zero.
        var uniforms = api.Render.ShaderUniforms;
        uniforms.NightVisionStrength = Math.Max(uniforms.NightVisionStrength, strength);
    }

    public void Dispose()
    {
        api.Event.LeaveWorld -= Reset;
        api.Event.UnregisterRenderer(this, EnumRenderStage.Before);
        bridge?.Dispose();
    }
}

// Bind only the optional mod's public API. The client renderer calls ResolveCapacity
// each frame, so no additional timer, server polling or PER replication is needed.
internal sealed class CatEyesBridge : IDisposable
{
    private const string Id = "aura.client.cateyes";
    private static CatEyesBridge? current;
    private readonly MethodInfo resolve;
    private readonly System.Func<IPlayer?> local;
    private readonly Action<string> warn;
    private readonly System.Func<IPlayer, int?> perception;
    private bool failed;
    internal int? Bonus { get; set; }
    internal List<VisionContribution> Factors = [];

    internal CatEyesBridge(Type system, System.Func<IPlayer?> local, Action<string> warn)
    {
        this.local = local;
        this.warn = warn;
        var station = system.Assembly.GetType("Prosequor.Ability.CatEyesStation", true)!;
        resolve = station.GetMethod("ResolveCapacity", [typeof(IPlayer)]) ?? throw new MissingMethodException("ResolveCapacity");
        if (!resolve.IsStatic || resolve.ReturnType != typeof(float)) throw new MissingMethodException("ResolveCapacity");
        var getter = system.GetMethod("GetProgress", [typeof(IPlayer)]) ?? throw new MissingMethodException("GetProgress");
        var player = Expression.Parameter(typeof(IPlayer));
        var progress = Expression.Variable(getter.ReturnType);
        var attribute = Expression.Call(progress, "GetAttribute", null, Expression.Constant("perception"));
        var body = Expression.Block([progress], Expression.Assign(progress, Expression.Call(getter, player)),
            Expression.Condition(Expression.ReferenceEqual(progress, Expression.Constant(null, getter.ReturnType)),
                Expression.Default(typeof(int?)), Expression.Convert(attribute, typeof(int?))));
        perception = Expression.Lambda<System.Func<IPlayer, int?>>(body, player).Compile();
        new Harmony(Id).Patch(resolve, postfix: new HarmonyMethod(typeof(CatEyesBridge), nameof(Adjust)));
        current = this;
    }

    private static void Adjust(IPlayer __0, ref float __result)
    {
        if (current is not { failed: false, Bonus: int bonus } bridge || __0 == null) return;
        try
        {
            if (ReferenceEquals(__0, bridge.local()) && bridge.perception(__0) is int per)
            {
                __result = bridge.Factors.Count == 0 ? NightVisionProsequor.Capacity(per, bonus) : 0;
                foreach (var entry in bridge.Factors)
                    __result = Math.Max(__result, Math.Min(1, NightVisionProsequor.Capacity(per,
                        entry.Bonus) * entry.Factor));
            }
        }
        catch (Exception ex)
        {
            bridge.failed = true;
            bridge.warn(ex.Message);
        }
    }

    public void Dispose()
    {
        if (current != this) return;
        current = null;
        new Harmony(Id).Unpatch(resolve, HarmonyPatchType.Postfix, Id);
    }
}
