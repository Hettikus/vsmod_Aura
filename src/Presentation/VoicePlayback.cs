using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace Aura;

// All sound handles belong to this client. The speaker's talkUtil is read-only.
internal sealed class VoicePlayback
{
    internal const int Limit=32;
    private readonly List<Phrase> phrases=[];
    private readonly HashSet<string> warned=new();
    private int playing;
    internal int Count => phrases.Count;

    private sealed class Phrase(EntityPlayer speaker,VoiceLayer layer,CastPacket packet,long now)
    {
        internal readonly EntityPlayer Speaker=speaker;
        internal readonly VoiceLayer Layer=layer;
        internal readonly long Begin=now+(long)Math.Round(layer.Delay*1000);
        internal readonly int Seed=packet.VoiceSeed;
        internal readonly int Dimension=packet.Dimension;
        internal readonly bool Periodic=packet.Periodic;
        internal readonly float Range=packet.NearbyRange*layer.RangeMultiplier;
        internal AssetLocation? Instrument;
        internal VoiceNote[]? Notes;
        internal int Next;
        internal readonly List<(VoiceNote Note,ILoadedSound Audio)> Active=[];
    }

    internal void Queue(EntityPlayer speaker,VoiceLayer layer,CastPacket packet,long now)
    {
        if (phrases.Count<Limit) phrases.Add(new(speaker,layer,packet,now));
    }

    private static void Release(ILoadedSound sound)
    {
        if (sound.IsDisposed) return;
        try { sound.Stop(); }
        finally { sound.Dispose(); }
    }

    private void Remove(int i)
    {
        var active=phrases[i].Active;
        phrases.RemoveAt(i);
        playing-=active.Count;
        foreach (var (_,audio) in active) Release(audio);
    }

    internal void Clear()
    {
        for (int i=phrases.Count-1;i>=0;i--) Remove(i);
        warned.Clear();
    }

    internal void Update(ICoreClientAPI api,long now,int volume,bool periodic)
    {
        float gain=Math.Clamp(volume,0,100)/100f;
        for (int i=phrases.Count-1;i>=0;i--)
        {
            var phrase=phrases[i];
            try
            {
                if (gain>0 && (!phrase.Periodic || periodic) &&
                    api.World.Player?.Entity?.Pos.Dimension==phrase.Dimension &&
                    phrase.Speaker.Pos.Dimension==phrase.Dimension &&
                    api.World.GetEntityById(phrase.Speaker.EntityId)==phrase.Speaker &&
                    (now<phrase.Begin || Advance(api.World,phrase,(now-phrase.Begin)/1000f,gain))) continue;
            }
            catch (Exception ex)
            {
                string key=phrase.Instrument?.ToString()??"voice";
                if (warned.Add(key)) api.Logger.Warning("[Aura] Cannot play voice {0}: {1}",key,ex.Message);
            }
            Remove(i);
        }
    }

    private bool Advance(IClientWorldAccessor world,Phrase p,float time,float gain)
    {
        var host=p.Speaker;
        if (p.Notes==null)
        {
            var voice=host.talkUtil;
            if (voice?.soundName==null || voice.IsMultiSoundVoice) return false;
            p.Instrument=voice.soundName.Clone();
            // Always read the current sample. Vanilla's cached length can predate a voice change.
            float length=float.PositiveInfinity;
            if (p.Layer.Response.HasValue && voice.AddSoundLengthChordDelay)
            {
                using var sample=world.LoadSound(new SoundParams { Location=p.Instrument.Clone(), ShouldLoop=false,
                    DisposeOnFinish=false });
                if (sample==null) return false;
                length=sample.SoundLengthSeconds;
            }
            p.Notes=p.Layer.Sequence(p.Seed,Math.Clamp(voice.pitchModifier,.1f,4),voice.volumneModifier,
                voice.chordDelayMul,length);
            Array.Sort(p.Notes,(a,b)=>a.Start.CompareTo(b.Start));
        }
        float x=(float)host.Pos.X,y=(float)(host.Pos.InternalY+host.LocalEyePos.Y),z=(float)host.Pos.Z;
        for (int i=p.Active.Count-1;i>=0;i--)
        {
            var (note,audio)=p.Active[i];
            if (time>=note.End || audio.IsDisposed || audio.HasStopped)
            {
                p.Active.RemoveAt(i);
                playing--;
                Release(audio);
                continue;
            }
            var (pitch,volume)=note.Sample(time-note.Start);
            audio.SetPosition(x,y,z);
            audio.SetPitch(pitch);
            audio.SetVolume(volume*gain);
        }
        while (p.Next<p.Notes.Length && p.Notes[p.Next].Start<=time)
        {
            var note=p.Notes[p.Next++];
            // A long frame must not replay every note that was missed.
            if (time>=note.End || playing>=Limit) continue;
            var (pitch,volume)=note.Sample(time-note.Start);
            var audio=world.LoadSound(new SoundParams {
                Location=p.Instrument!.Clone(), Position=new Vec3f(x,y,z), Range=p.Range,
                Pitch=pitch, Volume=volume*gain, ShouldLoop=p.Layer.Response==null, DisposeOnFinish=false
            });
            if (audio==null) continue;
            p.Active.Add((note,audio));
            playing++;
            audio.Start();
        }
        return p.Next<p.Notes.Length || p.Active.Count>0;
    }
}
