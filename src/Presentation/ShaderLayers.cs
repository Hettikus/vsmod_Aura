using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;

namespace Aura;

// Public JSON names describe effects. Arbitrary engine pass names are not safe
// to draw as fullscreen quads (they expect different textures and uniforms).
internal sealed record ShaderLayer(string Name,float Strength,float FadeIn,float Hold,float FadeOut,
    Dictionary<string,float> Parameters) : VisualLayer("self",0)
{
    internal bool Native => Name.StartsWith("game:",StringComparison.Ordinal);
    internal float Duration => FadeIn+Hold+FadeOut;
    internal float Gain(float time,bool active) => Strength * (time<FadeIn ? time/FadeIn :
        active || time<FadeIn+Hold ? 1 : FadeOut==0 ? 0 : Math.Max(0,(Duration-time)/FadeOut));

    internal static ShaderLayer Read(JObject o)
    {
        foreach (var field in o.Properties())
            if (field.Name is not ("type" or "shader" or "strength" or "parameters" or "fadeIn" or "hold" or "fadeOut"))
                throw AuraValidationException.At(field.Value,"Unsupported shader field");
        if (o["shader"]?.Type!=JTokenType.String || o["shader"]!.ToString() is not {Length:<=192} name ||
            !Regex.IsMatch(name,@"\A(?:game:[A-Za-z]+|[a-z0-9_-]+:(?:[a-z0-9_-]+/)*[a-z0-9_-]+)\z"))
            throw AuraValidationException.ForField(o,"shader","Expected domain:shadername without extension");
        bool native=name.StartsWith("game:",StringComparison.Ordinal);
        if (native && name is not ("game:frost" or "game:psychedelic" or "game:glitch" or "game:glitchWaviness"
            or "game:nightVision" or "game:drunk" or "game:perception"))
            throw AuraValidationException.ForField(o,"shader","Unknown game shader control");
        Dictionary<string,float> parameters=new(StringComparer.Ordinal);
        if (o["parameters"] is {} token)
        {
            if (token is not JObject {Count:>=1 and <=16} values)
                throw AuraValidationException.At(token,"Expected 1–16 shader parameters");
            foreach (var p in values.Properties())
            {
                if (!Regex.IsMatch(p.Name,@"\A[A-Za-z_][A-Za-z0-9_]{0,63}\z") ||
                    p.Name.StartsWith("gl_",StringComparison.Ordinal) || p.Name is "scene" or "strength" or "time" or "resolution")
                    throw AuraValidationException.At(p.Value,"Invalid or reserved shader uniform");
                parameters.Add(p.Name,Definition.Number(p.Value));
            }
        }
        if (name=="game:perception")
        {
            if (parameters.Count!=1 || !parameters.TryGetValue("id",out float id) || id<1 || id>65535 || id!=MathF.Truncate(id))
                throw AuraValidationException.ForField(o,"parameters","Expected a positive perception id up to 65535");
        }
        else if (native && parameters.Count!=0)
            throw AuraValidationException.ForField(o,"parameters","This control takes only strength");
        float Number(string key,float fallback,float max)
        {
            var n=o[key]==null ? fallback : Definition.Number(o[key]);
            return n>=0 && n<=max ? n : throw AuraValidationException.ForField(o,key,$"Expected 0 to {max}");
        }
        var result=new ShaderLayer(name,Number("strength",1,1),Number("fadeIn",.15f,10),
            Number("hold",.15f,10),Number("fadeOut",.6f,10),parameters);
        if (result.Duration==0) throw new ArgumentException("Empty shader duration");
        return result;
    }
}

internal readonly record struct ShaderPass(ShaderLayer Layer,float Strength,float Time);

internal sealed class ShaderTimeline
{
    private sealed record Entry(ShaderLayer Layer,long Start,string? Json);
    private readonly List<Entry> casts=[];
    private List<Entry> active=[];
    internal readonly List<ShaderPass> Custom=[];
    internal NativeStrengths Native;
    internal const int MaxPasses=4;

    internal void Cast(ShaderLayer layer,long now)
    {
        if (casts.Count>=12) casts.RemoveAt(0);
        casts.Add(new(layer,now,null));
    }

    internal void SetActive(ActiveLayer[] layers,long now)
    {
        if (active.Count==0 && !Array.Exists(layers,static l=>l.Visual is ShaderLayer)) return;
        List<Entry> next=[];
        foreach (var layer in layers)
        {
            if (layer.Visual is not ShaderLayer shader) continue;
            int index=active.FindIndex(e=>e.Json==layer.Json);
            if (index<0) next.Add(new(shader,now,layer.Json));
            else { next.Add(active[index]); active.RemoveAt(index); }
        }
        active=next;
    }

    internal void Collect(long now,bool enabled,bool lasting)
    {
        Native=default;
        Custom.Clear();
        if (!enabled) { casts.Clear(); return; }
        if (lasting) foreach (var entry in active) CollectOne(entry,now);
        for (int i=0;i<casts.Count;)
        {
            var entry=casts[i];
            if ((now-entry.Start)/1000f>=entry.Layer.Duration) casts.RemoveAt(i);
            else { CollectOne(entry,now); i++; }
        }
    }

    private void CollectOne(Entry entry,long now)
    {
        var time=Math.Max(0,now-entry.Start)/1000f;
        float gain=entry.Layer.Gain(time,entry.Json!=null);
        if (gain<=0) return;
        if (entry.Layer.Native) Native.Add(entry.Layer,gain);
        else if (Custom.Count<MaxPasses) Custom.Add(new(entry.Layer,gain,time));
    }

    internal void Clear()
    {
        active.Clear();
        casts.Clear();
        Custom.Clear();
        Native=default;
    }
}

internal struct NativeStrengths
{
    internal float Frost,Psychedelic,Glitch,Waviness,Night,Perception;
    internal int Id;
    internal bool Any => Frost>0 || Psychedelic>0 || Glitch>0 || Waviness>0 || Night>0 || Perception>0;

    internal void Add(ShaderLayer layer,float amount)
    {
        switch (layer.Name)
        {
            case "game:frost": Frost=Math.Max(Frost,amount); break;
            case "game:psychedelic": Psychedelic=Math.Max(Psychedelic,amount); break;
            case "game:glitch": Glitch=Math.Max(Glitch,amount); break;
            case "game:glitchWaviness": Waviness=Math.Max(Waviness,amount); break;
            case "game:nightVision": Night=Math.Max(Night,amount); break;
            case "game:drunk":
            case "game:perception":
                if (amount>=Perception)
                {
                    Id=layer.Name=="game:drunk" ? 2 : (int)layer.Parameters["id"];
                    Perception=amount;
                }
                break;
        }
    }
}

// Limit overrides to the world draw. Leave changes made by later renderers intact.
internal sealed class WorldUniforms
{
    private DefaultShaderUniforms? target;
    private NativeStrengths before,applied;
    private static NativeStrengths Read(DefaultShaderUniforms u) => new()
    {
        Frost=u.FrostVignetting,Psychedelic=u.PsychedelicStrength,Glitch=u.GlitchStrength,
        Waviness=u.GlitchWaviness,Night=u.NightVisionStrength,Id=u.PerceptionEffectId,Perception=u.PerceptionEffectIntensity
    };

    internal void Apply(DefaultShaderUniforms u,NativeStrengths value)
    {
        Restore();
        if (!value.Any) return;
        target=u;
        before=Read(u);
        if (value.Frost>0) u.FrostVignetting=Math.Max(before.Frost,value.Frost);
        if (value.Psychedelic>0) u.PsychedelicStrength=Math.Max(before.Psychedelic,value.Psychedelic);
        if (value.Glitch>0) u.GlitchStrength=Math.Max(before.Glitch,value.Glitch);
        if (value.Waviness>0) u.GlitchWaviness=Math.Max(before.Waviness,value.Waviness);
        if (value.Night>0) u.NightVisionStrength=Math.Max(before.Night,value.Night);
        if (value.Perception>0)
        {
            u.PerceptionEffectId=value.Id;
            u.PerceptionEffectIntensity=value.Id==before.Id ? Math.Max(before.Perception,value.Perception) : value.Perception;
        }
        applied=Read(u);
    }

    internal void Restore()
    {
        if (target is not {} u) return;
        target=null;
        if (u.FrostVignetting==applied.Frost) u.FrostVignetting=before.Frost;
        if (u.PsychedelicStrength==applied.Psychedelic) u.PsychedelicStrength=before.Psychedelic;
        if (u.GlitchStrength==applied.Glitch) u.GlitchStrength=before.Glitch;
        if (u.GlitchWaviness==applied.Waviness) u.GlitchWaviness=before.Waviness;
        if (u.NightVisionStrength==applied.Night) u.NightVisionStrength=before.Night;
        if (u.PerceptionEffectId==applied.Id)
        {
            u.PerceptionEffectId=before.Id;
            if (u.PerceptionEffectIntensity==applied.Perception) u.PerceptionEffectIntensity=before.Perception;
        }
    }
}

internal sealed class ShaderStart(Action begin) : IRenderer
{
    public double RenderOrder => 1.01;
    public int RenderRange => 1;
    public void OnRenderFrame(float dt,EnumRenderStage stage) => begin();
    public void Dispose() { }
}

internal sealed partial class StatusHud
{
    private readonly ShaderStart shaderStart;
    private readonly ShaderTimeline shaderTimeline=new();
    private readonly WorldUniforms worldUniforms=new();

    private void BeginShaders()
    {
        worldUniforms.Restore();
        if (disposed || !worldRenderer.Ready) return;
        shaderTimeline.Collect(clock,config.ShowScreenEffects,config.EnableContinuousEffects);
        if (shaderTimeline.Native.Any) worldUniforms.Apply(capi.Render.ShaderUniforms,shaderTimeline.Native);
    }
}
