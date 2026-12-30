using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common.Entities;

namespace Aura;

internal sealed record AnimationCue(int Frame, SoundLayer Sound)
{
    internal static AnimationCue Read(JToken token, float range)
    {
        if (token is not JObject src || src.Properties().Any(p => p.Name is not
            ("frame" or "sound" or "position" or "pitch" or "volume" or "rangeMultiplier")))
            throw AuraValidationException.At(token,"Expected an animation sound cue");
        if (src["frame"] is { } frame && (frame.Type != JTokenType.Integer || Definition.Number(frame) is <0 or >int.MaxValue))
            throw AuraValidationException.ForField(src,"frame","Expected a nonnegative frame index");
        var data=(JObject)src.DeepClone();
        data.Remove("frame");
        data["type"]="aura:sound";
        data["position"] ??= "head";
        if ((string?)data["position"]=="body") data["position"]="center";
        data["rangeMultiplier"] ??= range;
        return new((int?)src["frame"]??0,(SoundLayer)VisualLayer.Parse(data));
    }

    internal JObject Roll(Random random)
    {
        var o=Sound.Roll(random);
        o.Remove("type");
        o.Remove("audience");
        o.Remove("delay");
        o["frame"]=Frame;
        return o;
    }
}

internal sealed record AnimationLayer(string Target, string Code, string Mode, float Speed, float Chance,
    bool SkipWhileBusy, AnimationCue[] Sounds) : VisualLayer(Target,0)
{
    internal static AnimationLayer Read(JObject o,bool lasting,float? interval)
    {
        if (o.Properties().Any(p=>p.Name is not ("type" or "animation" or "mode" or "speed" or "chance" or
            "skipWhileBusy" or "sounds" or "audience" or "rangeMultiplier")))
            throw new ArgumentException("Unknown animation layer field");
        string Text(string key,string fallback) => o[key] == null ? fallback : o[key]!.Type==JTokenType.String ?
            (string)o[key]! : throw AuraValidationException.ForField(o,key,"Expected a string");
        float Number(string key,float min,float max)
        {
            float n=o[key]==null ? 1 : Definition.Number(o[key]);
            return n>=min && n<=max ? n : throw AuraValidationException.ForField(o,key,$"Expected {min} to {max}");
        }
        var code=Text("animation","");
        if (string.IsNullOrWhiteSpace(code) || code.Length>128)
            throw AuraValidationException.ForField(o,"animation","Expected an animation code up to 128 characters");
        var mode=lasting ? interval.HasValue ? "periodic" : "continuous" : "once";
        if (Text("mode",mode)!=mode || mode=="continuous" && o["chance"]!=null)
            throw new ArgumentException("Use once for casts, periodic with interval, or continuous without interval or chance");
        var target=Text("audience","nearby");
        if (target is not ("nearby" or "self" or "others")) throw new ArgumentException("Invalid animation audience");
        if (o["skipWhileBusy"] is {Type:not JTokenType.Boolean}) throw new ArgumentException("Expected boolean skipWhileBusy");
        if (o["sounds"]!=null && o["sounds"] is not JArray {Count:>=1 and <=8})
            throw new ArgumentException("Expected one to eight animation sound cues");
        float range=Number("rangeMultiplier",.01f,10);
        return new(target,code,mode,Number("speed",.1f,4),Number("chance",0,1),(bool?)o["skipWhileBusy"]??true,
            o["sounds"]?.Select(s=>AnimationCue.Read(s,range)).OrderBy(c=>c.Frame).ToArray()??[]) {RangeMultiplier=range};
    }

    // One server decision per playback, shared by every audience and camera.
    internal string? Roll(Random random)
    {
        if (Chance<1 && random.NextDouble()>=Chance) return null;
        var o=new JObject {["type"]="aura:animation",["animation"]=Code,["speed"]=Speed,
            ["mode"]=Mode=="continuous" ? "continuous" : "once",["skipWhileBusy"]=SkipWhileBusy,
            ["audience"]=Audience,["rangeMultiplier"]=RangeMultiplier};
        if (Sounds.Length>0) o["sounds"]=new JArray(Sounds.Select(c=>c.Roll(random)));
        return o.ToString(Formatting.None);
    }
}

internal sealed partial class Effects
{
    internal Action<Entity,CastVisuals>? PlayPeriodic;

    private void StartAnimations(Effect effect,long now)
    {
        if (effect.PausedAt!=null || effect.Count==0 || effect.Presentation!=null) return;
        var layers=effect.Definition.Spec.Continuous;
        for (int i=0;i<layers.Length;i++)
        {
            var layer=layers[i];
            if (layer.Visual is not (AnimationLayer or VoiceLayer)) continue;
            if (layer.Visual is VoiceLayer && effect.Host is not Vintagestory.API.Common.EntityPlayer) continue;
            var state=effect.Presentation ??= new();
            if (layer.Visual is AnimationLayer { Mode:"continuous" } anim)
            {
                state.Loops[i]=anim.Roll(Random.Shared)!;
                continue;
            }
            var plan=new CastVisuals(layer);
            long due=now;
            void Repeat(long time)
            {
                if (effect.Presentation!=state || effect.Expired(time)) return;
                ArmNext(time);
                try { PlayPeriodic?.Invoke(effect.Host,plan); }
                catch (Exception ex) { error(ex); }
            }
            void ArmNext(long time)
            {
                long delay=layer.Interval-(time-due)%layer.Interval;
                if (time>long.MaxValue-delay) return;
                due=time+delay;
                Schedule.Set(Repeat,due);
            }
            state.Timers.Add(Repeat);
            ArmNext(now);
        }
    }

    private void StopAnimations(Effect effect)
    {
        if (effect.Presentation==null) return;
        foreach (var timer in effect.Presentation.Timers) Schedule.Set(timer,null);
        effect.Presentation=null;
    }
}

internal sealed class AnimationPresentation
{
    internal readonly Dictionary<int,string> Loops=new();
    internal readonly List<Action<long>> Timers=new();
}
