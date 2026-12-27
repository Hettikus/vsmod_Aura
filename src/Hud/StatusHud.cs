using System.Buffers.Binary;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace Aura;

internal sealed partial class StatusHud : HudElement
{
    private const string FileName = "aura-hud.json";
    private readonly FullscreenShaders fullscreen;
    private readonly HighlightRenderer highlights;
    private readonly string path = Path.Combine(GamePaths.ModConfig, FileName);
    private DateTime lastWrite;
    private HudConfig config = new();
    private HudStatus[] items = [];
    private List<HudSlot> slots = [];
    private readonly Dictionary<string, (int Id, int Width, int Height)> icons = new();
    private readonly Dictionary<(string Name, IconRegion Region), MeshRef?> regions = new();
    private readonly Dictionary<(string Text, int Size), LoadedTexture> labels = new();
    private readonly Dictionary<HudStatus, string> timers = new();
    private (int Width, double MapLeft, double Scale) geometry;
    internal HudConfig Config => config;
    internal long Elapsed => clock;
    private readonly WorldPresentationRenderer worldRenderer;
    private long clock => worldRenderer.Elapsed;
    private long received, lastSecond = -1, nextConfigCheck;
    private bool dirty = true, disposed;

    public StatusHud(ICoreClientAPI api,PresentationRegistry presentations) : base(api)
    {
        sessions = new(api,presentations,()=>api.World.Player?.Entity,message=>api.Logger.Warning(message));
        fullscreen=new(api);
        api.Event.ReloadShader+=fullscreen.Reload;
        shaderStart=new(BeginShaders);
        api.Event.RegisterRenderer(shaderStart,EnumRenderStage.Before,"aura-shader-controls");
        worldRenderer=new(()=>api.ElapsedMilliseconds,()=>api.IsGamePaused,UpdateWorld);
        api.Event.RegisterRenderer(worldRenderer,WorldPresentationRenderer.Stage,"aura-world-effects");
        highlights=new(api,this);
        api.Event.ReloadShader+=highlights.Reload;
        api.Event.RegisterRenderer(highlights,EnumRenderStage.AfterOIT,"aura-creature-highlights");
        WatchVisuals();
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
        worldRenderer.Start();
        tools.Load(capi);
        RefreshProviderEntities();
        RefreshBlocks();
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
                var defaults=JObject.FromObject(next);
                foreach (string key in new[]{nameof(HudConfig.ShowEffectNotifications),nameof(HudConfig.EnableContinuousEffects),
                    nameof(HudConfig.ShowEntityHighlights),nameof(HudConfig.MaxHighlightedEntities),
                    nameof(HudConfig.UseGameTime),nameof(HudConfig.ShowItemTooltips),nameof(HudConfig.ShowScreenEffects),
                    nameof(HudConfig.ShowCastParticles),nameof(HudConfig.SoundVolume),nameof(HudConfig.ContinuousParticleBudget),nameof(HudConfig.ParticleLodStart)})
                    if (!raw.TryGetValue(key,StringComparison.OrdinalIgnoreCase,out _))
                    {
                        raw[key] = defaults[key];
                        changed = true;
                    }
                if (changed) capi.StoreModConfig(raw, FileName);
            }
            ClearHover();
            bool toggle = config.EnableContinuousEffects != next.EnableContinuousEffects;
            config = next;
            if (toggle)
            {
                if (!config.EnableContinuousEffects) sessions.Clear(PresentationNow);
                else RefreshProviderEntities();
                RefreshBlocks();
            }
            dirty = true;
        }
        catch (Exception ex) { capi.Logger.Warning("[Aura] Cannot read {0}: {1}", FileName, ex.Message); }
        lastWrite = File.GetLastWriteTimeUtc(path);
    }

    internal void Receive(HudSnapshot snapshot)
    {
        if (disposed) return;
        ClearHover();
        SetActive(snapshot);
        var next = snapshot.Items ?? [];
        NotifyChanges(next);
        items = next;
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
        // Only retain text for the current minute and fallback text.
        var needed = new HashSet<(string,int)>();
        foreach (var slot in slots)
        {
            if (timers.TryGetValue(slot.Status, out var time)) needed.Add((time,slot.TextSize));
            if (slot.Status.Charges is int charges) needed.Add((charges.ToString(),slot.TextSize));
            long left = slot.Status.CooldownLeft(clock - received);
            if (left > 0)
                needed.Add((Math.Ceiling(left / 1000d).ToString(),slot.TextSize));
            needed.Add(("?",slot.TextSize));
        }
        foreach (var key in labels.Keys.Where(k => !needed.Contains(k)).ToArray())
        {
            labels[key].Dispose();
            labels.Remove(key);
        }
    }

    public override void OnRenderGUI(float deltaTime)
    {
        if (disposed || capi.HideGuis) return;
        long second = (clock - received) / 1000;
        bool tick = second != lastSecond;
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
        DrawContinuousScreens();
        DrawCastScreens();
        if (slots.Count == 0) { ClearHover(); return; }
        foreach (var slot in slots)
        {
            var icon = Icon(slot.Status.Icon);
            var region = slot.Status.IconUV;
            MeshRef? mesh = null;
            if (icon.Id <= 0 || (region != null &&
                (mesh = RegionMesh(slot.Status.Icon!, region, icon.Width, icon.Height)) == null))
            {
                icon = Icon(FallbackIcon);
                region = null;
            }
            if (icon.Id > 0)
            {
                var (w,h) = HudLayout.Fit(region?.Width ?? icon.Width, region?.Height ?? icon.Height, slot.Size);
                float x = (float)(slot.X+(slot.Size-w)/2), y = (float)(slot.Y+(slot.Size-h)/2);
                if (mesh == null) capi.Render.Render2DTexture(icon.Id, x, y, (float)w, (float)h);
                else capi.Render.Render2DTexture(mesh, icon.Id, x, y, (float)w, (float)h);
            }
            else
            {
                capi.Render.RenderRectangle((float)slot.X,(float)slot.Y,50,slot.Size,slot.Size,-1);
                Text("?",slot,slot.Y,slot.Size);
            }
            long left = slot.Status.CooldownLeft(clock - received);
            if (left > 0)
            {
                float height = slot.Size * Math.Min(1f, (float)left / Math.Max(1, slot.Status.CooldownMs));
                capi.Render.RenderRectangle((float)slot.X,(float)(slot.Y + slot.Size - height),51,slot.Size,height,unchecked((int)0x99000000));
                Text(Math.Ceiling(left / 1000d).ToString(),slot,slot.Y + slot.Size * 0.25,Math.Max(1,slot.Size / 2));
            }
            if (slot.Status.Charges is int charges)
            {
                int badgeWidth = Math.Max(1,slot.Size / 2);
                Text(charges.ToString(),slot with { X = slot.X + slot.Size - badgeWidth, Size = badgeWidth },
                    slot.Y,Math.Max(1,slot.Size / 3));
            }
            if (timers.TryGetValue(slot.Status,out var label)) Text(label,slot,slot.Y+slot.Size,slot.TextHeight);
        }
        DrawHover(second,scale);
    }

    internal const string FallbackIcon = "aura:textures/effects/question.png";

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

    private MeshRef? RegionMesh(string name, IconRegion region, int width, int height)
    {
        var key = (name, region);
        if (regions.TryGetValue(key, out var cached)) return cached;
        try { return regions[key] = capi.Render.UploadMesh(region.Quad(width, height)); }
        catch (Exception ex)
        {
            capi.Logger.Warning("[Aura] Cannot display icon region on {0}: {1}", name, ex.Message);
            return regions[key] = null;
        }
    }

    private void ClearText()
    {
        ClearHover();
        foreach (var texture in labels.Values) texture.Dispose();
        labels.Clear();
    }

    private void Invalidate()
    {
        ClearText();
        foreach (var mesh in regions.Values) mesh?.Dispose();
        regions.Clear();
        icons.Clear();
        appearances.Clear();
        if (!disposed && worldRenderer.Ready)
        {
            sessions.Clear(PresentationNow);
            tools.Load(capi);
            RefreshProviderEntities();
            RefreshBlocks(reload:true);
        }
        foreach (var mask in masks.Values) mask.Dispose();
        masks.Clear();
        dirty = true;
    }

    private void Leave()
    {
        worldRenderer.Dispose();
        worldUniforms.Restore();
        shaderTimeline.Clear();
        fullscreen.Reload();
        highlights.Dispose();
        if (IsOpened()) TryClose();
        items = [];
        receivedBaseline = false;
        overlays.Clear();
        streams.Clear();
        planes.Clear();
        ClearActive();
        ClearSounds();
        slots.Clear();
        timers.Clear();
        Invalidate();
    }

    public override void Dispose()
    {
        if (disposed) return;
        disposed = true;
        capi.Event.ReloadShader-=fullscreen.Reload;
        capi.Event.ReloadShader-=highlights.Reload;
        capi.Event.UnregisterRenderer(highlights,EnumRenderStage.AfterOIT);
        capi.Event.LevelFinalize -= Open;
        capi.Event.LeaveWorld -= Leave;
        capi.Event.ReloadTextures -= Invalidate;
        capi.Event.UnregisterEventBusListener(OnSettings);
        capi.Event.UnregisterRenderer(shaderStart,EnumRenderStage.Before);
        capi.Event.UnregisterRenderer(worldRenderer,WorldPresentationRenderer.Stage);
        UnwatchVisuals();
        Leave();
        base.Dispose();
    }
}
