using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace Aura;

internal sealed partial class StatusHud
{
    private void ContinuousSound(Candidate c,Playback state,SoundLayer sound)
    {
        if (clock<state.AudioUpdate) return;
        var packet=Location(c.Key.Host);
        if (c.Layer.Interval>0)
        {
            var random=Random.Shared;
            float gain=sound.Volume.Sample(random),pitch=sound.Pitch.Sample(random);
            PlaySound(packet,sound with { Variants=[sound.Variants[random.Next(sound.Variants.Length)]],
                Pitch=new(pitch,pitch),Volume=new(gain,gain) });
            return;
        }
        state.AudioUpdate=clock+100;
        float x=(float)packet.X,y=(float)sound.Y(packet),z=(float)packet.Z;
        if (state.Loop==null)
        {
            var rng=Random.Shared;
            string path=sound.Variants[rng.Next(sound.Variants.Length)];
            if (!capi.Assets.Exists(new AssetLocation(path+".ogg")))
            {
                if (soundWarnings.Add(path)) capi.Logger.Warning("[Aura] Missing active sound {0}.ogg",path);
                state.Next=long.MaxValue;
                return;
            }
            state.Volume=sound.Volume.Sample(rng);
            state.Loop=capi.World.LoadSound(new SoundParams(new AssetLocation(path+".ogg")) {
                ShouldLoop=true,DisposeOnFinish=false,Position=new Vec3f(x,y,z),Pitch=sound.Pitch.Sample(rng),
                Range=nearby*sound.RangeMultiplier,Volume=state.Volume*Math.Clamp(config.SoundVolume,0,100)/100f });
            if (state.Loop==null) { state.Next=long.MaxValue; return; }
            state.Loop.Start();
        }
        else
        {
            state.Loop.SetPosition(x,y,z);
            state.Loop.SetVolume(state.Volume*Math.Clamp(config.SoundVolume,0,100)/100f);
        }
    }
}
