using System.Runtime.CompilerServices;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace Aura;

/// Id is the storage entry, Code the effect identity and OperationIndex the zero-based JSON position.
public readonly record struct ItemEffectContext(ItemStack Host, string Id, string Code, int OperationIndex);
public readonly record struct BlockEffectContext(BlockEntity Host, string Id, string Code, int OperationIndex);

/// Server-side operations on the stack itself. Prefer Evaluate for gameplay values.
public interface IAuraItemOperation : IAuraOperation
{
    void Activate(ItemEffectContext context) { }
    void Deactivate(ItemEffectContext context) { }
    double Evaluate(ItemEffectContext context, double value) => value;
}

/// Server-side operations on a loaded block entity with AuraStorage.
public interface IAuraBlockOperation : IAuraOperation
{
    void Activate(BlockEffectContext context) { }
    void Deactivate(BlockEffectContext context) { }
    double Evaluate(BlockEffectContext context, double value) => value;
}

public sealed partial class EffectStorage
{
    private void GuardMutation() => runtime.GuardHostWrite((object?)stack ?? block?.Blockentity);

    /// Apply active provider operations of this exact type to a fresh base value.
    /// Entries run oldest first, operations in declaration order. No results are persisted.
    public double Evaluate(string type, double value)
    {
        if (string.IsNullOrWhiteSpace(type)) throw new ArgumentException("Expected an operation type", nameof(type));
        if (!double.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value));
        if (stack != null) return runtime.EvaluateItem(stack,type,value);
        if (block != null) return block.Detached || block.Attributes != owner ? value : runtime.EvaluateBlock(block,type,value);
        throw new InvalidOperationException("Evaluate requires item or block storage");
    }
}

internal sealed record HostOperation(int Index, string Type, IAuraOperation Instance);

internal sealed partial class Catalog
{
    internal bool ClientProjection { get; init; }
    private sealed class ProjectedItem : IAuraItemOperation
    {
        public void Configure(Newtonsoft.Json.Linq.JObject settings, bool periodic) { }
    }
    private sealed class ProjectedBlock : IAuraBlockOperation
    {
        public void Configure(Newtonsoft.Json.Linq.JObject settings, bool periodic) { }
    }

    // A row belongs to one stack or placed block. Replacing it creates a fresh
    // configuration. The weak key lets a discarded stack disappear without a scan.
    private readonly ConditionalWeakTable<ITreeAttribute,Definition> hostDefinitions = new();
    internal bool HasHostProviders { get; private set; }
    internal object HostCacheKey { get; } = new();
    internal void Remember(ITreeAttribute row,Definition def)
    {
        if (def.HostOperations.Length > 0) hostDefinitions.AddOrUpdate(row,def);
    }

    internal Definition StoredDefinition(ITreeAttribute row)
    {
        if (HasHostProviders && hostDefinitions.TryGetValue(row,out var cached)) return cached;
        var def = Compile(EffectSpec.Parse(row.GetString("spec")!),itemSnapshot:true);
        Remember(row,def);
        return def;
    }
}

internal sealed partial class Effects
{
    internal Catalog HostCatalog => catalog;
    private readonly ConditionalWeakTable<object,HostState> hostStates = new();

    // Only observed hosts with active provider operations have state. Keep the
    // original operation instances until their entry loses eligibility.
    private sealed class HostState
    {
        internal List<ItemCandidate> Active = [];
        internal bool Busy;
    }

    internal void GuardHostWrite(object? host)
    {
        if (host != null && hostStates.TryGetValue(host,out var state) && state.Busy)
            throw new InvalidOperationException("Cannot change Aura storage from its own operation callback");
    }

    internal double EvaluateItem(ItemStack stack, string? type = null, double value = 0)
    {
        if (!catalog.HasHostProviders || Disabled) return value;
        var snapshot = ItemModifiers.ReadStack(stack,Time,Generation,catalog);
        return Observe(stack,snapshot.Providers,type,value);
    }

    internal double EvaluateBlock(AuraStorageBehavior host,string type,double value)
    {
        if (!catalog.HasHostProviders || Disabled) return value;
        long now = Time;
        var entries = host.Current == null || host.NextEnd <= now
            ? BlockEffects.Selected(host.Attributes,Generation,now,catalog) : host.Current;
        return Observe(host.Blockentity,entries,type,value);
    }

    private double Observe(object host, ReadOnlySpan<ItemCandidate> entries, string? type = null, double value = 0)
    {
        if (!hostStates.TryGetValue(host,out var state))
        {
            if (entries.IsEmpty) return value;
            state = hostStates.GetOrCreateValue(host);
        }
        if (state.Busy)
        {
            if (type != null) throw new InvalidOperationException("Recursive evaluation on the same host");
            return value;
        }
        state.Busy = true;
        try
        {
            List<ItemCandidate>? next = null;
            int matched = 0;
            foreach (var entry in entries)
            {
                if (entry.Def.HostOperations.Length == 0) continue;
                bool passes = true;
                foreach (var gate in entry.Def.Conditions)
                    if (!gate.Test(null,host as ItemStack)) { passes = false; break; }
                if (!passes) continue;
                if (next == null && matched < state.Active.Count && Same(state.Active[matched],entry))
                {
                    matched++;
                    continue;
                }
                next ??= state.Active.GetRange(0,matched);
                next.Add(entry);
            }
            if (next != null || matched != state.Active.Count)
            {
                next ??= state.Active.GetRange(0,matched);
                for (int i=state.Active.Count-1;i>=0;i--)
                {
                    var old = state.Active[i];
                    if (!next.Exists(e=>Same(e,old))) RunHost(host,old,false);
                }
                foreach (var entry in next)
                    if (!state.Active.Exists(e=>Same(e,entry))) RunHost(host,entry,true);
                state.Active = next;
            }
            if (type != null)
                foreach (var entry in state.Active) value = RunHost(host,entry,null,type,value);
            return value;
        }
        finally
        {
            state.Busy = false;
            if (state.Active.Count == 0) hostStates.Remove(host);
        }

        static bool Same(ItemCandidate a,ItemCandidate b) => a.Id == b.Id && ReferenceEquals(a.Def,b.Def);
    }

    private double RunHost(object host, ItemCandidate entry, bool? activate, string? type = null, double value = 0)
    {
        var operations = entry.Def.HostOperations;
        for (int i=0;i<operations.Length;i++)
        {
            var op = operations[activate == false ? operations.Length-1-i : i];
            if (type != null && type != op.Type) continue;
            try
            {
                double result = value;
                if (op.Instance is IAuraItemOperation item)
                {
                    var context = new ItemEffectContext((ItemStack)host,entry.Id,entry.Def.Code,op.Index);
                    if (activate == true) item.Activate(context);
                    else if (activate == false) item.Deactivate(context);
                    else result = item.Evaluate(context,value);
                }
                else if (op.Instance is IAuraBlockOperation block)
                {
                    var context = new BlockEffectContext((BlockEntity)host,entry.Id,entry.Def.Code,op.Index);
                    if (activate == true) block.Activate(context);
                    else if (activate == false) block.Deactivate(context);
                    else result = block.Evaluate(context,value);
                }
                if (!double.IsFinite(result)) throw new ArithmeticException("Non-finite provider result");
                value = result;
            }
            catch (Exception ex) { error(new InvalidOperationException($"Aura {op.Type} on {entry.Id} failed",ex)); }
        }
        return value;
    }

    private void ClearHosts()
    {
        foreach (var pair in hostStates.ToArray()) Observe(pair.Key,[]);
        hostStates.Clear();
    }
}
