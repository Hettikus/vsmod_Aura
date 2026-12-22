using Vintagestory.API.Datastructures;

namespace Aura;

internal sealed record StackRule(string? Tag, int Bonus, string Overflow);
internal sealed record StackRules(StackRule Same, StackRule[] Types, float? Comparison);

public sealed record EffectOrigin(string HostType, string HostCode)
{
    internal TreeAttribute Save()
    {
        var row = new TreeAttribute();
        row.SetString("hostType", HostType);
        row.SetString("hostCode", HostCode);
        return row;
    }

    internal static EffectOrigin Read(ITreeAttribute row) => new(row.GetString("hostType")!, row.GetString("hostCode")!);
}
