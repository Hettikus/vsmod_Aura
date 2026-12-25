using Aura;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace ExampleMod;

// These entry points run on the server. Pass a single portion to Drink.
public static class ProviderUsage
{
    public static void Craft(AuraSystem aura, ItemStack output, string brewJson, double speed, bool extraStack)
    {
        var data = EffectSpec.Parse(brewJson).ToJson();
        data["operations"]![0]!["value"] = speed;
        data["stacking"]!["brew"] = extraStack ? 1 : 0;
        var brew = new EffectSpec(data);
        aura.Validate(brew, "example");
        aura.Storage(output).Add("example:contents", brew);
    }

    public static EffectApplicationResult Drink(AuraSystem aura, ItemStack portion, Entity player) =>
        aura.Storage(portion).Apply("example:contents", player, "example:drink-speed");

    // Reconfirm after login. Tier zero withdraws the grant.
    public static EffectApplicationResult SetTalent(AuraSystem aura, Entity player, EffectSpec talent, int tier) =>
        aura.UpsertGrant(player, talent, "example:skill", tier);
}
