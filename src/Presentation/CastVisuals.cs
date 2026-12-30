using System.Globalization;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProtoBuf;
using Vintagestory.API.MathTools;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace Aura;

// Only presentation parameters cross the network. Never broadcast an effect specification.
[ProtoContract]
internal sealed class CastPacket
{
    [ProtoMember(1)] public string Layers { get; set; } = "";
    [ProtoMember(2)] public double X { get; set; }
    [ProtoMember(3)] public double Y { get; set; }
    [ProtoMember(4)] public double Z { get; set; }
    [ProtoMember(5)] public int Dimension { get; set; }
    [ProtoMember(6)] public float Height { get; set; }
    [ProtoMember(7)] public int NearbyRange { get; set; }
    [ProtoMember(9)] public bool Periodic { get; set; }
    [ProtoMember(8)] public long EntityId { get; set; }
    [ProtoMember(10)] public int VoiceSeed { get; set; }
}

// A mask identifies all layers a particular audience should receive. Only eight
// layers are permitted, so the server can group listeners without copying JSON.
internal sealed class CastVisuals
{
    private readonly VisualLayer[] layers;
    private readonly string[] json;
    private readonly bool needsRoll;

    internal CastVisuals(ActiveLayer scheduled)
    {
        var layer=scheduled.Visual;
        layers=[layer];
        var data=JObject.Parse(scheduled.Json);
        data.Remove("interval");
        json=[data.ToString(Formatting.None)];
        needsRoll=layer is AnimationLayer;
        VoiceMask=layer is VoiceLayer ? 1 : 0;
        Self=layer.Audience=="others" ? 0 : 1;
        MaxMultiplier=layer.Audience=="self" ? 0 : layer.RangeMultiplier;
    }
    internal readonly int VoiceMask;
    internal readonly int Self;
    internal readonly float MaxMultiplier;

    private CastVisuals(JArray source)
    {
        layers = VisualLayer.Read(source);
        json = source.Select(t => t.ToString(Formatting.None)).ToArray();
        for (int i=0;i<layers.Length;i++)
        {
            var layer = layers[i];
            if (layer is SoundLayer or AnimationLayer) needsRoll = true;
            if (layer is VoiceLayer) VoiceMask |= 1 << i;
            if (layer.Audience != "others") Self |= 1 << i;
            if (layer.Audience != "self") MaxMultiplier = Math.Max(MaxMultiplier,layer.RangeMultiplier);
        }
    }

    internal static CastVisuals? Read(JToken? token, string key = "onCast")
    {
        if (token == null) return null;
        if (token is JObject obj && obj.Count>0 && obj.Properties().All(p=>p.Name is "onCast" or "onTrigger" or "whileActive") && obj[key]==null) return null;
        if (token is not JObject data || data.Properties().Any(p=>p.Name is not ("onCast" or "onTrigger" or "whileActive")) || data[key] is not JArray layers)
            throw AuraValidationException.At(token, $"Expected presentation.{key}");
        return new(layers);
    }

    internal int ObserverMask(double distanceSquared, int baseline)
    {
        int mask = 0;
        for (int i=0;i<layers.Length;i++)
        {
            var layer = layers[i];
            float range = baseline * layer.RangeMultiplier;
            if (layer.Audience != "self" && distanceSquared <= range*range) mask |= 1 << i;
        }
        return mask;
    }

    internal System.Func<int,string> Roll(Random rng)
    {
        var resolved = json;
        if (needsRoll)
        {
            resolved = (string[])json.Clone();
            for (int i=0;i<layers.Length;i++)
                if (layers[i] is SoundLayer sound)
                    resolved[i] = sound.Roll(rng).ToString(Formatting.None);
                else if (layers[i] is AnimationLayer animation)
                    resolved[i] = animation.Roll(rng) ?? "";
        }
        return mask => "[" + string.Join(",",resolved.Where((jsonLayer,i) => jsonLayer.Length>0 && (mask & (1 << i)) != 0)) + "]";
    }

    internal static bool Trigger(string reason, EffectStatus status) => reason == "instant" ||
        (reason is "applied" or "stacked" or "refreshed" && status.Enabled && status.StackCount > 0 &&
         !status.IsPaused && !status.IsImmuneSuppressed && status.RemainingMs != 0 && !status.IsGrant);
}

internal readonly record struct SpanValue(float Min, float Max)
{
    internal float Sample(Random random) => Min == Max ? Min : Min + (Max-Min)*random.NextSingle();
}

internal abstract record VisualLayer(string Audience, int Color)
{
    internal float RangeMultiplier { get; init; } = 1;

    internal static VisualLayer[] Read(JArray layers)
    {
        if (layers.Count is < 1 or > 8) throw AuraValidationException.At(layers, "1–8 presentation layers");
        return layers.Select(t => Parse(t as JObject ?? throw AuraValidationException.At(t, "A presentation object"))).ToArray();
    }

    internal static VisualLayer Parse(JObject o)
    {
        try { return ParseCore(o); }
        catch (Exception ex) when (AuraValidationException.IsInput(ex) && ex is not AuraValidationException)
        { throw AuraValidationException.At(o, ex.Message, ex); }
    }

    private static VisualLayer ParseCore(JObject o)
    {
        var allowed = new HashSet<string> { "type", "color" };
        string Text(string key, string fallback)
        {
            allowed.Add(key);
            return o[key] == null ? fallback : o[key]!.Type == JTokenType.String ?
                (string)o[key]! : throw AuraValidationException.ForField(o, key, "A string");
        }
        string Choice(string key, params string[] choices)
        {
            string value = Text(key, choices[0]);
            return choices.Contains(value) ? value : throw AuraValidationException.ForField(o, key, string.Join(", ", choices));
        }
        float Number(string key, float fallback, float min, float max)
        {
            allowed.Add(key);
            float value = o[key] == null ? fallback : Definition.Number(o[key]);
            return value >= min && value <= max ? value : throw AuraValidationException.ForField(o, key, $"A number between {min} and {max}");
        }
        bool Flag(string key, bool fallback)
        {
            allowed.Add(key);
            return o[key] == null ? fallback : o[key]!.Type == JTokenType.Boolean ?
                (bool)o[key]! : throw AuraValidationException.ForField(o, key, "A boolean");
        }
        static SpanValue Range(JToken? value, float fallback, float min, float max)
        {
            if (value == null) return new(fallback,fallback);
            float a,b;
            if (value is JArray { Count: 2 } pair) { a = Definition.Number(pair[0]); b = Definition.Number(pair[1]); }
            else a = b = Definition.Number(value);
            if (a < min || a > b || b > max) throw AuraValidationException.At(value, $"An ordered range between {min} and {max}");
            return new(a,b);
        }

        if ((string?)o["type"]=="aura:shader") return ShaderLayer.Read(o);
        if ((string?)o["type"]=="aura:animation") return AnimationLayer.Read(o,false,null);
        if ((string?)o["type"]=="aura:voice") return VoiceLayer.ParseVoice(o);
        if (o["type"] == null) throw AuraValidationException.ForField(o, "type", "Missing presentation type");
        string type = Choice("type","aura:tint","aura:screenFlash","aura:texture","aura:vignette","aura:frost","aura:particles","aura:sound");
        bool streams = type == "aura:particles" && (string?)o["shape"] == "twinStreams";
        string hex = Text("color", streams ? "#35DDAC32" : type == "aura:frost" ? "#C6E9FF" : "#FFFFFF");
        if (!Regex.IsMatch(hex, @"\A#[0-9a-fA-F]{6}([0-9a-fA-F]{2})?\z"))
            throw AuraValidationException.ForField(o, "color", "Expected #RRGGBB or #RRGGBBAA");
        int Channel(int i) => int.Parse(hex.AsSpan(i,2),NumberStyles.HexNumber,CultureInfo.InvariantCulture);
        int color = ColorUtil.ColorFromRgba(Channel(1),Channel(3),Channel(5),hex.Length == 9 ? Channel(7) : 255);
        VisualLayer result;
        if (type == "aura:sound")
        {
            allowed.Remove("color");
            allowed.UnionWith(["sound","pitch","volume"]);
            if (o["sound"] == null) throw AuraValidationException.ForField(o, "sound", "A sound path or list of paths");
            string[] paths = SoundLayer.Paths(o["sound"]);
            result = new SoundLayer(Choice("audience","nearby","self","others"),paths,
                Range(o["volume"],1,0,1),Range(o["pitch"],1,.1f,4),
                Choice("position","center","feet","head"),Number("delay",0,0,60));
        }
        else if (type == "aura:particles")
        {
            allowed.UnionWith(["velocity","offset","quantity","radius","size","lifetime"]);
            AxisRanges Axes(string key, float limit)
            {
                if (o[key] == null) return default;
                if (o[key] is not JObject axes || axes.Properties().Any(p => p.Name is not ("x" or "y" or "z")))
                    throw new ArgumentException($"Expected {key} with x, y or z");
                SpanValue Axis(string name) => Range(axes[name],0,-limit,limit);
                return new(Axis("x"),Axis("y"),Axis("z"));
            }
            if (o["quantity"] is JArray ends ? ends.Any(v => v.Type != JTokenType.Integer) :
                o["quantity"] is { Type: not JTokenType.Integer })
                throw AuraValidationException.ForField(o, "quantity", "Expected an integer quantity or integer pair");
            if (o["glow"] is { Type: not JTokenType.Integer }) throw AuraValidationException.ForField(o, "glow", "Expected integer glow");
            string shape = Choice("shape","burst","point","box","sphere","ring","implosion","spiral","twinStreams","plane");
            ParticlePlane? plane = null;
            if (shape == "plane")
            {
                allowed.UnionWith(["direction","normal","speed"]);
                string attachment = Choice("attachment","recipient","cast");
                string? point = o["attachmentPoint"] == null ? null : Text("attachmentPoint","");
                if (point != null && (string.IsNullOrWhiteSpace(point) || point.Length > 128 ||
                    attachment == "cast" || o["position"] != null))
                    throw new ArgumentException("Expected a recipient attachment point instead of position");
                plane = ParticlePlane.Read(o,Number("width",1,.01f,64),Number("height",1,.01f,64),
                    Number("duration",1,0,60),Range(o["speed"],1,0,20),attachment=="cast",point);
            }
            var particles = new ParticleLayer(Choice("audience","nearby","self","others"),color,
                Choice("model","quad","cube"),shape,
                Choice("position","center","feet","head","body","ground"),Range(o["quantity"],20,1,128),
                Range(o["radius"],shape == "burst" ? 0 : .45f,0,8), plane == null ? Number("speed",1,0,20) : 0,
                Range(o["size"],.3f,.01f,8),Range(o["lifetime"],.7f,.01f,10),
                Axes("velocity",20),Axes("offset",8),
                Number("gravity",0,-10,10),Flag("fadeOut",true),Flag("terrainCollision",false),
                (int)Number("glow",0,0,255), Number("windInfluence",0,0,1), Number("sizeChange",0,-10,10)) { Plane=plane };
            if (plane != null) allowed.Remove("radius");
            // Static translocator warm-up. Explicit provider values override the preset.
            result = shape != "twinStreams" ? particles : particles with
            {
                StreamDuration = Number("duration",4.4f,.05f,30),
                AngularSpeed = Number("angularSpeed",5,-40,40),
                Position = o["position"] == null ? "feet" : particles.Position,
                Offset = o["offset"] == null ? new(default,new(1.9f,2.1f),default) : particles.Offset,
                Velocity = o["velocity"] == null ? new(default,new(-1.5f,-1),default) : particles.Velocity,
                Radius = o["radius"] == null ? new(.35f,.35f) : particles.Radius,
                Quantity = o["quantity"] == null ? new(3,3) : particles.Quantity,
                Size = o["size"] == null ? new(.1f,.2f) : particles.Size,
                Lifetime = o["lifetime"] == null ? new(.035f,.535f) : particles.Lifetime,
                Speed = o["speed"] == null ? .175f : particles.Speed,
                Fade = o["fadeOut"] != null && particles.Fade
            };
        }
        else
        {
            string? texture = null;
            string fit = "stretch";
            if (type == "aura:texture")
            {
                texture = Text("texture","");
                if (texture.Length > 256 || !Regex.IsMatch(texture, @"\A[a-z0-9_.-]+:textures/(?:[a-z0-9_-]+/)*[a-z0-9_.-]+\.png\z") || texture.Contains(".."))
                    throw AuraValidationException.ForField(o, "texture", "Expected domain:textures/path.png");
                fit = Choice("fit","cover","contain","stretch");
            }
            float fadeIn = Number("fadeIn",type == "aura:screenFlash" ? 0 : .15f,0,10);
            float hold = Number("hold",.15f,0,10);
            float fadeOut = Number("fadeOut",.6f,0,10);
            if (fadeIn+hold+fadeOut <= 0) throw new ArgumentException("Empty visual duration");
            result = new ScreenLayer(type,color,Number("opacity",.35f,0,1),fadeIn,hold,fadeOut,texture,fit);
        }
        if (result is ParticleLayer or SoundLayer)
            result = result with { RangeMultiplier = Number("rangeMultiplier",1,.01f,10) };
        foreach (var p in o.Properties())
            if (!allowed.Contains(p.Name)) throw AuraValidationException.At(p.Value, "A field supported by this layer");
        return result;
    }
}

internal readonly record struct AxisRanges(SpanValue X, SpanValue Y, SpanValue Z);

internal sealed record ParticleLayer(string Target,int Rgba,string Model,string Shape,string Position,SpanValue Quantity,
    SpanValue Radius,float Speed,SpanValue Size,SpanValue Lifetime,AxisRanges Velocity,AxisRanges Offset,
    float Gravity,bool Fade,bool Collision,int Glow,float Wind,float SizeChange) : VisualLayer(Target,Rgba)
{
    internal ParticlePlane? Plane { get; init; }
    internal float StreamDuration { get; init; }
    internal float AngularSpeed { get; init; }
    internal int Count(Random rng, int budget) =>
        Math.Min(budget,rng.Next((int)Quantity.Min,(int)Quantity.Max+1));
}

internal sealed record ScreenLayer(string Kind,int Rgba,float Opacity,float FadeIn,float Hold,float FadeOut,
    string? Texture,string Fit) : VisualLayer("self",Rgba)
{
    internal float Duration => FadeIn + Hold + FadeOut;
    internal float Alpha(float t) => Opacity * (t >= Duration ? 0 : t < FadeIn ? t / FadeIn :
        t < FadeIn + Hold || FadeOut == 0 ? 1 : (Duration-t)/FadeOut);
}

public sealed partial class AuraSystem
{
    private void SendCast(EffectChange change, CastVisuals visuals)
    {
        if (hudChannel == null || disposed || (change.Reason != "triggered" && !CastVisuals.Trigger(change.Reason,change.Status))) return;
        SendPresentation(change.Host,visuals,false);
    }

    private void SendPresentation(Vintagestory.API.Common.Entities.Entity host, CastVisuals visuals, bool periodic)
    {
        if (hudChannel==null || disposed) return;
        var pos = host.Pos;
        var roll = visuals.Roll(Random.Shared);
        int omit=host is EntityPlayer ? 0 : visuals.VoiceMask;
        if (periodic && omit!=0) return;
        int seed=visuals.VoiceMask!=0 && omit==0 ? Random.Shared.Next(1,int.MaxValue) : 0;
        if (periodic && roll(1)=="[]") return;
        int baseline = nearbyRange;
        CastPacket Packet(int mask) => new() { Layers=roll(mask & ~omit), VoiceSeed=(mask & visuals.VoiceMask)!=0 ? seed : 0,
            Periodic=periodic, X=pos.X, Y=pos.InternalY, Z=pos.Z,
            Dimension=pos.Dimension, Height=host.SelectionBox?.YSize ?? 1, NearbyRange=baseline, EntityId=host.EntityId };
        if (visuals.Self != 0 && host is EntityPlayer { Player: IServerPlayer player })
        {
            var packet=Packet(visuals.Self);
            if (packet.Layers!="[]") hudChannel.SendPacket(packet,player);
        }
        float range = baseline * visuals.MaxMultiplier;
        if (range == 0) return;
        var center = pos.XYZ;
        var observers = server.World.GetPlayersAround(center,range,range,
            p => p.Entity != host && p.Entity?.Pos.Dimension == pos.Dimension);
        foreach (var group in observers.OfType<IServerPlayer>().GroupBy(
                     p => visuals.ObserverMask(p.Entity.Pos.SquareDistanceTo(center),baseline)))
            if (group.Key != 0)
            {
                var packet=Packet(group.Key);
                if (packet.Layers!="[]") hudChannel.SendPacket(packet,group.ToArray());
            }
    }
}
