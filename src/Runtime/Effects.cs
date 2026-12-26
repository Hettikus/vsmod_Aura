using Vintagestory.API.Common.Entities;

using static Aura.EffectApplicationResult;

namespace Aura;

internal sealed partial class Effects(Catalog catalog, Func<long> clock, Func<Calendar> calendar,
    Action<Exception> error, Action<EffectChange> notify, Action rearm)
{
    internal readonly Schedule Schedule = new();
    // Membership follows the definition. Eligibility depends on the current stacking pass.
    private readonly Dictionary<Entity, List<Effect>> stackProviders = new();
    private readonly Dictionary<Entity, Dictionary<string, Effect>> active = new();
    internal EntityModifiers Modifiers { get; } = new();

    private readonly Dictionary<Entity, Dictionary<(bool ByTag, string Code, string Source), int>> bonuses = new();
    private long commandSequence;
    private long sequence;

    internal long Generation { get; private set; }
    internal bool Disabled { get; private set; }
    private bool clearing;
    internal bool Administrative;

    internal void InitializeWorld(long generation, bool disabled)
    {
        Generation = generation;
        Disabled = disabled;
    }

    private static bool Allowed(Entity host, Definition definition) =>
        SupportsTarget(host, definition) && !TargetExcluded(host, definition);

    private static bool TargetExcluded(Entity host, Definition definition) =>
        definition.Exclusions.Length != 0 &&
        host.Api.EntityTagRegistry.SlowEnumerateTagNames(host.Tags).Intersect(definition.Exclusions).Any();

    private static bool SupportsTarget(Entity host, Definition definition) =>
        (definition.Hit == null || host.GetBehavior<Vintagestory.GameContent.EntityBehaviorHealth>() != null) &&
        (!definition.HasProperties || host.Properties != null) &&
        (!definition.Operations.Any(op => op is TemporalStabilityDrain or TemporalStabilityRecovery) ||
            (host is Vintagestory.API.Common.EntityPlayer && host.GetBehavior<Vintagestory.GameContent.EntityBehaviorTemporalStabilityAffected>() != null)) &&
        (host is Vintagestory.API.Common.EntityPlayer || !definition.Operations.Any(op => op is NightVision or NightVisionProsequor or HotItemPermission or HidePlayerShape or WallClimbing or ActionSpeed)) &&
        (!definition.Operations.Any(op => op is HealthPulse or ModifyMaxHealth or NaturalRegenMultiplier) ||
            host.GetBehavior<Vintagestory.GameContent.EntityBehaviorHealth>() is { MaxHealth: > 0 }) &&
        (!definition.Operations.Any(op => op is ModifyBodyTemperature) ||
            host.GetBehavior<Vintagestory.GameContent.EntityBehaviorBodyTemperature>() != null) &&
        (!definition.Operations.Any(op => op is OxygenDeprivation) ||
            host.GetBehavior<Vintagestory.GameContent.EntityBehaviorBreathe>() != null) &&
        definition.Operations.OfType<Protection>().All(op => op.Supports(host));

    private void Add(Effect effect)
    {
        if (!active.TryGetValue(effect.Host, out var map)) active.Add(effect.Host, map = new());
        if (effect.Definition.Operations.Any(op => op is ModifyMaxHealthPercent))
            effect.MaxHealthSnapshot ??= effect.Host.GetBehavior<Vintagestory.GameContent.EntityBehaviorHealth>()!.MaxHealth;
        if (effect.CommandId == 0) effect.CommandId = ++commandSequence;
        map.Add(effect.Id, effect);
        if (effect.Definition.StackLimits.Length != 0) TrackStackProvider(effect);
        Bind(effect, effect.Link);
        effect.Wake = now => Dispatch(effect, now);
        WatchConditions(effect);
        Schedule.Set(effect.Wake, effect.Due);
    }

    internal int Count(Entity host, string code)
    {
        long now = clock();
        return active.TryGetValue(host, out var map)
            ? map.Values.Where(e => e.Definition.Code == code && !e.Expired(now)).Sum(e => e.Count) : 0;
    }

    internal int Limit(Entity host, string code) =>
        Capacity(host, code, new(null, 0, "refresh"), Participants(host));

    private void TrackStackProvider(Effect effect)
    {
        if (!stackProviders.TryGetValue(effect.Host, out var providers))
            stackProviders.Add(effect.Host, providers = new());
        providers.Add(effect);
    }

    private void UntrackStackProvider(Effect effect)
    {
        var providers = stackProviders[effect.Host];
        providers.Remove(effect);
        if (providers.Count == 0) stackProviders.Remove(effect.Host);
    }

    private long Bonus(Entity host, string code, bool byTag, IEnumerable<Effect>? candidates = null)
    {
        long total = 0;
        if (bonuses.TryGetValue(host, out var modifiers))
            foreach (var (key, bonus) in modifiers)
                if (key.ByTag == byTag && key.Code == code) total += bonus;
        if (stackProviders.TryGetValue(host, out var providers))
        {
            long now = clock();
            foreach (var e in providers)
            {
                if (!e.Enabled || !e.MeetsConditions || e.Expired(now)) continue;
                if (!(candidates?.Contains(e) ?? e.Count > 0)) continue;
                foreach (var modifier in e.Definition.StackLimits)
                    if (modifier.ByTag == byTag && modifier.Code == code) total += modifier.Bonus(e.Tier);
            }
        }
        return total;
    }

    internal bool SetModifier(Entity host, string code, string source, int bonus, bool byTag = false)
    {
        if (Disabled || string.IsNullOrWhiteSpace(source) || !System.Text.RegularExpressions.Regex.IsMatch(code, byTag ? @"^([\w.-]+:)?[\w.-]+$" : @"^[\w.-]+:[\w.-]+$") ||
            (byTag && code == "sameEffect")) return false;
        if (!bonuses.TryGetValue(host, out var map)) bonuses.Add(host, map = new());
        if (map.GetValueOrDefault((byTag, code, source)) == bonus)
        {
            if (map.Count == 0) bonuses.Remove(host);
            return true;
        }
        if (bonus == 0) map.Remove((byTag, code, source));
        else map[(byTag, code, source)] = bonus;
        if (map.Count == 0) bonuses.Remove(host);
        Balance(host);
        rearm();
        return true;
    }

    private ApplicationChanges Commit(Effect effect, string reason, bool details = false)
    {
        Store(effect);
        Schedule.Set(effect.Wake, effect.Due);
        var changes = Balance(effect.Host, effect, detailed: details);
        rearm();
        if (Present(effect)) notify(new(effect.Host, reason, effect.Snapshot(clock())));
        return changes;
    }

    private void Dispatch(Effect effect, long now)
    {
        if (!effect.Enabled)
        {
            if (effect.Expired(now)) RemoveInstance(effect.Host, effect.Id, "expired");
            return;
        }
        effect.Timer = effect.Timer.Advance(now, out bool pulse);
        if (pulse && effect.Count > 0) effect.Run((op, ctx) => op.Pulse(ctx), error);
        // A pulse can remove the effect or despawn the host.
        if (!Present(effect) || !effect.Enabled) return;
        if (effect.Expired(now)) RemoveInstance(effect.Host, effect.Id, "expired");
        else
        {
            Store(effect);
            Schedule.Set(effect.Wake, effect.Due);
        }
    }

    private bool Present(Effect e) => active.GetValueOrDefault(e.Host)?.GetValueOrDefault(e.Id) == e;
    private Effect? Find(Entity host, string source) =>
        active.GetValueOrDefault(host)?.Values.FirstOrDefault(e => e.Source == source);

    internal EffectApplicationResult Apply(Entity host, Definition def, string source, int tier, bool grant,
        EffectOrigin? origin = null, StorageLink? link = null, bool transient = false, bool details = false)
    {
        details |= DetailedReports;
        if (Disabled) return Reject(ApplicationFailure.Disabled);
        if (def.StoredModifier) return Reject(ApplicationFailure.InvalidTarget);
        if ((def.Wear != null && link == null) || (link?.Stack == null && def.NeedsStack))
            return Reject(ApplicationFailure.InvalidHost);
        DiscardInvalid(host);
        if (string.IsNullOrWhiteSpace(source)) return Reject(ApplicationFailure.InvalidSource);
        if (tier < 0 || (!grant && tier == 0)) return Reject(ApplicationFailure.InvalidTier);
        if (Root(host) is { } stored && !SaveFormat.Readable(stored))
            return Reject(ApplicationFailure.InvalidStorage);
        if (grant && tier == 0)
        {
            if (SavedId(host, source) is not string id) return Accept(ApplicationOutcome.Unchanged);
            var existing = Rows(host)!.GetTreeAttribute(id)!;
            return existing.GetBool("grant") && existing.GetString("code") == def.Code && Remove(host, source)
                ? Accept(ApplicationOutcome.Removed, id) : Reject(ApplicationFailure.SourceConflict);
        }
        if (def.PatchFailure != null && !RestoringGrant(host, def, source, tier, grant))
            return Reject(ApplicationFailure.Unavailable);
        if (grant && def.Lifetime != null) return Reject(ApplicationFailure.InvalidGrant);
        if (!SupportsTarget(host, def)) return Reject(ApplicationFailure.InvalidTarget);
        if (TargetExcluded(host, def)) return Reject(ApplicationFailure.TargetExcluded);
        var operation = def.Operations[0];
        if (!Definition.IsInstant(operation))
            return ApplyIndependent(host, def, source, tier, grant, origin, link, transient, details);
        if (grant) return Reject(ApplicationFailure.InvalidGrant);
        EnvironmentSample? sample = def.PollConditions ? new() : null;
        if (def.ExternalKeys.Length > 0)
        {
            sample!.External = new(catalog, host, error);
            sample.External.Acquire(def.ExternalKeys, false);
        }
        if (FailedCondition(def, host, link?.Stack, sample, StatSample.Read(host, def)) is int index)
            return Reject(ApplicationFailure.ConditionsFailed, details: details, condition: index);
        var response = Incoming(host, def);
        if (response.Immune) return Reject(ApplicationFailure.Immune);
        if (operation is ModifyWatchedAttribute write)
        {
            if (!write.TryApply(host, response.Magnitude)) return Reject(ApplicationFailure.OperationRejected);
        }
        else if (operation is DropAggro aggro)
        {
            if (!aggro.TryApply(host, depth > 0)) return Reject(ApplicationFailure.NoApplicableEffect);
        }
        else if (operation is Teleport teleport)
        {
            if (!teleport.TryApply(host)) return Reject(ApplicationFailure.DestinationUnavailable);
        }
        else if (operation is CleanseOperation cleanse)
        {
            if (Cleanse(host, cleanse) == 0) return Reject(ApplicationFailure.NoApplicableEffect);
        }
        else
        {
            var instant = (IInstantOperation)operation;
            if (!instant.CanApply(host))
                return Reject(ApplicationFailure.OperationRejected, (instant as IInstantRejectionReason)?.GetRejectionReason(host));
            instant.ApplyOnce(host, response.Magnitude);
        }
        notify(new(host, "instant", new(Guid.NewGuid().ToString("N"), def.Code, source, tier,
            false, 0, Array.AsReadOnly(def.Tags), def.Icon) { Spec = def.Spec, Origin = origin, MagnitudeFactor = response.Magnitude }));
        return Accept(ApplicationOutcome.Executed);
    }

    internal bool Enable(Entity host, string source, bool enabled)
    {
        var effect = Find(host, source);
        if (Disabled || effect == null || !effect.Grant) return false;
        if (effect.Enabled == enabled) return true;
        if (enabled && !Allowed(host, effect.Definition)) return false;
        if (!enabled) Stop(effect);
        effect.Enabled = enabled;
        if (enabled)
        {
            WatchConditions(effect);
            effect.Timer = effect.Timer with { Next = checked(clock() + effect.Timer.Interval) };
        }
        Commit(effect, enabled ? "enabled" : "disabled");
        return true;
    }

    internal EffectStatus[] List(Entity host, bool includeDisabled)
    {
        long now = clock();
        return active.TryGetValue(host, out var map)
            ? map.Values.Where(e => (includeDisabled || e.Count > 0) && !e.Expired(now))
                .Select(e => e.Snapshot(now)).ToArray() : [];
    }
}
