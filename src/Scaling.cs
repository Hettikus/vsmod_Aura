using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace Aura;

internal sealed record Scaling(NumericInput Input, double Zero, double Full)
{
    internal string Source => Input.Source;
    internal bool FromStack => Input.FromStack;

    internal static Scaling? Read(JToken? token)
    {
        if (token == null) return null;
        if (token is not JObject obj || obj.Properties().Any(p => p.Name is not
            ("source" or "key" or "relativeTo" or "zeroEffectAt" or "fullEffectAt")))
            throw new ArgumentException("Unknown scaling field");
        double zero = obj["zeroEffectAt"] == null ? 0 : Definition.Number(obj["zeroEffectAt"]);
        double full = obj["fullEffectAt"] == null ? 1 : Definition.Number(obj["fullEffectAt"]);
        if (full == zero) throw new ArgumentException("fullEffectAt must differ from zeroEffectAt");
        return new(NumericInput.Read(obj, false), zero, full);
    }

    internal double Factor(ItemStack? stack, Entity? entity) => Normalize(Input.Value(entity, stack));

    internal double Normalize(double n) =>
        double.IsFinite(n) ? Math.Clamp((n - Zero) / (Full - Zero), 0, 1) : 0;
}

internal sealed partial class Effects
{
    private void Watch(Effect effect)
    {
        HashSet<string>? keys = null;
        foreach (var op in effect.Definition.Operations)
        {
            Scaling? scale;
            if (op is ModifyStat stat) scale = stat.Scale;
            else if (propertiesEnabled && op is ModifyEntityProperty property)
            {
                scale = property.Scale;
                if (pollingEnabled || scale?.Source != "altitude") property.Sample(effect);
            }
            else continue;
            if (scale?.Source == "altitude") WatchAltitude(effect);
            if (scale != null)
                foreach (var root in scale.Input.WatchKeys) (keys ??= new()).Add(root);
        }
        if (keys == null) return;
        foreach (var key in keys)
        {
            Action listener = () => Refresh(effect, false, key);
            (effect.Listeners ??= new()).Add(listener);
            effect.Host.WatchedAttributes.RegisterModifiedListener(key, listener);
        }
    }

    private void Refresh(Effect effect, bool item, string? key)
    {
        if (effect.Count == 0 || !effect.Enabled || effect.Expired(clock()) || !Present(effect)) return;
        bool changed = false;
        effect.Run((op, ctx) =>
        {
            if (op is ModifyStat { Scale: {} scale } && scale.Source != "altitude" && scale.FromStack == item &&
                scale.Input.DependsOn(key)) op.Activate(ctx);
            if (propertiesEnabled && op is ModifyEntityProperty { Scale: {} source } property &&
                source.Source != "altitude" && source.FromStack == item && source.Input.DependsOn(key))
            {
                changed |= property.Sample(effect);
            }
        }, error);
        if (changed) SyncProperties(effect.Host);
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
        if (links.TryGetValue(stack.Attributes, out var set))
            foreach (var effect in set.ToArray())
            {
                if (effect.Definition.Conditions.Any(c => c.FromStack)) Recheck(effect);
                Refresh(effect, true, null);
            }
    }

    // Unlinked applications must survive loss of the source and server restart.
    internal Definition? Sample(Definition def, ItemStack? stack)
    {
        if (!def.NeedsStack) return def;
        if (stack == null) throw new ArgumentException("Item scaling requires an item host");
        var data = def.Spec.ToJson();
        if (data["conditions"] is JArray conditions)
            for (int i = conditions.Count - 1; i >= 0; i--)
            {
                var result = def.Conditions[i].Sample(conditions[i], stack);
                if (result == false) return null;
                if (result == true) conditions.RemoveAt(i);
            }
        for (int i = 0; i < def.Operations.Length; i++)
        {
            var property = def.Operations[i] as ModifyEntityProperty;
            var scale = property?.Scale ?? (def.Operations[i] as ModifyStat)?.Scale;
            if (scale?.FromStack != true) continue;
            var op = (JObject)data["operations"]![i]!;
            double factor = scale.Factor(stack, null);
            double SampleValue(JToken? value) => property == null ? Definition.Number(value) * factor :
                property.Scaled((double)value!, factor);
            op.Remove("scaling");
            if (op["valueByTier"] is JObject tiers)
                foreach (var p in tiers.Properties().ToArray()) p.Value = SampleValue(p.Value);
            else op["value"] = SampleValue(op["value"]);
        }
        return Compile(new(data));
    }
}
