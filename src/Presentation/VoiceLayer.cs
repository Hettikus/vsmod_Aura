using Newtonsoft.Json.Linq;
using Vintagestory.API.Util;

namespace Aura;

// Note pairs are endpoints, including downward glides. They never represent a random range.
internal readonly record struct VoiceNote(float Start, float Duration, float FromPitch, float ToPitch,
    float FromVolume, float ToVolume, float Frequency=0, float Amplitude=0)
{
    internal float End => Start+Duration;

    internal (float Pitch,float Volume) Sample(float age)
    {
        float t=Math.Clamp(age/Duration,0,1);
        float pitch=FromPitch+(ToPitch-FromPitch)*t;
        if (Amplitude>0) pitch+=Amplitude*MathF.Sin(MathF.Tau*Frequency*age);
        return (Math.Clamp(pitch,.1f,4), Math.Clamp(FromVolume+(ToVolume-FromVolume)*t,0,1));
    }
}

internal sealed record VoiceLayer(string Target, EnumTalkType? Response, VoiceNote[] Notes,
    float Volume, float Pitch, float Speed, float Variation, float Delay) : VisualLayer(Target,0)
{
    private static float Scalar(JToken value,float min,float max)
    {
        float number=Definition.Number(value);
        return number>=min && number<=max ? number :
            throw AuraValidationException.At(value,$"Expected a number between {min} and {max}");
    }

    private static float Number(JObject o,string key,float fallback,float min,float max) =>
        o[key] is {} t ? Scalar(t,min,max) : fallback;

    private static (float,float) Ends(JToken? value,float min,float max)
    {
        if (value is JArray {Count:2} pair) return (Scalar(pair[0],min,max),Scalar(pair[1],min,max));
        float n=value==null?1:Scalar(value,min,max);
        return (n,n);
    }

    private static VoiceNote ReadNote(JToken token,float start)
    {
        if (token is not JObject o || o.Properties().Any(p=>p.Name is not
            ("start" or "duration" or "pitch" or "volume" or "vibrato")))
            throw AuraValidationException.At(token,"Expected a voice note");
        if (o["duration"]==null) throw AuraValidationException.ForField(o,"duration","A note duration in seconds");
        var (p,q)=Ends(o["pitch"],.1f,4);
        var (v,w)=Ends(o["volume"],0,1);
        float frequency=0,amplitude=0;
        if (o["vibrato"] is {} vibrato)
        {
            if (vibrato is not JObject b || b.Properties().Any(prop=>prop.Name is not ("frequency" or "amplitude")))
                throw AuraValidationException.At(vibrato,"Expected vibrato frequency and amplitude");
            frequency=Number(b,"frequency",5,.1f,30);
            amplitude=Number(b,"amplitude",0,0,1);
        }
        return new(Number(o,"start",start,0,60),Scalar(o["duration"]!,.01f,10),p,q,v,w,frequency,amplitude);
    }

    internal static VoiceLayer ParseVoice(JObject o)
    {
        foreach (var prop in o.Properties())
            if (prop.Name is not ("type" or "response" or "notes" or "volume" or "pitch" or "speed" or
                "pitchVariation" or "delay" or "audience" or "rangeMultiplier"))
                throw AuraValidationException.At(prop.Value,"Unknown voice field");
        if ((o["response"]==null)==(o["notes"]==null))
            throw AuraValidationException.At(o,"Choose exactly one of response or notes");
        EnumTalkType? response=null;
        VoiceNote[] notes=[];
        if (o["response"] is {} name)
        {
            if (name.Type!=JTokenType.String || !Enum.TryParse<EnumTalkType>((string?)name,out var value) ||
                !Enum.IsDefined(value) || value.ToString()!=(string?)name)
                throw AuraValidationException.At(name,"A named vanilla vocal response such as Laugh");
            response=value;
        }
        else
        {
            if (o["notes"] is not JArray { Count:>=1 and <=32 } list)
                throw AuraValidationException.ForField(o,"notes","Expected 1–32 notes");
            notes=new VoiceNote[list.Count];
            for (int i=0;i<notes.Length;i++) notes[i]=ReadNote(list[i],i==0?0:notes[i-1].End);
        }
        if (o["audience"] is {} a && (a.Type!=JTokenType.String || (string?)a is not ("nearby" or "self" or "others")))
            throw AuraValidationException.At(a,"Expected nearby, self or others");
        return new((string?)o["audience"]??"nearby",response,notes,Number(o,"volume",1,0,1),Number(o,"pitch",1,.1f,4),
            Number(o,"speed",1,.1f,4),Number(o,"pitchVariation",0,0,1),Number(o,"delay",0,0,60))
            { RangeMultiplier=Number(o,"rangeMultiplier",1,.01f,10) };
    }

    internal VoiceNote[] Sequence(int seed,float pitchModifier,float volumeModifier,float chordDelay,
        float sampleLength=float.PositiveInfinity)
    {
        var rng=new Random(seed);
        var notes=Response is {} type ? VoiceResponses.Make(type,rng,pitchModifier,chordDelay,sampleLength) :
            (VoiceNote[])Notes.Clone();
        for (int i=0;i<notes.Length;i++)
        {
            var n=notes[i];
            float gain=volumeModifier*Volume;
            float pitch=pitchModifier*Pitch*(1+(2*rng.NextSingle()-1)*Variation);
            notes[i]=new(n.Start/Speed,n.Duration/Speed,n.FromPitch*pitch,n.ToPitch*pitch,
                n.FromVolume*gain,n.ToVolume*gain,n.Frequency,n.Amplitude);
        }
        return notes;
    }
}
