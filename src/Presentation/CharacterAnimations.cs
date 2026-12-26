using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace Aura;

// Follow the displayed pose. A timer or a pending vanilla frame callback could
// survive interruption and fire on a later use of the same underlying clip.
internal sealed class AnimationCues(AnimationCue[] cues)
{
    private int iteration, next;

    internal ReadOnlySpan<AnimationCue> Advance(int cycle,float current)
    {
        if (cycle<iteration) return [];
        if (cycle>iteration) { iteration=cycle; next=0; }
        int first=next;
        while (next<cues.Length && cues[next].Frame<=current) next++;
        return cues.AsSpan(first,next-first);
    }
}

internal sealed record OwnedClip(IAnimationManager Manager,AnimationMetaData Meta)
{
    internal bool Owned => Manager.ActiveAnimationsByAnimCode.TryGetValue(Meta.Animation,out var current) &&
        ReferenceEquals(Meta,current);

    internal static AnimationMetaData Copy(AnimationMetaData source,AnimationLayer layer)
    {
        var meta=source.Clone();
        meta.AnimationSpeed*=layer.Speed;
        meta.ClientSide=true;
        // An explicit soundtrack replaces embedded sounds on this playback only.
        if (layer.Sounds.Length>0) meta.AnimationSounds=null;
        return meta;
    }

    internal void Stop()
    {
        // PlayerAnimationManager.StopAnimation also removes the other view and
        // all suffix variants, which may have since been replaced by another mod.
        if (Owned) Manager.ActiveAnimationsByAnimCode.Remove(Meta.Animation);
    }
}

internal sealed partial class StatusHud
{
    private sealed class CharacterPlayback(Entity host,AnimationLayer layer,OwnedClip body,OwnedClip? hands,int range)
    {
        internal readonly Entity Host=host;
        internal readonly AnimationLayer Layer=layer;
        internal readonly OwnedClip Body=body;
        internal readonly OwnedClip? Hands=hands;
        internal readonly AnimationCues Cues=new(layer.Sounds);
        internal readonly int Range=range;
        internal long Seen;
        internal void Stop() { Body.Stop(); Hands?.Stop(); }
    }

    private readonly List<CharacterPlayback> animations=[];
    private readonly HashSet<string> animationWarnings=new(StringComparer.Ordinal);

    private void WarnAnimation(Entity host,AnimationLayer layer,string reason)
    {
        string key=host.Code+"/"+layer.Code;
        if (animationWarnings.Add(key)) capi.Logger.Warning("[Aura] Skipping animation {0}: {1}",key,reason);
    }

    private static bool Busy(Entity host) => host is EntityAgent agent &&
        (agent.Controls?.HandUse is not (null or EnumHandInteract.None) ||
         agent.ServerControls?.HandUse is not (null or EnumHandInteract.None));

    internal static bool CompatibleClip(AnimationLayer layer,EnumEntityAnimationEndHandling end) =>
        (layer.Mode=="continuous")== (end is EnumEntityAnimationEndHandling.Repeat or EnumEntityAnimationEndHandling.Hold);

    internal static OwnedClip? StartClip(IAnimationManager manager,AnimationMetaData source,AnimationLayer layer)
    {
        if (manager.ActiveAnimationsByAnimCode.ContainsKey(source.Animation)) return null;
        var state=manager.Animator?.GetAnimationState(source.Animation);
        if (state==null || state.Running || !CompatibleClip(layer,state.Animation.OnAnimationEnd)) return null;
        var meta=OwnedClip.Copy(source,layer);
        if (manager is PlayerAnimationManager player) player.StartAnimationBase(meta);
        else manager.StartAnimation(meta);
        var clip=new OwnedClip(manager,meta);
        return clip.Owned ? clip : null;
    }

    private void RequestAnimation(Entity host,AnimationLayer layer,int range,Playback? persistent=null)
    {
        if (!host.Alive || layer.SkipWhileBusy && Busy(host)) return;
        var player=host as EntityPlayer;
        var manager=player?.TpAnimManager ?? host.AnimManager;
        if (persistent?.Gesture is {} existing && existing.Body.Manager==manager && existing.Body.Owned)
        {
            existing.Seen=frame;
            return;
        }
        var definitions=host.Properties?.Client?.AnimationsByMetaCode;
        if (manager?.Animator==null || definitions==null) return;
        if (!definitions.TryGetValue(layer.Code,out var source) ||
            manager.Animator.GetAnimationState(source.Animation) is not {} state ||
            !CompatibleClip(layer,state.Animation.OnAnimationEnd))
        {
            WarnAnimation(host,layer,"missing definition, missing clip or incompatible end behavior");
            if (persistent!=null) persistent.Next=clock+2000;
            return;
        }
        // Aliases share a clip. Keep it until the last matching layer disappears.
        if (persistent!=null)
            foreach (var active in animations)
                if (active.Host==host && active.Layer.Mode=="continuous" && active.Body.Owned &&
                    active.Body.Meta.Animation==source.Animation)
                {
                    persistent.Gesture=active;
                    active.Seen=frame;
                    return;
                }
        var body=StartClip(manager,source,layer);
        if (body==null) return;
        OwnedClip? hands=null;
        try
        {
            if (player!=null && host==capi.World.Player.Entity && player.SelfFpAnimManager is {} fp && fp!=manager)
            {
                string suffix=capi.Settings.Bool["immersiveFpMode"] ? "-ifp" : "-fp";
                var variant=definitions.GetValueOrDefault(layer.Code+suffix) ??
                    (suffix=="-fp" ? source.FpVariant : null) ?? source;
                hands=StartClip(fp,variant,layer);
            }
            var playback=new CharacterPlayback(host,layer,body,hands,range){Seen=frame};
            if (persistent!=null) persistent.Gesture=playback;
            animations.Add(playback);
        }
        catch { body.Stop(); hands?.Stop(); throw; }
    }

    private void UpdateAnimations()
    {
        for (int i=animations.Count-1;i>=0;i--)
        {
            var a=animations[i];
            try
            {
                if (a.Host.Alive && a.Host.Pos.Dimension==capi.World.Player?.Entity?.Pos.Dimension &&
                    (a.Layer.Mode!="continuous" || a.Seen==frame) && a.Body.Owned &&
                    (a.Host is EntityPlayer player ? player.TpAnimManager : a.Host.AnimManager)==a.Body.Manager)
                {
                    if (a.Layer.Sounds.Length>0 && !capi.IsGamePaused)
                    {
                        var clip=a.Hands is {} fp && a.Host.AnimManager==fp.Manager ? fp : a.Body;
                        if (!clip.Owned) { a.Stop(); animations.RemoveAt(i); continue; }
                        var pose=clip.Manager.Animator?.GetAnimationState(clip.Meta.Animation);
                        if (pose is {Active:true,Running:true} && ReferenceEquals(pose.meta,clip.Meta))
                        {
                            int cycle=pose.Animation.OnAnimationEnd==EnumEntityAnimationEndHandling.Repeat ? pose.Iterations : 0;
                            foreach (var cue in a.Cues.Advance(cycle,pose.CurrentFrame))
                            {
                                var location=Location(a.Host);
                                location.NearbyRange=a.Range;
                                PlaySound(location,cue.Sound);
                            }
                        }
                    }
                    continue;
                }
            }
            catch (Exception ex) { WarnAnimation(a.Host,a.Layer,ex.Message); }
            a.Stop();
            animations.RemoveAt(i);
        }
    }

    private void ClearAnimations(Entity? host=null)
    {
        for (int i=animations.Count-1;i>=0;i--)
            if (host==null || animations[i].Host==host)
            {
                animations[i].Stop();
                animations.RemoveAt(i);
            }
        if (host==null) animationWarnings.Clear();
    }
}
