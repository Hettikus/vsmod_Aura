using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace Aura;

internal sealed record Activation(string Location, string Hand, string? Other, string[] Tags)
{
    internal static readonly Activation Equipped = new("equipped","either",null,[]);

    internal static Activation Read(JToken? token)
    {
        if (token == null) return Equipped;
        if (token is not JObject obj || obj.Properties().Any(p => p.Name != "otherHandTags" && p.Value.Type != JTokenType.String) ||
            obj.Properties().Any(p => p.Name is not
            ("location" or "hand" or "otherHand" or "otherHandTags")) ||
            (string?)obj["location"] is not ("equipped" or "held" or "hotbar" or "backpack" or "inventory"))
            throw AuraValidationException.At(token, "An item activation with a supported location");
        string location = (string)obj["location"]!;
        string hand = (string?)obj["hand"] ?? "either";
        string? other = (string?)obj["otherHand"];
        var tags = Definition.TagsOf(obj["otherHandTags"]);
        if (location != "held" && obj.Count > 1 || hand is not ("main" or "off" or "either" or "both") ||
            other is not (null or "empty" or "occupied") || other == "empty" && (tags.Length > 0 || hand == "both") ||
            obj["otherHandTags"] != null && tags.Length == 0 || tags.Any(t => t.StartsWith('-')))
            throw AuraValidationException.At(token, "Compatible hand requirements");
        return new(location,hand,other,tags);
    }

    internal bool Matches(string area, ItemSlot slot, ItemSlot? main, ItemSlot? off, ICoreAPI? api)
    {
        if (Location == "inventory") return true;
        if (Location == "backpack") return area == "backpack" && slot is not ItemSlotBackpack;
        if (Location != "held") return Location == area;
        if (area != "hotbar" || (slot != main && slot != off)) return false;
        bool primary = slot == main;
        if ((Hand is "both" or "main") && !primary || Hand == "off" && primary) return false;
        var opposite = primary ? off : main;
        var stack = opposite == slot ? null : opposite?.Itemstack;
        if (Other == "empty") return stack == null;
        if (stack == null) return Hand != "both" && Tags.Length == 0 && Other == null;
        if (Hand == "both" && !stack.Collectible.Code.Equals(slot.Itemstack!.Collectible.Code)) return false;
        if (Tags.Length == 0) return true;
        return api != null && api.CollectibleTagRegistry.SlowEnumerateTagNames(stack.Collectible.GetTags(stack)).Any(Tags.Contains);
    }
}

internal sealed class PlayerEquipment(Effects runtime, EntityPlayer player) : IDisposable
{
    private readonly Dictionary<string,GearTimers> trackers = new();
    private bool suspended;

    internal void Bind(IPlayerInventoryManager manager)
    {
        BindOne("equipped",manager.GetOwnInventory(GlobalConstants.characterInvClassName));
        BindOne("hotbar",manager.GetHotbarInventory());
        BindOne("backpack",manager.GetOwnInventory(GlobalConstants.backpackInvClassName));

        void BindOne(string area, IInventory? inventory)
        {
            if (trackers.TryGetValue(area,out var old))
            {
                if (old.BoundTo(inventory,manager)) return;
                trackers.Remove(area);
                old.Dispose();
            }
            if (inventory != null) trackers[area] = new(inventory,runtime,player,area,manager,suspended);
        }
    }

    internal void SelectionChanged() => trackers.GetValueOrDefault("hotbar")?.HandsChanged();
    internal void Suspend(bool value)
    {
        suspended = value;
        foreach (var t in trackers.Values) t.Suspend(value);
    }
    internal void Invalidate() { foreach (var t in trackers.Values) t.Invalidate(); }
    public void Dispose() { foreach (var t in trackers.Values) t.Dispose(); trackers.Clear(); }
}

public sealed partial class AuraSystem
{
    private void SelectionChanged(IServerPlayer player, ActiveSlotChangeEventArgs args)
    {
        if (player.Entity is {} entity && equipment.TryGetValue(entity,out var gear)) gear.SelectionChanged();
    }
}
