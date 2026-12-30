using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;

namespace Aura;

internal sealed record SoundLayer(string Target, string[] Variants, SpanValue Volume, SpanValue Pitch,
    string Position, float Delay) : VisualLayer(Target,0)
{
    internal static string[] Paths(JToken? value)
    {
        static string PathOf(JToken? token)
        {
            if (token?.Type != JTokenType.String || token.ToString() is not {Length: <= 256} path ||
                !Regex.IsMatch(path, @"\A[a-z0-9_.-]+:sounds/(?:[a-z0-9_.-]+/)*[a-z0-9_-]+\z") ||
                path.Contains(".."))
                throw token == null ? new ArgumentException("Missing sound path") : AuraValidationException.At(token, "domain:sounds/path without a file extension");
            return path;
        }
        if (value is not JArray list) return [PathOf(value)];
        if (list.Count == 0) throw AuraValidationException.At(list, "At least one sound");
        return list.Select(PathOf).ToArray();
    }

    // One choice per cast. Neither clients nor audience groups re-roll it.
    internal JObject Roll(Random rng) => new()
    {
        ["type"]="aura:sound", ["sound"]=Variants[rng.Next(Variants.Length)], ["volume"]=Volume.Sample(rng),
        ["pitch"]=Pitch.Sample(rng), ["position"]=Position, ["delay"]=Delay, ["audience"]=Audience,
        ["rangeMultiplier"]=RangeMultiplier
    };

    internal float Gain(int percent) => Volume.Min * (Math.Clamp(percent,0,100)/100f);
    internal double Y(CastPacket packet) => packet.Y + packet.Height * (Position switch
    {
        "feet" => 0, "head" => .9, _ => .5
    });
}

internal sealed partial class StatusHud
{
    private readonly HashSet<long> delayedSounds = new();
    private readonly HashSet<string> soundWarnings = new(StringComparer.Ordinal);
    private readonly VoicePlayback voices = new();

    private void ClearSounds()
    {
        voices.Clear();
        foreach (long id in delayedSounds) capi.Event.UnregisterCallback(id);
        delayedSounds.Clear();
        soundWarnings.Clear();
    }

    private void QueueSound(CastPacket packet, SoundLayer sound)
    {
        if (sound.Gain(config.SoundVolume) <= 0) return;
        if (sound.Delay == 0) { PlaySound(packet,sound); return; }
        long id = 0;
        id = capi.Event.RegisterCallback(_ => {
            if (delayedSounds.Remove(id)) PlaySound(packet,sound);
        }, Math.Max(1,(int)Math.Round(sound.Delay*1000)));
        delayedSounds.Add(id);
    }

    private void PlaySound(CastPacket packet, SoundLayer sound)
    {
        float gain = sound.Gain(config.SoundVolume);
        if (disposed || gain <= 0 || capi.World.Player?.Entity?.Pos.Dimension != packet.Dimension) return;
        string path = sound.Variants[0];
        try
        {
            if (!capi.Assets.Exists(new AssetLocation(path+".ogg")))
            {
                if (soundWarnings.Add(path)) capi.Logger.Warning("[Aura] Missing cast sound {0}.ogg",path);
                return;
            }
            capi.World.PlaySoundAt(new AssetLocation(path),packet.X,sound.Y(packet),packet.Z,null,
                sound.Pitch.Min,packet.NearbyRange*sound.RangeMultiplier,gain);
        }
        catch (Exception ex)
        {
            if (soundWarnings.Add(path)) capi.Logger.Warning("[Aura] Cannot play cast sound {0}: {1}",path,ex.Message);
        }
    }
}
