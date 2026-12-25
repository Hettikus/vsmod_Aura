using Vintagestory.API.Common.Entities;

namespace Aura;

public sealed partial class AuraSystem
{
    public bool SetTagLimitModifier(Entity host, string tag, string source, int bonus)
    {
        EnsureOnline(host);
        return runtime.SetModifier(host, tag, source, bonus, byTag: true);
    }
    public int? GetTagLimit(Entity host, string tag) => runtime.TagLimit(host, tag);
    public int GetTagCount(Entity host, string tag) => runtime.TagCount(host, tag);
    public bool RemoveInstance(Entity host, string id) => runtime.RemoveInstance(host, id);
    public EffectStatus[] GetRetainedEffects(Entity host) => runtime.List(host, true);

    /// Set an absolute, source-specific bonus. Zero withdraws this provider's bonus.
    public bool SetStackLimitModifier(Entity host, string code, string source, int bonus)
    {
        EnsureOnline(host);
        return runtime.SetModifier(host, code, source, bonus);
    }
    public int? GetStackLimit(Entity host, string code) => runtime.Limit(host, code);
    public int GetStackCount(Entity host, string code) => runtime.Count(host, code);

    public bool SetEnabled(Entity host, string source, bool enabled) => runtime.Enable(host, source, enabled);

    /// Force-remove matching applied instances on one recipient, including suppressed and disabled grants.
    public int RemoveByCode(Entity target, string code) =>
        runtime.RemoveMatching(target, e => e.Definition.Code == code);

    /// Match the exact namespace of the effect code, independent of its application source.
    public int RemoveByDomain(Entity target, string domain)
    {
        string prefix = domain + ":";
        return runtime.RemoveMatching(target, e => e.Definition.Code.StartsWith(prefix, StringComparison.Ordinal));
    }

    public int RemoveByTag(Entity target, string tag) =>
        runtime.RemoveMatching(target, e => e.Definition.Tags.Contains(tag));

    public int RemoveAll(Entity target) => runtime.RemoveMatching(target, static _ => true);

    /// Withdraw this source's instances, including a saved grant awaiting provider confirmation.
    public int RemoveBySource(Entity target, string source) => runtime.RemoveBySource(target, source);

    public EffectStatus[] GetActiveEffects(Entity host) => runtime.List(host, false);
    public EffectStatus? GetEffect(Entity host, string id) => runtime.List(host, true).FirstOrDefault(e => e.Id == id);
    public bool HasEffect(Entity host, string code) => GetActiveEffects(host).Any(e => e.Code == code);
    public EffectStatus[] GetEffectsByTag(Entity host, string tag) =>
        GetActiveEffects(host).Where(e => e.Tags.Contains(tag)).ToArray();
}
