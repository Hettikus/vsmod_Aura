using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common.Entities;

namespace Aura;

internal sealed record ActiveLayer(VisualLayer Visual, int Interval, ToolEmitter? Tool, string Json)
{
    internal bool Block { get; init; }
    internal const string Key = "aura:activeVisuals";

    internal static ActiveLayer[] Read(JToken? value,bool block = false)
    {
        if (value == null) return [];
        if (value is not JArray {Count: >=1 and <=8} list) throw AuraValidationException.At(value, "1–8 active layers");
        return list.Select(t=>ReadOne(t,block)).ToArray();
    }

    internal static ActiveLayer ReadOne(JToken token) => ReadOne(token,false);

    private static ActiveLayer ReadOne(JToken token,bool block)
    {
        try { return Parse(token,block); }
        catch (AuraValidationException ex) { throw ex.Context(prefix: token.Path); }
        catch (Exception ex) when (AuraValidationException.IsInput(ex))
        { throw AuraValidationException.At(token, ex.Message, ex); }
    }

    private static ActiveLayer Parse(JToken token,bool blockHost)
    {
        if (token.DeepClone() is not JObject o) throw new ArgumentException("Expected an active layer");
        if (o["type"]?.Type==JTokenType.String && (string?)o["type"] is {} code && ProviderLayer.Valid(code))
            return new(ProviderLayer.ParseCustom(o,code,blockHost),0,null,token.ToString(Formatting.None)) { Block=blockHost };
        if ((string?)o["type"]=="aura:highlightEntities")
            return new(HighlightLayer.Read(o),0,null,token.ToString(Formatting.None));
        if ((string?)o["type"] is "aura:itemAppearance" or "aura:blockAppearance")
            return new(ItemAppearance.ReadLayer(o),0,null,token.ToString(Formatting.None))
                { Block = (string?)o["type"] == "aura:blockAppearance" };
        ToolEmitter? tool = null;
        bool block = (string?)o["attachment"] == "block";
        if (block || (string?)o["attachment"] == "item")
        {
            tool = ToolEmitter.Read(o);
            o.Remove("attachment");
            if ((string?)o["type"]!="aura:particles" || o["position"]!=null || o["attachmentPoint"]!=null ||
                (string?)o["shape"] is not (null or "point"))
                throw new ArgumentException("Shape anchors use point particles");
            o["shape"]="point";
        }
        var interval = o["interval"] == null ? (float?)null : Definition.Number(o["interval"]);
        o.Remove("interval");
        if (interval is <.05f or >60 || o["duration"]!=null || o["hold"]!=null || o["fadeOut"]!=null && (string?)o["type"]!="aura:particles" ||
            o["delay"]!=null || (string?)o["attachment"]=="cast")
            throw new ArgumentException("Invalid continuous timing or attachment");
        var visual = (string?)o["type"]=="aura:animation" ? AnimationLayer.Read(o,true,interval) : VisualLayer.Parse(o);
        if (visual is VoiceLayer && !interval.HasValue)
            throw AuraValidationException.ForField(o,"interval","Scheduled voice needs an interval");
        if (visual is ScreenLayer or ShaderLayer && interval.HasValue) throw new ArgumentException("Continuous screens have no interval");
        float seconds = interval ?? (visual is ParticleLayer p ? p.Shape=="twinStreams" ? .05f : .25f : 0);
        if (block && o["radius"] != null) throw new ArgumentException("Block particles use the anchor distribution");
        if (block && visual.Audience != "nearby") throw new ArgumentException("Block particles require nearby audience");
        return new(visual,(int)Math.Round(seconds*1000),tool,token.ToString(Formatting.None)) { Block = block };
    }

    internal static IEnumerable<string> Visible(Effect e,bool self)
    {
        if (e.PausedAt!=null) yield break;
        var layers=e.Definition.Spec.Continuous;
        for (int i=0;i<layers.Length;i++)
        {
            var layer=layers[i];
            if (layer.Visual.Audience==(self ? "others" : "self")) continue;
            if (layer.Visual is AnimationLayer or VoiceLayer)
            {
                if (e.Presentation?.Loops.TryGetValue(i,out string? json)==true) yield return json;
            }
            else if (layer.Visual is ProviderLayer) yield return ProviderLayer.Encode(e,i,layer.Json);
            else yield return layer.Json;
        }
    }

    internal static void Publish(Entity host, IEnumerable<Effect> effects)
    {
        var attrs = host.WatchedAttributes;
        if (attrs == null) return;
        List<string>? layers = null;
        foreach (var e in effects)
            if (e.Definition.Spec.Continuous.Length>0)
                foreach (var jsonLayer in Visible(e,false)) (layers ??= []).Add(jsonLayer);
        var previous = attrs.GetString(Key);
        if (layers == null)
        {
            // Removing a watched attribute marks the entire tree dirty in VS.
            if (previous is null or "[]") return;
            attrs.SetString(Key,"[]");
        }
        else
        {
            string json = "["+string.Join(",",layers)+"]";
            if (json == previous) return;
            attrs.SetString(Key,json);
        }
    }
}

internal sealed record ToolEmitter(string Anchor,string Distribution,string? Face,bool World,string Motion,float Speed)
{
    internal static ToolEmitter Read(JObject o)
    {
        string? Take(string key)
        {
            if (o[key] == null) return null;
            if (o[key]!.Type != JTokenType.String) throw new ArgumentException("Invalid "+key);
            string s = o[key]!.ToString();
            o.Remove(key);
            return s;
        }
        var anchor=Take("anchor");
        var mode=Take("distribution") ?? "center";
        var face=Take("face");
        var space=Take("faceSpace") ?? "local";
        var motion=Take("velocitySpace") ?? "world";
        float speed=o["speed"]==null ? 0 : Definition.Number(o["speed"]);
        o.Remove("speed");
        if (string.IsNullOrWhiteSpace(anchor) || anchor.Length>128 || mode is not ("center" or "volume" or "surface" or "face") ||
            face is not (null or "up" or "down" or "east" or "west" or "north" or "south") ||
            mode=="face" && face==null || face!=null && mode is not ("face" or "surface") ||
            space is not ("local" or "world") || motion is not ("world" or "local" or "normal") ||
            speed is <0 or >20 || speed!=0 && motion!="normal" || motion=="normal" && mode is not ("surface" or "face"))
            throw new ArgumentException("Invalid tool emitter");
        return new(anchor,mode,face,space=="world",motion,speed);
    }
}
