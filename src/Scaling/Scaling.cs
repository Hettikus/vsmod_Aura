using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace Aura;

internal sealed record Scaling(NumericInput Input, double Zero, double Full, double Exponent)
{
    internal static Scaling? Of(IAuraOperation op) => op switch
    {
        ModifyStat stat => stat.Scale, MovementModifier step => step.Scale,
        ScaledMultiplier multiplier => multiplier.Scale, ModifyEntityProperty property => property.Scale, _ => null
    };
    internal string Source => Input.Source;
    internal bool FromStack => Input.FromStack;
    internal bool Sampled => Source is "stat" or "external" || Input.Counter != null;

    internal static Scaling? Read(JToken? token)
    {
        if (token == null) return null;
        if (token is not JObject obj) throw AuraValidationException.At(token, "A scaling object");
        foreach (var p in obj.Properties())
            if (p.Name is not ("source" or "key" or "relativeTo" or "zeroEffectAt" or "fullEffectAt" or "exponent"))
                throw AuraValidationException.At(p.Value, "A supported scaling field");
        double zero = obj["zeroEffectAt"] == null ? 0 : Definition.Number(obj["zeroEffectAt"]);
        double full = obj["fullEffectAt"] == null ? 1 : Definition.Number(obj["fullEffectAt"]);
        if (full == zero) throw AuraValidationException.ForField(obj, "fullEffectAt", "A value different from zeroEffectAt");
        double exponent = obj["exponent"] switch
        {
            null => 1,
            { Type: JTokenType.Integer or JTokenType.Float } number => (double)number,
            _ => double.NaN
        };
        if (!double.IsFinite(exponent) || exponent <= 0)
            throw AuraValidationException.ForField(obj, "exponent", "A positive finite number");
        return new(NumericInput.Read(obj, false), zero, full, exponent);
    }

    internal double Factor(ItemStack? stack, Entity? entity) => Normalize(Input.Value(entity, stack));

    internal double Normalize(double n)
    {
        if (!double.IsFinite(n)) return 0;
        double x = Math.Clamp((n - Zero) / (Full - Zero), 0, 1);
        return Exponent switch
        {
            1 => x,
            2 => x * x,
            3 => x * x * x,
            _ => Math.Pow(x, Exponent)
        };
    }
}

internal sealed partial class Effects
{
    private static HashSet<string> ParseDeferredRoots(string value) =>
        new(value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);

    private HashSet<string> deferredRoots = ParseDeferredRoots(ServerSettings.DefaultDeferredRoots);
    // Keep a single reference in the queue and the refresh closure. Each entry owns
    // either one listener key or, only after a distinct second key, a set of keys.
    private readonly struct DirtyRoots
    {
        private readonly object? roots;
        internal DirtyRoots(string root) => roots = root;
        private DirtyRoots(HashSet<string> set) => roots = set;
        internal bool Empty => roots == null;
        internal bool SameStorage(DirtyRoots other) => ReferenceEquals(roots, other.roots);

        internal DirtyRoots Add(string root)
        {
            if (roots is HashSet<string> set) set.Add(root);
            else if (roots is string first)
            {
                if (first != root) return new DirtyRoots(new HashSet<string>(StringComparer.Ordinal) { first, root });
            }
            else return new DirtyRoots(root);
            return this;
        }

        internal bool Overlaps(string[] keys)
        {
            if (roots is string first) return keys.Contains(first);
            return roots is HashSet<string> set && set.Overlaps(keys);
        }

        internal (DirtyRoots Pending, DirtyRoots Immediate) Split(HashSet<string> deferred)
        {
            if (roots is string first) return deferred.Contains(first) ? (this, default) : (default, this);
            DirtyRoots pending = default, immediate = default;
            if (roots is HashSet<string> set)
                foreach (var root in set)
                    if (deferred.Contains(root)) pending = pending.Add(root);
                    else immediate = immediate.Add(root);
            return (pending, immediate);
        }
    }

    private Dictionary<Effect, DirtyRoots> pendingScales = new(), flushingScales = new();

    internal void SetDeferredWatchedAttributes(string value)
    {
        var roots = ParseDeferredRoots(value);
        if (deferredRoots.SetEquals(roots)) return;
        deferredRoots = roots;
        // Apply pending changes for roots switched back to immediate mode.
        foreach (var effect in pendingScales.Keys.ToArray())
        {
            if (!pendingScales.TryGetValue(effect, out var dirty)) continue;
            var (pending, immediate) = dirty.Split(roots);
            if (immediate.Empty) continue;
            if (pending.Empty) CancelDeferredScale(effect);
            else pendingScales[effect] = pending;
            Refresh(effect, false, null, immediate);
        }
    }

    private void WatchedScaleChanged(Effect effect, string root)
    {
        if (!deferredRoots.Contains(root))
        {
            Refresh(effect, false, root);
            return;
        }

        if (pendingScales.TryGetValue(effect, out var dirty))
        {
            var updated = dirty.Add(root);
            if (!dirty.SameStorage(updated)) pendingScales[effect] = updated;
            return;
        }
        pendingScales.Add(effect, new DirtyRoots(root));
        if (pendingScales.Count != 1) return;
        Schedule.Set(FlushWatchedScales, clock() + 1000);
        rearm();
    }

    private void CancelDeferredScale(Effect effect)
    {
        flushingScales.Remove(effect);
        if (pendingScales.Remove(effect) && pendingScales.Count == 0)
        {
            Schedule.Set(FlushWatchedScales, null);
            rearm();
        }
    }

    private void FlushWatchedScales(long now)
    {
        // Reentrant changes start a new window. Removal may cancel later entries in this batch.
        (flushingScales, pendingScales) = (pendingScales, flushingScales);
        try
        {
            foreach (var (effect, roots) in flushingScales)
                Refresh(effect, false, null, roots);
        }
        finally { flushingScales.Clear(); }
    }

    private void Watch(Effect effect)
    {
        HashSet<string>? keys = null;
        foreach (var op in effect.Definition.Operations)
        {
            Scaling? scale;
            if (op is ModifyStat stat) scale = stat.Scale;
            else if (op is MovementModifier step && MovementEnabled(step))
            {
                scale = step.Scale;
                if (scale?.Sampled != true && (pollingEnabled || scale?.Source != "altitude")) step.Sample(effect);
            }
            else if (op is ScaledMultiplier multiplier && MultiplierEnabled(multiplier))
            {
                scale = multiplier.Scale;
                if (scale?.Sampled != true && (pollingEnabled || scale?.Source != "altitude")) multiplier.Sample(effect);
            }
            else if (propertiesEnabled && op is ModifyEntityProperty property)
            {
                scale = property.Scale;
                if (scale?.Sampled != true && (pollingEnabled || scale?.Source != "altitude")) property.Sample(effect);
            }
            else continue;
            if (scale?.Source is "altitude" or "external") WatchAltitude(effect);
            if (scale != null)
                foreach (var root in scale.Input.WatchKeys) (keys ??= new()).Add(root);
        }
        if (pollingEnabled && effect.Definition.ExternalScaling.Length > 0 &&
            altitudes.TryGetValue(effect.Host, out var watch) && watch.External != null)
            UpdateScales(effect, null, watch.External, true);
        if (effect.Definition.StatScales.Length > 0)
            UpdateScales(effect, null, null, true, effect.Stats);
        if (effect.Counts is {} counts && effect.Definition.CountScales.Length != 0)
        {
            counts.ScaleDirty = false;
            UpdateScales(effect, null, null, true, counts: counts);
        }
        if (keys == null) return;
        foreach (var key in keys)
        {
            Action listener = () => WatchedScaleChanged(effect, key);
            (effect.Listeners ??= new()).Add(listener);
            effect.Host.WatchedAttributes.RegisterModifiedListener(key, listener);
        }
    }

    private void Refresh(Effect effect, bool item, string? key, DirtyRoots dirtyRoots = default)
    {
        if (effect.Count == 0 || !effect.Enabled || effect.Expired(clock()) || !Present(effect)) return;
        bool changed = false;
        effect.Run((op, ctx) =>
        {
            if (!dirtyRoots.Empty && (Scaling.Of(op) is not {} scaling || !dirtyRoots.Overlaps(scaling.Input.WatchKeys))) return;
            if (op is ModifyStat { Scale: {} scale } && !scale.Sampled && scale.Source != "altitude" && scale.FromStack == item &&
                scale.Input.DependsOn(key)) op.Activate(ctx);
            if (op is MovementModifier { Scale: {} mode } step && MovementEnabled(step) &&
                !mode.Sampled && mode.Source != "altitude" && mode.FromStack == item && mode.Input.DependsOn(key))
                changed |= step.Sample(effect);
            if (op is ScaledMultiplier { Scale: {} input } multiplier && MultiplierEnabled(multiplier) &&
                !input.Sampled && input.Source != "altitude" && input.FromStack == item && input.Input.DependsOn(key))
                changed |= multiplier.Sample(effect);
            if (propertiesEnabled && op is ModifyEntityProperty { Scale: {} source } property &&
                !source.Sampled && source.Source != "altitude" && source.FromStack == item && source.Input.DependsOn(key))
            {
                changed |= property.Sample(effect);
            }
        }, error);
        if (changed) SyncScaledModifiers(effect.Host);
    }

    internal void RefreshEntity(Entity target, string? key)
    {
        foreach (var effect in Participants(target, true))
        {
            if (effect.Definition.Conditions.Any(c => c.DependsOn(key)))
                Recheck(effect);
            Refresh(effect, false, key);
        }
    }

    internal void RefreshItem(ItemStack stack)
    {
        EvaluateItem(stack);
        GearChanged(stack);
        RefreshLinkedInputs(stack);
    }

    internal void RefreshLinkedInputs(ItemStack stack)
    {
        if (links.TryGetValue(stack.Attributes, out var set))
            foreach (var effect in set.ToArray())
            {
                if (effect.Definition.Conditions.Any(c => c.FromStack)) Recheck(effect);
                Refresh(effect, true, null);
            }
    }

    // Unlinked applications must survive loss of the source and server restart.
    internal Definition? Sample(Definition def, ItemStack? stack) =>
        Sample(def, stack, false, out _, out _);

    internal Definition? Sample(Definition def, ItemStack? stack, bool details,
        out int? failed, out List<int>? indices)
    {
        failed = null;
        indices = null;
        if (!def.NeedsStack) return def;
        if (stack == null) throw new ArgumentException("Item scaling requires an item host");
        var data = def.Spec.ToJson();
        if (data["conditions"] is JArray conditions)
            for (int i = conditions.Count - 1; i >= 0; i--)
            {
                var result = def.Conditions[i].Sample(conditions[i], stack);
                if (result == false) { failed = i; return null; }
                if (result != true) continue;
                if (details) (indices ??= Enumerable.Range(0, def.Conditions.Length).ToList()).RemoveAt(i);
                conditions.RemoveAt(i);
            }
        for (int i = 0; i < def.Operations.Length; i++)
        {
            var property = def.Operations[i] as ModifyEntityProperty;
            var multiplier = def.Operations[i] as ScaledMultiplier;
            var step = def.Operations[i] as MovementModifier;
            var scale = Scaling.Of(def.Operations[i]);
            if (scale?.FromStack != true) continue;
            var op = (JObject)data["operations"]![i]!;
            double factor = scale.Factor(stack, null);
            double SampleValue(JToken? value) => property == null ? Definition.Number(value) * factor :
                property.Scaled((double)value!, factor);
            op.Remove("scaling");
            if (step != null) op["value"] = step.Scaled(factor);
            else if (multiplier != null) op[multiplier is ActionSpeed ? "multiplier" : "value"] = multiplier.Scaled(factor);
            else if (op["valueByTier"] is JObject tiers)
                foreach (var p in tiers.Properties().ToArray()) p.Value = SampleValue(p.Value);
            else op["value"] = SampleValue(op["value"]);
        }
        return Compile(new(data));
    }
}
