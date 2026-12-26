using HarmonyLib;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace Aura;

internal sealed class EmitLight : IAuraOperation
{
    internal static byte[] DefaultLight => [0, 0, 10];
    internal byte[] Light { get; private set; } = [];

    internal string? Anchor { get; private set; }

    internal void ConfigureBlock(JObject settings)
    {
        if (settings["anchor"] is {} name)
        {
            if (name.Type != JTokenType.String || string.IsNullOrWhiteSpace(name.ToString()) || name.ToString().Length > 128)
                throw AuraValidationException.At(name, "A nonempty block anchor up to 128 characters");
            Anchor = name.ToString();
            settings = (JObject)settings.DeepClone();
            settings.Remove("anchor");
        }
        Configure(settings, false);
    }

    internal bool Additive { get; private set; }
    internal bool BoostOnly { get; private set; }
    internal int Rgb { get; private set; }

    public void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Properties().Any(p => p.Name is not ("type" or "operation" or "lightHSV" or "value")))
            throw new ArgumentException("emitLight requires whileEnabled and accepts operation, lightHSV or value");
        Additive = settings["operation"] switch
        {
            null or JValue { Value: "set" } => false,
            JValue { Value: "add" } => true,
            _ => throw new ArgumentException("Expected set or add for emitLight")
        };
        if (settings["value"] is {} amount)
        {
            if (!Additive || settings["lightHSV"] != null || amount.Type != JTokenType.Integer ||
                !byte.TryParse(amount.ToString(), out byte boost) || boost > 31)
                throw new ArgumentException("Brightness-only value requires add, 0–31 and no lightHSV");
            BoostOnly = true;
            Light = [0, 0, boost];
            return;
        }
        if (settings["lightHSV"] == null) Light = DefaultLight;
        else
        {
            if (settings["lightHSV"] is not JArray { Count: 3 } hsv)
                throw new ArgumentException("Expected lightHSV [hue,saturation,brightness]");
            int[] limits = [63, 7, 31];
            Light = hsv.Select((value, i) => value.Type == JTokenType.Integer &&
                byte.TryParse(value.ToString(), out byte n) && n <= limits[i] ? n :
                throw new ArgumentException("Light ranges are 0–63, 0–7 and 0–31")).ToArray();
        }
        // Convert once at full intensity. Weight by effective brightness during balancing.
        Rgb = ColorUtil.Hsv2Rgb((Light[0] * 4 << 16) | ((Light[1] * 255 + 3) / 7 << 8) | 255);
    }
}

internal struct LightMix
{
    private byte[]? baseline;
    private int added, boost;
    private long red, green, blue;
    private EmitLight? first;
    private bool mixed;

    internal void Include(EmitLight source, double magnitude)
    {
        var hsv = source.Light;
        byte strength = (byte)Math.Clamp(Math.Round(hsv[2] * magnitude), 0, 31);
        if (strength == 0) return;
        if (source.BoostOnly) { boost += strength; return; }
        if (source.Additive) added += strength;
        else baseline = ColorUtil.MergeLightHSV(baseline, [hsv[0], hsv[1], strength]);

        first ??= source;
        mixed |= first.Light[0] != hsv[0] || first.Light[1] != hsv[1];
        red += (source.Rgb >> 16) * strength;
        green += ((source.Rgb >> 8) & 255) * strength;
        blue += (source.Rgb & 255) * strength;
    }

    internal readonly byte[]? Resolve()
    {
        if (first == null || (added == 0 && boost == 0)) return baseline;
        byte brightness = (byte)Math.Min(31, (baseline?[2] ?? 0) + added + boost);
        if (added == 0) return [baseline![0], baseline[1], brightness];
        if (!mixed) return [first.Light[0], first.Light[1], brightness];

        // Normalize together so source order and the brightness cap cannot bias the hue.
        double scale = 255d / Math.Max(red, Math.Max(green, blue));
        var hsv = ColorUtil.RgbToHsvInts((int)Math.Round(red * scale), (int)Math.Round(green * scale),
            (int)Math.Round(blue * scale));
        return [(byte)((int)Math.Round(hsv[0] * 64d / 255) % 64), (byte)Math.Round(hsv[1] * 7d / 255), brightness];
    }
}

internal sealed partial class EntityModifiers
{
    private const string LightKey = "aura:lightHSV";

    internal static void PatchLighting(Harmony harmony)
    {
        foreach (var type in new[] { typeof(Entity), typeof(EntityPlayer), typeof(EntityItem) })
            harmony.Patch(AccessTools.DeclaredPropertyGetter(type, nameof(Entity.LightHsv)), postfix: Hook(nameof(MergeLight)));

    }

    private static void MergeLight(Entity __instance, ref byte[]? __result)
    {
        if (__instance.WatchedAttributes?.GetBytes(LightKey) is not { Length: 3 } light ||
            __instance is EntityPlayer player && player.Player?.WorldData.CurrentGameMode == EnumGameMode.Spectator) return;
        __result = __result == null ? (byte[])light.Clone() : ColorUtil.MergeLightHSV(__result, light);
    }
}
