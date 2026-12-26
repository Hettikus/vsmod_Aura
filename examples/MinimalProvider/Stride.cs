using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace AuraSample;

public sealed class Stride : IMagnitudeOperation
{
    private float bonus;

    public void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Count != 2 ||
            settings["bonus"]?.Type is not (JTokenType.Integer or JTokenType.Float))
            throw new ArgumentException("Stride requires a continuous effect and a numeric bonus.");
        bonus = (float)settings["bonus"]!;
        if (!float.IsFinite(bonus) || bonus <= 0 || bonus > 1)
            throw new ArgumentException("Stride bonus must be greater than zero and at most one.");
    }

    // Only touch this instance's contribution. Other providers may change the same stat.
    public void Activate(EffectContext context) =>
        context.Host.Stats.Set("walkspeed", context.Key, bonus * context.MagnitudeFactor, false);

    public void Deactivate(EffectContext context) =>
        context.Host.Stats.Remove("walkspeed", context.Key);
}

public sealed class StrideSystem : ModSystem
{
    private AuraSystem aura = null!;

    internal static readonly EffectSpec Example = EffectSpec.Parse("""
        {
          "code": "aurasample:quick-step",
          "tags": ["buff"],
          "duration": { "type": "time", "value": 20, "unit": "seconds" },
          "operations": [{ "type": "aurasample:stride", "bonus": 0.10 }]
        }
        """);

    internal static void Register(AuraSystem system)
    {
        system.RegisterEffectType<Stride>("aurasample:stride");
        system.Validate(Example, "aurasample");
    }

    public override void Start(ICoreAPI api)
    {
        if (api is not ICoreServerAPI server) return;
        aura = server.ModLoader.GetModSystem<AuraSystem>()
            ?? throw new InvalidOperationException("Aura must load before Aura Sample.");
        Register(aura);
    }

    public override void StartServerSide(ICoreServerAPI api)
    {
        api.ChatCommands.Create("aurastride")
            .WithDescription("Apply the sample walking speed effect to yourself.")
            .RequiresPrivilege("auraadmin")
            .HandleWith(args =>
            {
                if (args.Caller.Player?.Entity is not { } player)
                    return TextCommandResult.Error("Run /aurastride in player chat.");
                var result = aura.ApplyDirect(player, Example, "aurasample:command");
                return result.Success
                    ? TextCommandResult.Success($"Stride — {result.Outcome}")
                    : TextCommandResult.Error($"Stride — {result.Failure}");
            });
    }
}
