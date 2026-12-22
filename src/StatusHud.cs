using System.Buffers.Binary;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace Aura;

internal sealed class StatusHud : HudElement
{
    private const string FileName = "aura-hud.json";
    private readonly string path = Path.Combine(GamePaths.ModConfig, FileName);
    private DateTime lastWrite;
    private HudConfig config = new();
    private HudStatus[] items = [];
    private List<HudSlot> slots = [];
    private readonly Dictionary<string, (int Id, int Width, int Height)> icons = new();
    private readonly Dictionary<(string Text, int Size), LoadedTexture> labels = new();
    private readonly Dictionary<HudStatus, string> timers = new();
    private (int Width, double MapLeft, double Scale) geometry;
    internal HudConfig Config => config;
    internal long Elapsed => clock;
    private long clock, lastFrame, received, lastSecond = -1;
    private bool dirty = true, disposed;

    public StatusHud(ICoreClientAPI api) : base(api)
    {
        ReadConfig();
        api.Event.LevelFinalize += Open;
        api.Event.LeaveWorld += Leave;
        api.Event.ReloadTextures += Invalidate;
        api.Event.RegisterEventBusListener(OnSettings, filterByEventName: "imm.aura");
    }

    public override double DrawOrder => 0.08;
    public override bool Focusable => false;
    public override bool ShouldReceiveMouseEvents() => false;
    public override bool ShouldReceiveKeyboardEvents() => false;

    private void Open()
    {
        lastFrame = capi.World.ElapsedMilliseconds;
        TryOpen(false);
    }

    private void OnSettings(string name, ref EnumHandling handling, IAttribute data) =>
        capi.Event.EnqueueMainThreadTask(ReadConfig, "aura-hud-settings");

    private void ReadConfig()
    {
        if (disposed) return;
        try
        {
            var raw = capi.LoadModConfig<JObject>(FileName);
            var next = raw?.ToObject<HudConfig>();
            if (next == null)
            {
                if (File.Exists(path)) throw new InvalidDataException("Config is empty");
                next = new();
                capi.StoreModConfig(next, FileName);
            }
            if (next.Filters == null || next.Bars == null || next.Bars.Any(b =>
                b == null || string.IsNullOrEmpty(b.Filter) || !double.IsFinite(b.StartX) || !double.IsFinite(b.StartY)
                || b.Anchor is not ("minimap" or "left" or "right") || b.Growth is not ("left" or "right" or "up" or "down")))
                throw new InvalidDataException("Invalid HUD bars or filters");
            // IMM needs a concrete key even on clients with a customized layout.
            if (raw != null)
            {
                bool changed = false;
                foreach (string key in new[] { nameof(HudConfig.UseGameTime), nameof(HudConfig.ShowItemTooltips) })
                {
                    if (raw.TryGetValue(key, StringComparison.OrdinalIgnoreCase, out _)) continue;
                    raw[key] = true;
                    changed = true;
                }
                if (changed) capi.StoreModConfig(raw, FileName);
            }
            config = next;
            dirty = true;
        }
        catch (Exception ex) { capi.Logger.Warning("[Aura] Cannot read {0}: {1}", FileName, ex.Message); }
        lastWrite = File.GetLastWriteTimeUtc(path);
    }

    internal void Receive(HudSnapshot snapshot)
    {
        if (disposed) return;
        items = snapshot.Items ?? [];
        received = clock;
        lastSecond = -1;
        dirty = true;
    }

    private double MapLeft(int width)
    {
        foreach (var dialog in capi.Gui.OpenedGuis)
        {
            if (dialog is GuiDialogWorldMap { DialogType: EnumDialogType.HUD } map &&
                map.SingleComposer?.Bounds is { Alignment: EnumDialogArea.RightTop } bounds &&
                bounds.renderX > 0 && bounds.renderX < width) return bounds.renderX;
        }
        return width;
    }

    private void UpdateTimers()
    {
        timers.Clear();
        var calendar = capi.World.Calendar;
        double rate = config.DisplayRate(calendar == null ? 1 : calendar.SpeedOfTime * calendar.CalendarSpeedMul);
        foreach (var item in items)
        {
            if (item.RemainingMs is not long duration) continue;
            var text = HudLayout.Timer(item.Paused ? duration : duration - (clock - received), rate)!;
            timers[item] = text;
        }
        // Only retain text for the current minute and visible fallback initials.
        var needed = new HashSet<(string,int)>();
        foreach (var slot in slots)
        {
            if (timers.TryGetValue(slot.Status, out var time)) needed.Add((time,slot.TextSize));
            needed.Add((Initials(slot.Status.Code),slot.TextSize));
        }
        foreach (var key in labels.Keys.Where(k => !needed.Contains(k)).ToArray())
        {
            labels[key].Dispose();
            labels.Remove(key);
        }
    }

    public override void OnRenderGUI(float deltaTime)
    {
        if (disposed) return;
        long now = capi.World.ElapsedMilliseconds;
        if (!capi.IsGamePaused) clock += Math.Max(0, now - lastFrame);
        lastFrame = now;
        long second = (clock - received) / 1000;
        bool tick = second != lastSecond;
        if (tick && File.GetLastWriteTimeUtc(path) != lastWrite) ReadConfig();
        int width = capi.Render.FrameWidth;
        double scale = RuntimeEnv.GUIScale;
        double mapLeft = MapLeft(width);
        if (dirty || geometry != (width, mapLeft, scale))
        {
            if (scale != geometry.Scale) ClearText();
            geometry = (width, mapLeft, scale);
            slots = HudLayout.Arrange(config, items, width, mapLeft, scale);
            dirty = false;
            tick = true;
        }
        if (tick)
        {
            lastSecond = second;
            UpdateTimers();
        }
        if (capi.HideGuis || slots.Count == 0) return;
        foreach (var slot in slots)
        {
            var icon = Icon(slot.Status.Icon);
            if (icon.Id > 0)
            {
                var (w,h) = HudLayout.Fit(icon.Width,icon.Height,slot.Size);
                capi.Render.Render2DTexture(icon.Id, (float)(slot.X+(slot.Size-w)/2),
                    (float)(slot.Y+(slot.Size-h)/2), (float)w, (float)h);
            }
            else
            {
                capi.Render.RenderRectangle((float)slot.X,(float)slot.Y,50,slot.Size,slot.Size,-1);
                Text(Initials(slot.Status.Code),slot,slot.Y,slot.Size);
            }
            if (timers.TryGetValue(slot.Status,out var label)) Text(label,slot,slot.Y+slot.Size,slot.TextHeight);
        }
    }

    private static string Initials(string code)
    {
        string local = code[(code.IndexOf(':')+1)..];
        return local[..Math.Min(2,local.Length)].ToUpperInvariant();
    }

    private void Text(string text, HudSlot slot, double top, int height)
    {
        var key = (text,slot.TextSize);
        if (!labels.TryGetValue(key,out var texture))
        {
            var font = CairoFont.WhiteSmallText().WithFontSize(slot.TextSize).WithStroke([0,0,0,1],1.2);
            labels[key] = texture = capi.Gui.TextTexture.GenTextTexture(text,font);
        }
        var factor = Math.Min(1,Math.Min((double)slot.Size / texture.Width,(double)height / texture.Height));
        double w = texture.Width * factor, h = texture.Height * factor;
        capi.Render.Render2DTexturePremultipliedAlpha(texture.TextureId, slot.X+(slot.Size-w)/2,top+(height-h)/2,w,h);
    }

    private (int Id, int Width, int Height) Icon(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return default;
        if (icons.TryGetValue(name,out var cached)) return cached;
        try
        {
            var location = new AssetLocation(name);
            var data = capi.Assets.TryGet(location)?.Data;
            if (data == null || data.Length < 24 || !data.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))
                throw new InvalidDataException("Missing or invalid PNG");
            // Read only IHDR. The engine owns and caches the GPU texture.
            int width = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16,4));
            int height = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(20,4));
            if (width <= 0 || height <= 0) throw new InvalidDataException("Invalid PNG dimensions");
            return icons[name] = (capi.Render.GetOrLoadTexture(location),width,height);
        }
        catch (Exception ex)
        {
            capi.Logger.Warning("[Aura] Cannot display icon {0}: {1}",name,ex.Message);
            return icons[name] = default;
        }
    }

    private void ClearText()
    {
        foreach (var texture in labels.Values) texture.Dispose();
        labels.Clear();
    }

    private void Invalidate()
    {
        ClearText();
        icons.Clear();
        dirty = true;
    }

    private void Leave()
    {
        if (IsOpened()) TryClose();
        items = [];
        slots.Clear();
        timers.Clear();
        Invalidate();
    }

    public override void Dispose()
    {
        if (disposed) return;
        disposed = true;
        capi.Event.LevelFinalize -= Open;
        capi.Event.LeaveWorld -= Leave;
        capi.Event.ReloadTextures -= Invalidate;
        capi.Event.UnregisterEventBusListener(OnSettings);
        Leave();
        base.Dispose();
    }
}
