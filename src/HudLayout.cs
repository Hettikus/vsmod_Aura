using Newtonsoft.Json;
using ProtoBuf;

namespace Aura;

[ProtoContract]
internal sealed class VisionContribution
{
    [ProtoMember(1)] public int Bonus { get; set; }
    [ProtoMember(2)] public float Factor { get; set; }
}

[ProtoContract]
internal sealed class HudSnapshot
{
    [ProtoMember(1)] public HudStatus[] Items { get; set; } = [];
    [ProtoMember(2)] public float Strength { get; set; }
    [ProtoMember(3)] public int? PerceptionBonus { get; set; }
    [ProtoMember(4)] public long WorldMs { get; set; }
    [ProtoMember(5)] public long Generation { get; set; }
    [ProtoMember(6)] public List<VisionContribution> VisionFactors { get; set; } = [];
}

[ProtoContract]
internal sealed class HudStatus
{
    [ProtoMember(1)] public string Code { get; set; } = "";
    [ProtoMember(2)] public string[] Tags { get; set; } = [];
    [ProtoMember(3)] public string? Icon { get; set; }
    [ProtoMember(4)] public long? RemainingMs { get; set; }
    [ProtoMember(5)] public bool Paused { get; set; }
}

internal sealed class HudConfig
{
    public bool ShowItemTooltips { get; set; } = true;
    public bool UseGameTime { get; set; } = true;

    internal double DisplayRate(double calendarSpeed) =>
        UseGameTime && double.IsFinite(calendarSpeed) && calendarSpeed > 0 ? calendarSpeed : 1;

    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public Dictionary<string,string> Filters { get; set; } = new() { ["Buffs"]="buff", ["Debuffs"]="debuff" };
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public List<HudBar> Bars { get; set; } =
    [
        new() { Filter="Buffs" },
        new() { Filter="Debuffs", FollowPrevious=true, StartY=4 }
    ];
}

internal sealed class HudBar
{
    public string Filter { get; set; } = "";
    public string Anchor { get; set; } = "minimap";
    public double StartX { get; set; } = -10;
    public double StartY { get; set; } = 10;
    public bool FollowPrevious { get; set; }
    public string Growth { get; set; } = "left";
    public int IconSize { get; set; } = 40;
    public int TextSize { get; set; } = 13;
    public int WrapCount { get; set; } = 10;
    public int Gap { get; set; } = 4;
}

internal sealed class TagFilter
{
    private readonly HashSet<string> include = new(StringComparer.Ordinal);
    private readonly HashSet<string> exclude = new(StringComparer.Ordinal);

    private readonly bool matchWithoutInclude;

    internal TagFilter(string? csv) : this((csv ?? "").Split(',',
        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), false) { }

    internal TagFilter(string[] tags, bool allowExclusionsOnly)
    {
        foreach (var tag in tags)
        {
            if (tag.StartsWith('-')) exclude.Add(tag[1..].Trim());
            else include.Add(tag);
        }
        matchWithoutInclude = allowExclusionsOnly && include.Count == 0;
    }

    internal bool Matches(string[] tags) =>
        (matchWithoutInclude || tags.Any(include.Contains)) && !tags.Any(exclude.Contains);
}

internal readonly record struct HudSlot(HudStatus Status, double X, double Y, int Size, int TextSize, int TextHeight);

internal static class HudLayout
{
    internal static string? Timer(long? remainingMs, double rate = 1)
    {
        if (remainingMs is not long ms) return null;
        long minutes = ms <= 0 ? 0 : (long)Math.Clamp(Math.Ceiling(ms * rate / 60000d), 1, long.MaxValue / 60);
        return FormattableString.Invariant($"{minutes / 60:00}:{minutes % 60:00}");
    }

    internal static (double Width, double Height) Fit(int width, int height, int size)
    {
        double factor = (double)size / Math.Max(width, height);
        return (width * factor, height * factor);
    }

    // The first matching bar owns each instance. Never merge by effect code.
    internal static List<HudSlot> Arrange(HudConfig config, HudStatus[] statuses, int viewport,
        double mapLeft, double scale)
    {
        var result = new List<HudSlot>();
        var claimed = new HashSet<HudStatus>();
        double bottom = 0;
        foreach (var bar in config.Bars)
        {
            var filter = new TagFilter(config.Filters.GetValueOrDefault(bar.Filter));
            var matches = statuses.Where(s => !claimed.Contains(s) && filter.Matches(s.Tags)).ToArray();
            int size = (int)Math.Clamp(Math.Round(bar.IconSize * scale), 1, 64);
            int font = Math.Clamp(bar.TextSize, 1, 64);
            int textHeight = (int)Math.Ceiling((font * 1.45 + 3) * scale);
            double gap = Math.Clamp(bar.Gap,0,256) * scale;
            double dx = size + gap, dy = size + textHeight + gap;
            bool vertical = bar.Growth is "up" or "down";
            bool left = bar.Growth == "left";
            double anchor = bar.Anchor switch { "left" => 0, "right" => viewport, _ => mapLeft };
            double x = anchor + bar.StartX * scale - (left ? size : 0);
            double y = (bar.FollowPrevious ? bottom : 0) + bar.StartY * scale;
            int wrap = Math.Max(1, bar.WrapCount);
            double next = y + size + textHeight;
            for (int i = 0; i < matches.Length; i++)
            {
                int col = vertical ? i / wrap : i % wrap;
                int row = vertical ? i % wrap : i / wrap;
                double sx = x + (left ? -1 : 1) * dx * col;
                double sy = y + (bar.Growth == "up" ? -1 : 1) * dy * row;
                next = Math.Max(next, sy + size + textHeight);
                claimed.Add(matches[i]);
                result.Add(new(matches[i], Math.Round(sx), Math.Round(sy), size, font, textHeight));
            }
            bottom = next;
        }
        return result;
    }
}
