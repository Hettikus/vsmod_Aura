using Aura;
using Newtonsoft.Json.Linq;

namespace ExampleMod;

// Call Register from your server ModSystem.Start. Use your own mod ID.
public static class HostOperations
{
    public static void Register(AuraSystem aura, string domain)
    {
        aura.RegisterEffectType<ToolYield>(domain + ":toolYield");
        aura.RegisterEffectType<StationSpeed>(domain + ":stationSpeed");
    }

    internal static double Number(JObject settings,string field)
    {
        if (settings.Count != 2 || settings[field]?.Type is not (JTokenType.Integer or JTokenType.Float)
            || !double.IsFinite((double)settings[field]!) || (double)settings[field]! < 0)
            throw new ArgumentException($"Expected type and a finite, nonnegative {field}");
        return (double)settings[field]!;
    }
}

public sealed class ToolYield : IAuraItemOperation
{
    private double bonus;
    public void Configure(JObject settings,bool periodic) => bonus = HostOperations.Number(settings,"bonus");

    public double Evaluate(ItemEffectContext context,double value) =>
        value + bonus * context.Host.Attributes.GetInt("example:quality",1);
}

public sealed class StationSpeed : IAuraBlockOperation
{
    private double factor;
    public void Configure(JObject settings,bool periodic) => factor = HostOperations.Number(settings,"factor");

    public double Evaluate(BlockEffectContext context,double value) => value * factor;
}
