using Vintagestory.API.Config;

namespace Aura;

// Compare final active sets by code. Slot transfers, timer updates and charge changes
// can replace an instance without changing the status the player experiences.
internal static class StatusNotifications
{
    internal static IEnumerable<(string Code, string Key, int Count)> Changes(HudStatus[] previous, HudStatus[] next)
    {
        var before = previous.CountBy(s => s.Code).ToDictionary();
        var after = next.CountBy(s => s.Code).ToDictionary();
        foreach (var (code, count) in before)
            if (!after.ContainsKey(code)) yield return (code, "lost", 0);
        foreach (var (code, count) in after)
        {
            int old = before.GetValueOrDefault(code);
            if (count != old) yield return (code, old == 0 ? "gained" : "stacks", count);
        }
    }
}

internal sealed partial class StatusHud
{
    private bool receivedBaseline;

    private void NotifyChanges(HudStatus[] next)
    {
        if (receivedBaseline && config.ShowEffectNotifications)
        {
            foreach (var (code, key, count) in StatusNotifications.Changes(items,next))
            {
                string name = ItemTooltips.EffectName(code);
                capi.ShowChatMessage(Lang.Get("aura:notice-" + key, name, count));
            }
        }
        receivedBaseline = true;
    }
}
