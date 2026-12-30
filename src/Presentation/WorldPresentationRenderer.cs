using Vintagestory.API.Client;

namespace Aura;

// This stage runs after the held-item matrices are available, even with the GUI hidden.
internal sealed class WorldPresentationRenderer(System.Func<long> now,System.Func<bool> paused,Action update) : IRenderer
{
    internal const EnumRenderStage Stage=EnumRenderStage.AfterBlit;
    public double RenderOrder => 0.9;
    public int RenderRange => 1;
    internal bool Ready { get; private set; }
    internal long Elapsed { get; private set; }
    private long previous;

    internal void Start()
    {
        previous=now();
        Ready=true;
    }

    public void OnRenderFrame(float dt,EnumRenderStage stage)
    {
        if (!Ready || stage!=Stage) return;
        long current=now();
        if (!paused()) Elapsed+=Math.Max(0,current-previous);
        previous=current;
        update();
    }

    public void Dispose() => Ready=false;
}

internal sealed partial class StatusHud
{
    private void UpdateWorld()
    {
        worldUniforms.Restore();
        fullscreen.Draw(shaderTimeline.Custom);
        highlights.Composite();
        if (clock>=nextConfigCheck)
        {
            nextConfigCheck=clock+1000;
            if (File.GetLastWriteTimeUtc(path)!=lastWrite) ReadConfig();
        }
        sessions.CheckRanges(PresentationNow,nearby);
        UpdateContinuous();
        UpdateCastParticles();
        if (voices.Count>0) voices.Update(capi,clock,config.SoundVolume,config.EnableContinuousEffects);
    }
}
