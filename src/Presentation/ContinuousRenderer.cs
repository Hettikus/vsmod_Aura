using System.Numerics;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace Aura;

internal sealed partial class StatusHud
{
    private readonly ToolMaps tools=new();
    private readonly PresentationSessions sessions;
    private long PresentationNow => worldOffset + clock;
    private Entity? personalHost;
    internal void NotifyPresentation(object host) => sessions.Notify(host,PresentationNow);
    private void RefreshProviderEntities()
    {
        if (disposed || !config.EnableContinuousEffects || !worldRenderer.Ready || generation<0) return;
        var local = capi.World.Player?.Entity;
        if (local == null) return;
        if (personalHost != null && personalHost != local) sessions.Forget(personalHost,PresentationNow);
        personalHost = local;
        SyncProviderEntity(local,personal);
        foreach (var (host,layers) in publicLayers)
            if (host != local) SyncProviderEntity(host,layers);
    }

    private void SyncProviderEntity(Entity host,ActiveLayer[] layers)
    {
        if (disposed || !config.EnableContinuousEffects || !worldRenderer.Ready || generation<0) return;
        sessions.Sync(host,Providers(),PresentationNow,nearby);
        IEnumerable<PresentationSessions.Layer> Providers()
        {
            foreach (var layer in layers)
                if (layer.Visual is ProviderLayer { Identity:{} id } custom)
                    yield return new(id,custom,layer.Json);
        }
    }
    private readonly Dictionary<Entity,Action> watchers=new();
    private readonly Dictionary<Entity,ActiveLayer[]> publicLayers=new();
    private ActiveLayer[] personal=[];
    private long worldOffset, generation=-1;
    private int nearby=50;
    private ContinuousBudget continuousBudget=new();
    private readonly record struct Pose(ItemStack Stack,Matrix4x4 Matrix,float[]? Hand,float[]? Normal,ItemSlot? HiddenSlot=null);
    private readonly Dictionary<(Entity Host,ItemStack Stack),Pose> held=new();
    private readonly record struct Source(Entity Host,ItemStack? Stack,string Json,int Index,BlockParticle? Block=null);
    private readonly record struct Candidate(Source Key,ActiveLayer Layer,double Distance,Pose Pose,int Lod);
    private readonly List<Candidate> candidates=[];
    private readonly Dictionary<Source,Playback> playing=new();
    private readonly List<Source> expired=[];
    private long frame;

    private sealed class Playback(long start)
    {
        internal readonly long Start=start;
        internal long Next,Seen,AudioUpdate;
        internal CharacterPlayback? Gesture;
        internal ILoadedSound? Loop;
        internal float Volume;
        internal void Stop()
        {
            Loop?.Stop();
            Loop?.Dispose();
            Loop=null;
        }
    }

    private void WatchVisuals()
    {
        capi.Event.OnEntityLoaded+=Observe;
        capi.Event.OnEntitySpawn+=Observe;
        capi.Event.OnEntityDespawn+=Forget;
    }

    private void UnwatchVisuals()
    {
        capi.Event.OnEntityLoaded-=Observe;
        capi.Event.OnEntitySpawn-=Observe;
        capi.Event.OnEntityDespawn-=Forget;
    }

    private void Observe(Entity host)
    {
        if (watchers.ContainsKey(host)) return;
        void Read()
        {
            publicLayers.Remove(host);
            if (host.WatchedAttributes.GetString(ActiveLayer.Key) is string json && json!="[]")
            {
                try { publicLayers[host]=JArray.Parse(json).Select(ProviderLayer.Decode).ToArray(); }
                catch (Exception ex) { capi.Logger.Warning("[Aura] Invalid public presentation: {0}",ex.Message); }
            }
            if (host != capi.World.Player?.Entity)
                SyncProviderEntity(host,publicLayers.GetValueOrDefault(host) ?? []);
        }
        watchers.Add(host,Read);
        host.WatchedAttributes.RegisterModifiedListener(ActiveLayer.Key,Read);
        Read();
    }

    private void Forget(Entity host,EntityDespawnData reason)
    {
        sessions.Forget(host,PresentationNow);
        if (host==personalHost) { personalHost=null; personal=[]; }
        ClearAnimations(host);
        if (watchers.Remove(host,out var read)) host.WatchedAttributes.UnregisterListener(read);
        publicLayers.Remove(host);
    }

    private void SetActive(HudSnapshot snapshot)
    {
        worldOffset=snapshot.WorldMs-clock;
        bool changedGeneration = generation != snapshot.Generation;
        generation=snapshot.Generation;
        nearby=Math.Clamp(snapshot.NearbyRange,1,256);
        try { personal=(snapshot.Active ?? []).Select(json=>ProviderLayer.Decode(JObject.Parse(json))).ToArray(); }
        catch (Exception ex) { personal=[]; capi.Logger.Warning("[Aura] Invalid private presentation: {0}",ex.Message); }
        if (changedGeneration || personalHost != capi.World.Player?.Entity)
        {
            RefreshProviderEntities();
            if (changedGeneration) RefreshBlocks();
        }
        else if (personalHost != null) SyncProviderEntity(personalHost,personal);
        shaderTimeline.SetActive(personal,clock);
        highlights.SetActive(personal,clock,snapshot.SpawnGroups);
    }

    private void ClearActive()
    {
        sessions.Clear(PresentationNow);
        personalHost=null;
        ClearAnimations();
        foreach (var host in watchers.Keys.ToArray()) Forget(host,null!);
        foreach (var state in playing.Values) state.Stop();
        playing.Clear();
        activeScreens.Clear();
        held.Clear();
        personal=[];
        candidates.Clear();
        expired.Clear();
        tools.Clear();
        ClearBlocks();
        continuousBudget=new();
        generation=-1;
    }

    internal void Held(EntityAgent host,ItemStack stack,Matrixf matrix,EntityShapeRenderer renderer)
    {
        if (disposed || generation<0 || !worldRenderer.Ready) return;
        held[(host,stack)]=new(stack,ToolAnchor.Matrix(matrix.Values),renderer.pMatrixHandFov,renderer.pMatrixNormalFov);
    }

    // Vanilla updates ModelMat but skips RenderHeldItem when the first-person HUD is hidden.
    // Prefer a real render pose (including immersive first person) whenever one was captured.
    private void HiddenHand(EntityPlayer local,ItemSlot? slot)
    {
        if (slot==null || slot is ItemSlotSkill || slot.Itemstack is not {Item:not null} stack ||
            stack.Attributes?.HasAttribute(EffectStorage.Key)!=true) return;
        held.TryAdd((local,stack),new(stack,default,null,null,slot));
    }

    internal static Matrix4x4 HandMatrix(float[] model,AttachmentPointAndPose pose,ModelTransform transform)
    {
        var ap=pose.AttachPoint;
        var t=transform.EnsureDefaultValues();
        var origin=t.Origin;
        var scale=t.ScaleXYZ;
        var m=new Matrixf().Set(model).Mul(pose.AnimModelMatrix)
            .Translate(origin.X,origin.Y,origin.Z).Scale(scale.X,scale.Y,scale.Z)
            .Translate(ap.PosX/16+t.Translation.X,ap.PosY/16+t.Translation.Y,ap.PosZ/16+t.Translation.Z)
            .Rotate((float)(ap.RotationX+t.Rotation.X)*GameMath.DEG2RAD,
                    (float)(ap.RotationY+t.Rotation.Y)*GameMath.DEG2RAD,
                    (float)(ap.RotationZ+t.Rotation.Z)*GameMath.DEG2RAD)
            .Translate(-origin.X,-origin.Y,-origin.Z);
        return ToolAnchor.Matrix(m.Values);
    }

    private void AddCandidate(Entity host,ActiveLayer layer,int index,Pose pose=default)
    {
        if (layer.Visual is ProviderLayer) return;
        var local=capi.World.Player.Entity;
        if (host.Pos.Dimension!=local.Pos.Dimension) return;
        bool self=host==local;
        var visual=layer.Visual;
        if (self && visual.Audience=="others" || !self && visual.Audience=="self") return;
        double d=self ? 0 : host.Pos.SquareDistanceTo(local.Pos.XYZ);
        float range=nearby*visual.RangeMultiplier;
        if (d>range*range) return;
        int lod=1;
        if (visual is ParticleLayer)
        {
            lod=ContinuousBudget.Lod(d,config.ParticleLodStart);
            if (lod==0 || config.ContinuousParticleBudget==0) return;
        }
        candidates.Add(new(new(host,pose.Stack,layer.Json,index),layer,self?-1:d,pose,lod));
    }

    private void Gather(Entity local)
    {
        for (int i=0;i<personal.Length;i++)
            if (personal[i].Visual is not (ShaderLayer or HighlightLayer)) AddCandidate(local,personal[i],i);
        foreach (var (host,layers) in publicLayers)
            if (host!=local)
                for (int i=0;i<layers.Length;i++) AddCandidate(host,layers[i],i);
        if (config.ContinuousParticleBudget>0 && capi.HideGuis && capi.Render.CameraType==EnumCameraMode.FirstPerson &&
            local is EntityPlayer { Alive:true } player && player.AnimManager?.ActiveAnimationsByAnimCode.ContainsKey("lie")!=true &&
            player.Player?.WorldData?.CurrentGameMode!=EnumGameMode.Spectator)
        {
            HiddenHand(player,player.RightHandItemSlot);
            HiddenHand(player,player.LeftHandItemSlot);
        }
        foreach (var (key,pose) in held)
        {
            int index=0;
            var snapshot=ItemModifiers.ReadStack(pose.Stack,worldOffset+clock,generation);
            foreach (var def in snapshot.Visuals)
                if (snapshot.Passes(def.Conditions))
                    foreach (var layer in def.Spec.Continuous)
                        if (layer.Tool!=null) AddCandidate(key.Host,layer,index++,pose);
        }
        if (config.ContinuousParticleBudget > 0 && !capi.IsGamePaused) GatherBlocks(local);
        candidates.Sort(static (a,b)=>a.Distance.CompareTo(b.Distance));
    }

    private readonly List<(ScreenLayer Screen,float Opacity,Playback State)> activeScreens=[];

    private void DrawContinuousScreens()
    {
        foreach (var (screen,opacity,state) in activeScreens)
        {
            try { DrawScreen(screen,opacity); }
            catch (Exception ex)
            {
                state.Next=long.MaxValue;
                capi.Logger.Warning("[Aura] Skipping continuous screen: {0}",ex.Message);
            }
        }
    }

    private void UpdateContinuous()
    {
        activeScreens.Clear();
        frame++;
        candidates.Clear();
        if (config.EnableContinuousEffects && capi.World.Player?.Entity is {} local) Gather(local);
        held.Clear();
        int screens=0,emitters=0,sounds=0;
        foreach (var c in candidates)
        {
            var v=c.Layer.Visual;
            if (v is ScreenLayer && (!config.ShowScreenEffects || ++screens>12) ||
                v is ParticleLayer && ++emitters>32 ||
                v is SoundLayer && (config.SoundVolume<=0 || ++sounds>8)) continue;
            var state = c.Key.Block?.State;
            if (state == null && !playing.TryGetValue(c.Key,out state)) playing.Add(c.Key,state=new(clock));
            state.Seen=frame;
            if (clock<state.Next) continue;
            try
            {
                if (v is ScreenLayer screen)
                {
                    float fade=screen.FadeIn==0 ? 1 : Math.Min(1,(clock-state.Start)/(1000*screen.FadeIn));
                    activeScreens.Add((screen,fade*screen.Opacity,state));
                    continue;
                }
                if (v is AnimationLayer animation)
                {
                    RequestAnimation(c.Key.Host,animation,nearby,state);
                    continue;
                }
                if (capi.IsGamePaused) continue;
                state.Next=clock+c.Layer.Interval*c.Lod;
                if (v is SoundLayer sound) ContinuousSound(c,state,sound);
                if (v is ParticleLayer p) ContinuousParticles(c,state,p);
            }
            catch (Exception ex)
            {
                state.Next=long.MaxValue;
                state.Stop();
                capi.Logger.Warning("[Aura] Skipping continuous layer: {0}",ex.Message);
            }
        }
        UpdateAnimations();
        expired.Clear();
        foreach (var (key,state) in playing)
            if (state.Seen!=frame) { state.Stop(); expired.Add(key); }
        foreach (var key in expired) playing.Remove(key);
    }

    private CastPacket Location(Entity host) => new() { EntityId=host.EntityId,Dimension=host.Pos.Dimension,
        X=host.Pos.X,Y=host.Pos.InternalY,Z=host.Pos.Z,Height=host.SelectionBox?.YSize??1,NearbyRange=nearby };

    private void ContinuousParticles(Candidate c,Playback state,ParticleLayer p)
    {
        int left=continuousBudget.Available(clock,config.ContinuousParticleBudget);
        if (left==0) return;
        var rng=Random.Shared;
        int count=p.Count(rng,left);
        if (c.Key.Block is {} block)
            count=EmitAnchor(block.Anchor,block.Layer.Tool!,block.Model,Matrix4x4.Identity,block.Origin,p,count,rng);
        else if (c.Layer.Tool is {} tool) count=EmitTool(c.Pose,tool,p,count,rng);
        else
        {
            var packet=Location(c.Key.Host);
            if (p.Plane!=null)
            {
                var plane=new PlaneEmission(packet,p,clock,rng);
                int budget=left;
                plane.Advance(clock+p.Plane.DurationMs,rng,ref budget,PlaneOrigin,EmitStream);
                count=left-budget;
            }
            else if (p.Shape=="twinStreams")
            {
                int budget=left;
                new TwinStream(packet,p with {StreamDuration=float.MaxValue},state.Start).Advance(clock,rng,ref budget,EmitStream);
                count=left-budget;
            }
            else foreach (var particle in Burst(packet,p,count,rng)) EmitStream(particle);
        }
        continuousBudget.Charge(clock,count,p.Lifetime.Max);
    }

    private int EmitTool(Pose pose,ToolEmitter tool,ParticleLayer p,int count,Random rng)
    {
        if (tools.Find(pose.Stack.Item,tool.Anchor) is not {} anchor) return 0;
        var local=capi.World.Player.Entity;
        if (pose.HiddenSlot is {} slot)
        {
            // Resolve the animation only when a batch is due. No draw call or visibility change.
            bool right=slot==local.RightHandItemSlot;
            var hand=local.AnimManager?.Animator?.GetAttachmentPointPose(right ? "RightHand" : "LeftHand");
            if (hand?.AttachPoint==null || local.Properties.Client.Renderer is not EntityShapeRenderer renderer) return 0;
            var target=right ? EnumItemRenderTarget.HandTp : EnumItemRenderTarget.HandTpOff;
            var transform=capi.Render.GetItemStackRenderInfo(slot,target,0)?.Transform;
            if (transform==null) return 0;
            pose=pose with { Matrix=HandMatrix(renderer.ModelMat,hand,transform) };
        }
        var camera=local.CameraPos;
        var correction=Matrix4x4.Identity;
        if (pose.Hand!=null && pose.Normal!=null)
        {
            var view=ToolAnchor.Matrix(capi.Render.CameraMatrixOriginf);
            if (Matrix4x4.Invert(view*ToolAnchor.Matrix(pose.Normal),out var inverse))
                correction=view*ToolAnchor.Matrix(pose.Hand)*inverse;
        }
        return EmitAnchor(anchor,tool,pose.Matrix,correction,camera,p,count,rng);
    }

    private int EmitAnchor(ToolAnchor anchor,ToolEmitter tool,Matrix4x4 model,Matrix4x4 correction,
        Vec3d originBase,ParticleLayer p,int count,Random rng)
    {
        var weights=anchor.Prepare(tool,model);
        for (int i=0;i<count;i++)
        {
            if (!anchor.Sample(tool,weights,model,rng,out var pos,out var normal)) return i;
            pos=Vector3.Transform(pos,correction);
            var origin=originBase.AddCopy(pos.X+p.Offset.X.Sample(rng),pos.Y+p.Offset.Y.Sample(rng),pos.Z+p.Offset.Z.Sample(rng));
            var v=Velocity(p,rng);
            if (tool.Motion=="normal") v.Add(normal.X*tool.Speed,normal.Y*tool.Speed,normal.Z*tool.Speed);
            if (tool.Motion=="local")
            {
                var localVelocity=new Vector3(v.X,v.Y,v.Z);
                var world=Vector3.TransformNormal(localVelocity,model);
                if (world.LengthSquared()>0) world*=localVelocity.Length()/world.Length();
                v.Set(world.X,world.Y,world.Z);
            }
            EmitStream(Particle(p,origin,v,rng));
        }
        return count;
    }
}
