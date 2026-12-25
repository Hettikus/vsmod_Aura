using System.Linq.Expressions;
using System.Text.RegularExpressions;
using Vintagestory.API.Common.Entities;

namespace Aura;

public sealed partial class AuraSystem
{
    /// <summary>Optional server Start registration for a public behavior property.
    /// Return an unsubscribe action, or null to use polling for this recipient.</summary>
    public void RegisterNumericNotifications(string key, Func<Entity, Action, Action?> subscribe)
        => catalog.RegisterNumericNotifications(key, subscribe);
}

internal sealed partial class Catalog
{
    internal static bool ValidSource(string key) => Regex.IsMatch(key, @"^[\w.:-]+:[\w]+\z") &&
        !key.StartsWith(':') && !key.Contains("::");
    private readonly Dictionary<string, ExternalSource> sources = new(StringComparer.Ordinal);

    internal ExternalSource Source(string key)
    {
        if (!sources.TryGetValue(key, out var source)) sources[key] = source = new(key);
        return source;
    }

    internal void RegisterNumericNotifications(string key, Func<Entity, Action, Action?> subscribe)
    {
        ArgumentNullException.ThrowIfNull(subscribe);
        if (closed || !ValidSource(key) || Source(key).Subscribe != null)
            throw new ArgumentException($"Invalid, duplicate or late numeric notifications {key}");
        Source(key).Subscribe = subscribe;
    }
}

internal sealed class ExternalSource(string key)
{
    private readonly string behavior = key[..key.LastIndexOf(':')];
    private readonly string property = key[(key.LastIndexOf(':') + 1)..];
    private readonly Dictionary<Type, Func<EntityBehavior, double>?> getters = new();
    internal Func<Entity, Action, Action?>? Subscribe;

    internal double Read(Entity host)
    {
        if (host.GetBehavior(behavior) is not {} instance) return double.NaN;
        var type = instance.GetType();
        if (!getters.TryGetValue(type, out var getter))
            getters[type] = getter = Bind(type);
        return getter?.Invoke(instance) ?? double.NaN;
    }

    private Func<EntityBehavior, double>? Bind(Type type)
    {
        var info = type.GetProperty(property, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
        if (info?.GetMethod is not { IsPublic: true } || info.GetIndexParameters().Length != 0 ||
            info.PropertyType.IsEnum || Type.GetTypeCode(info.PropertyType) is < TypeCode.SByte or > TypeCode.Decimal)
            return null;
        var arg = Expression.Parameter(typeof(EntityBehavior));
        var value = Expression.Property(Expression.Convert(arg, type), info);
        return Expression.Lambda<Func<EntityBehavior,double>>(Expression.Convert(value, typeof(double)), arg).Compile();
    }
}

// One cache per watched recipient. Read a complete snapshot before updating any grants.
internal sealed class ExternalValues(Catalog catalog, Entity host, Action<Exception> error, Action<Entity>? notify = null)
{
    private sealed class Entry(ExternalSource source)
    {
        internal readonly ExternalSource Source = source;
        internal Action? Unsubscribe;
        internal int Users;
        internal double Value = double.NaN;
        internal bool Dirty, Failed;
    }

    private readonly Dictionary<string, Entry> entries = new();
    private readonly HashSet<string> changed = new();
    internal bool Changed(string[] keys)
    {
        if (changed.Count != 0)
            foreach (var key in keys) if (changed.Contains(key)) return true;
        return false;
    }
    internal double Get(string key) => entries.TryGetValue(key, out var item) ? item.Value : double.NaN;

    internal void Acquire(string[] keys, bool subscribe = true)
    {
        foreach (var key in keys)
        {
            var source = catalog.Source(key);
            if (entries.TryGetValue(key, out var existing)) { existing.Users++; continue; }
            var item = entries[key] = new(source) { Users = 1 };
            if (subscribe && source.Subscribe != null)
            {
                try
                {
                    item.Unsubscribe = source.Subscribe(host, () =>
                    {
                        if (item.Dirty || item.Users == 0) return;
                        item.Dirty = true;
                        if (item.Unsubscribe != null) notify?.Invoke(host);
                    });
                }
                catch (Exception ex) { error(ex); } // Fall back to polling.
            }
            Read(item);
        }
    }

    private void Read(Entry item)
    {
        item.Dirty = false;
        try
        {
            double value = item.Source.Read(host);
            item.Value = double.IsFinite(value) ? value : double.NaN;
            item.Failed = false;
        }
        catch (Exception ex)
        {
            item.Value = double.NaN;
            if (!item.Failed) error(ex);
            item.Failed = true;
        }
    }

    internal bool Refresh(bool notificationsOnly)
    {
        changed.Clear();
        foreach (var (key, item) in entries)
        {
            if (!item.Dirty && (notificationsOnly || (item.Unsubscribe != null && !item.Failed))) continue;
            double previous = item.Value;
            Read(item);
            if (!previous.Equals(item.Value)) changed.Add(key);
        }
        return changed.Count != 0;
    }

    internal void Release(string[] keys)
    {
        foreach (var key in keys)
        {
            if (!entries.TryGetValue(key, out var item) || --item.Users != 0) continue;
            entries.Remove(key);
            try { item.Unsubscribe?.Invoke(); }
            catch (Exception ex) { error(ex); }
        }
    }
}
