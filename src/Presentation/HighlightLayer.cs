using System.Globalization;
using System.IO.Enumeration;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace Aura;

internal sealed record HighlightPulse(float Interval,float Speed,float Duration)
{
    internal float Gain(double seconds,double distance)
    {
        double passed = seconds - distance / Speed;
        if (passed < 0) return 0;
        double age = passed % Interval;
        return (float)Math.Clamp((Duration-age)/Math.Min(.5,Duration),0,1);
    }
}

// One private, continuous visual. No recipient lists cross the network.
internal sealed record HighlightLayer(int Rgba,string Mode,string Occlusion,float MinRange,float MaxRange,
    float Opacity,int Thickness,float DistanceFade,int MaxTargets,HighlightPulse? Pulse,
    string[] Codes,string[] ExcludedCodes,string[] Tags,string[] ExcludedTags,string Life,
    bool IncludePlayers,bool IncludeMount,GenerationRange? Generation,string[] IgnoreBlocks,EnumBlockMaterial[] IgnoreMaterials)
    : VisualLayer("self",Rgba)
{
    internal const int Limit=64;
    internal bool InRange(double distance) => distance>=MinRange && distance<MaxRange;

    internal float Gain(long elapsedMs,double distance)
    {
        if (!InRange(distance)) return 0;
        double fade = DistanceFade>=1 ? 1 :
            Math.Min(1,(MaxRange-distance)/((MaxRange-MinRange)*(1d-DistanceFade)));
        return (float)(fade * Opacity * ((Rgba >>> 24)/255f) * (Pulse?.Gain(elapsedMs/1000d,distance) ?? 1));
    }

    internal static bool Matches(string[] patterns,string code)
    {
        foreach (var pattern in patterns)
            if (FileSystemName.MatchesSimpleExpression(pattern,code,ignoreCase:true)) return true;
        return false;
    }

    internal bool MatchesCode(string code) =>
        (Codes.Length==0 || Matches(Codes,code)) && !Matches(ExcludedCodes,code);

    internal bool Ignore(string code,EnumBlockMaterial material) =>
        IgnoreMaterials.Contains(material) || Matches(IgnoreBlocks,code);

    internal static HighlightLayer Read(JObject o)
    {
        foreach (var p in o.Properties())
            if (p.Name is not ("type" or "mode" or "occlusion" or "color" or "opacity" or "thickness" or
                "minRange" or "maxRange" or "distanceFade" or "maxTargets" or "pulse" or "codes" or
                "excludedCodes" or "tags" or "excludedTags" or "life" or "includePlayers" or "includeMount" or
                "ignoreBlocks" or "ignoreMaterials" or "minGeneration" or "maxGeneration"))
                throw AuraValidationException.At(p.Value,"A supported highlight field");
        string Choice(string key,params string[] options) => o[key]==null ? options[0] :
            o[key]!.Type==JTokenType.String && options.Contains(o[key]!.ToString()) ? o[key]!.ToString() :
            throw AuraValidationException.ForField(o,key,string.Join(", ",options));
        static float Number(JObject owner,string key,float fallback,float min,float max)
        {
            float n=owner[key]==null ? fallback : Definition.Number(owner,key);
            return n>=min && n<=max ? n : throw AuraValidationException.ForField(owner,key,$"Expected {min} to {max}");
        }
        int Count(string key,int fallback,int max) => o[key] is null or {Type:JTokenType.Integer}
            ? (int)Number(o,key,fallback,1,max) : throw AuraValidationException.ForField(o,key,"An integer");
        bool Flag(string key) => o[key]==null ? false : o[key]!.Type==JTokenType.Boolean ? (bool)o[key]! :
            throw AuraValidationException.ForField(o,key,"A boolean");
        string[] List(string key,bool materials=false)
        {
            if (o[key]==null) return [];
            if (o[key] is not JArray list || list.Any(t=>t.Type!=JTokenType.String || !(materials
                ? Enum.IsDefined(typeof(EnumBlockMaterial),t.ToString())
                : Regex.IsMatch(t.ToString(),@"\A[\w.*?-]+:[\w./*?-]+\z"))))
                throw AuraValidationException.ForField(o,key,materials ? "Block material names" : "Array of domain:code patterns");
            return list.Select(t=>t.ToString()).ToArray();
        }
        float min=Number(o,"minRange",0,0,256), max=Number(o,"maxRange",40,.01f,256);
        if (min>=max) throw AuraValidationException.ForField(o,"maxRange","Greater than minRange");
        string hex=o["color"]?.ToString() ?? "#FFB347";
        if (!Regex.IsMatch(hex,@"\A#[0-9a-fA-F]{6}([0-9a-fA-F]{2})?\z"))
            throw AuraValidationException.ForField(o,"color","#RRGGBB or #RRGGBBAA");
        int Channel(int i) => int.Parse(hex.AsSpan(i,2),NumberStyles.HexNumber,CultureInfo.InvariantCulture);
        int color=Channel(1) | Channel(3)<<8 | Channel(5)<<16 | (hex.Length==9 ? Channel(7) : 255)<<24;
        HighlightPulse? pulse=null;
        if (o["pulse"]!=null)
        {
            if (o["pulse"] is not JObject p || p.Properties().Any(v=>v.Name is not ("interval" or "speed" or "duration")))
                throw AuraValidationException.ForField(o,"pulse","A pulse with interval, speed and duration");
            pulse=new(Number(p,"interval",8,.1f,3600),Number(p,"speed",20,.1f,1000),Number(p,"duration",3,.1f,3600));
            if (pulse.Duration>pulse.Interval) throw AuraValidationException.ForField(p,"duration","At most the pulse interval");
        }
        string occlusion=Choice("occlusion","visible","vegetation","always","occluded");
        if (occlusion!="vegetation" && (o["ignoreBlocks"]!=null || o["ignoreMaterials"]!=null))
            throw AuraValidationException.ForField(o,"occlusion","vegetation when specifying ignored blocks or materials");
        return new(color,Choice("mode","outline","silhouette"),occlusion,min,max,
            Number(o,"opacity",.9f,0,1),Count("thickness",2,8),Number(o,"distanceFade",1,0,1),
            Count("maxTargets",24,Limit),pulse,List("codes"),List("excludedCodes"),
            Definition.TagsOf(o["tags"]),Definition.TagsOf(o["excludedTags"]),Choice("life","alive","dead","both"),
            Flag("includePlayers"),Flag("includeMount"),GenerationRange.Read(o),
            o["ignoreBlocks"]==null ? ["game:tallgrass-*","game:flower-*","game:crop-*"] : List("ignoreBlocks"),
            List("ignoreMaterials",true).Select(Enum.Parse<EnumBlockMaterial>).ToArray());
    }
}
