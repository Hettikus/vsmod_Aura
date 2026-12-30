using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace Aura;

internal sealed partial class StatusHud
{
    private readonly List<(ScreenLayer Screen,long Start)> overlays = [];
    private readonly Dictionary<string,LoadedTexture> masks = new();
    private readonly List<TwinStream> streams = [];
    private int particleBudget = 256;
    private long refill;

    internal void Receive(CastPacket packet)
    {
        if (disposed || capi.World.Player?.Entity?.Pos.Dimension != packet.Dimension) return;
        try
        {
            foreach (var layer in VisualLayer.Read(JArray.Parse(packet.Layers)))
            {
                if (layer is AnimationLayer animation && (!packet.Periodic || config.EnableContinuousEffects) &&
                    capi.World.GetEntityById(packet.EntityId) is {} host && host.Pos.Dimension==packet.Dimension)
                    RequestAnimation(host,animation,packet.NearbyRange);
                if (layer is SoundLayer sound) QueueSound(packet,sound);
                if (layer is VoiceLayer voice && (!packet.Periodic || config.EnableContinuousEffects) &&
                    config.SoundVolume>0 && voice.Volume>0 && capi.World.GetEntityById(packet.EntityId) is EntityPlayer speaker &&
                    speaker.Pos.Dimension==packet.Dimension)
                    voices.Queue(speaker,voice,packet,clock);
                if (layer is ShaderLayer shader && config.ShowScreenEffects) shaderTimeline.Cast(shader,clock);
                if (layer is ScreenLayer screen && config.ShowScreenEffects)
                {
                    if (overlays.Count >= 12) overlays.RemoveAt(0);
                    overlays.Add((screen,clock));
                }
                if (layer is ParticleLayer particles && config.ShowCastParticles)
                {
                    if (particles.Plane != null)
                    {
                        if (planes.Count >= 12) planes.RemoveAt(0);
                        planes.Add(new(packet,particles,clock,Random.Shared));
                        continue;
                    }
                    if (particles.Shape=="twinStreams")
                    {
                        if (streams.Count >= 12) streams.RemoveAt(0);
                        streams.Add(new(packet,particles,clock));
                        continue;
                    }
                    if (particleBudget == 0) continue;
                    int count = particles.Count(Random.Shared,particleBudget);
                    particleBudget -= count;
                    foreach (var particle in Burst(packet,particles,count,Random.Shared))
                        capi.World.SpawnParticles(particle);
                }
            }
        }
        catch (Exception ex) { capi.Logger.Warning("[Aura] Cannot play cast presentation: {0}",ex.Message); }
    }

    internal static IEnumerable<SimpleParticleProperties> Burst(CastPacket packet, ParticleLayer p, int count, Random rng)
    {
        float Signed() => rng.NextSingle()*2-1;
        for (int i=0;i<count;i++)
        {
            var pos = Origin(packet,p,rng);
            var vel = Velocity(p,rng);
            float extent = p.Radius.Sample(rng);
            float fraction = i/(float)count;
            if (p.Shape == "box") pos.Add(Signed()*extent,Signed()*extent,Signed()*extent);
            if (p.Shape is "ring" or "spiral")
            {
                bool spiral = p.Shape == "spiral";
                float angle = fraction * MathF.Tau * (spiral ? 2 : 1);
                pos.Add(MathF.Cos(angle)*extent,spiral ? fraction*packet.Height : 0,MathF.Sin(angle)*extent);
            }
            if (p.Shape is "sphere" or "burst" or "implosion")
            {
                float vertical = Signed(), horizontal = MathF.Sqrt(1-vertical*vertical);
                float angle = rng.NextSingle()*MathF.Tau;
                float x = MathF.Cos(angle)*horizontal, z = MathF.Sin(angle)*horizontal;
                float radius = p.Shape == "sphere" ? extent*MathF.Cbrt(rng.NextSingle()) : extent;
                pos.Add(x*radius,vertical*radius,z*radius);
                float speed = p.Shape == "sphere" ? 0 : p.Shape == "burst" ? p.Speed : -p.Speed;
                vel.Add(x*speed,vertical*speed,z*speed);
            }
            yield return Particle(p,pos,vel,rng);
        }
    }

    private static Vec3d Origin(CastPacket packet, ParticleLayer p, Random rng)
    {
        float y = p.Position switch {
            "feet" or "ground" => 0, "body" => packet.Height*rng.NextSingle(),
            "head" => packet.Height*.9f, _ => packet.Height*.5f };
        return new Vec3d(packet.X+p.Offset.X.Sample(rng),packet.Y+y+p.Offset.Y.Sample(rng),
            packet.Z+p.Offset.Z.Sample(rng));
    }

    private static Vec3f Velocity(ParticleLayer p, Random rng) =>
        new(p.Velocity.X.Sample(rng),p.Velocity.Y.Sample(rng),p.Velocity.Z.Sample(rng));

    private static SimpleParticleProperties Particle(ParticleLayer p, Vec3d pos, Vec3f vel, Random rng)
    {
        float life = p.Lifetime.Sample(rng);
        // Keep layer and screen colors RGBA. VS consumes BGRA bytes only at particle submission.
        var particle = new SimpleParticleProperties {
            MinQuantity=1, Color=ColorUtil.ReverseColorBytes(p.Color), MinPos=pos, MinVelocity=vel, LifeLength=life, GravityEffect=p.Gravity,
            MinSize=p.Size.Min, MaxSize=p.Size.Max, ParticleModel=p.Model=="cube" ? EnumParticleModel.Cube : EnumParticleModel.Quad,
            VertexFlags=p.Glow, WithTerrainCollision=p.Collision, WindAffectednes=p.Wind
        };
        if (p.Fade) particle.OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR,-(p.Color >>> 24)/life);
        if (p.SizeChange != 0) particle.SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR,p.SizeChange);
        return particle;
    }

    internal sealed class TwinStream(CastPacket packet, ParticleLayer layer, long start)
    {
        private long lastStep = -1;
        public int Dimension => packet.Dimension;

        // Advance against unpaused client time. Skip stale emissions after a slow frame.
        internal bool Advance(long now, Random rng, ref int budget, Action<SimpleParticleProperties> emit)
        {
            long elapsed = now-start;
            if (elapsed >= Math.Round(layer.StreamDuration*1000)) return false;
            long step = elapsed/50;
            if (step <= lastStep) return true;
            lastStep = step;
            int count = layer.Count(rng,budget/2);
            if (count == 0) return true;
            budget -= 2*count;
            var center = Origin(packet,layer,rng);
            float radius = layer.Radius.Sample(rng);
            float angle = step*.05f*layer.AngularSpeed;
            float x = MathF.Cos(angle), z = MathF.Sin(angle);
            for (int side=-1;side<=1;side+=2)
            {
                var pos = center.AddCopy(side*x*radius,0,side*z*radius);
                var velocity = Velocity(layer,rng);
                velocity.Add(-side*x*layer.Speed,0,-side*z*layer.Speed);
                var particle = Particle(layer,pos,velocity,rng);
                particle.MinQuantity = count;
                if (!layer.Fade)
                {
                    particle.LifeLength = layer.Lifetime.Min;
                    particle.addLifeLength = layer.Lifetime.Max-layer.Lifetime.Min;
                    particle.OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR,100);
                }
                emit(particle);
            }
            return true;
        }
    }

    private void EmitStream(SimpleParticleProperties particle) => capi.World.SpawnParticles(particle);

    internal static (float X,float Y,float Width,float Height) FitTexture(string fit, float w,float h,float tw,float th)
    {
        if (fit == "stretch") return (0,0,w,h);
        float scale = fit == "cover" ? Math.Max(w/tw,h/th) : Math.Min(w/tw,h/th);
        return ((w-tw*scale)/2,(h-th*scale)/2,tw*scale,th*scale);
    }

    // Smooth edge mask in normalized screen coordinates. Frost adds crystalline
    // ridges without writing the vanilla frost uniform or any watched state.
    internal static int[] MaskPixels(int side, bool frost)
    {
        var pixels = new int[side*side];
        var noise = frost ? NormalizedSimplexNoise.FromDefaultOctaves(4,1,.65,751) : null;
        for (int y=0;y<side;y++)
        for (int x=0;x<side;x++)
        {
            double u = 2.0*x/(side-1)-1, v = 2.0*y/(side-1)-1;
            double distance = Math.Sqrt(u*u+v*v-u*u*v*v);
            double alpha = Math.Clamp((distance-.42)/.58,0,1);
            if (noise != null)
            {
                double field = noise.Noise(u*9,v*9);
                double ridge = Math.Pow(1-Math.Abs(2*noise.Noise(u*36,v*36)-1),6);
                alpha = Math.Clamp((distance-.87)*5 + (field-.5)*1.6 + ridge*.22,0,1) * (.55+.45*ridge);
            }
            alpha = alpha*alpha*(3-2*alpha);
            pixels[y*side+x] = ColorUtil.ColorFromRgba(255,255,255,(int)Math.Round(alpha*255));
        }
        return pixels;
    }

    private int Mask(string kind)
    {
        if (masks.TryGetValue(kind,out var cached)) return cached.TextureId;
        int side = kind switch { "aura:frost" => 384, "aura:vignette" => 128, _ => 1 };
        int[] pixels = side == 1 ? [-1] : MaskPixels(side,kind=="aura:frost");
        var texture = new LoadedTexture(capi) { Width=side, Height=side };
        try
        {
            capi.Render.LoadOrUpdateTextureFromRgba(pixels,true,0,ref texture);
            masks.Add(kind,texture);
            return texture.TextureId;
        }
        catch { texture.Dispose(); throw; }
    }

    private void UpdateCastParticles()
    {
        if (clock-refill >= 1000) { particleBudget=256; refill=clock; }
        if (!config.ShowCastParticles)
        {
            streams.Clear();
            planes.Clear();
        }
        DrawPlanes();
        for (int i=streams.Count-1;i>=0;i--)
        {
            var stream = streams[i];
            if (capi.World.Player?.Entity?.Pos.Dimension != stream.Dimension ||
                !stream.Advance(clock,Random.Shared,ref particleBudget,EmitStream)) streams.RemoveAt(i);
        }
    }

    private void DrawCastScreens()
    {
        if (!config.ShowScreenEffects) overlays.Clear();
        for (int i=0;i<overlays.Count;)
        {
            var (screen,start) = overlays[i];
            float elapsed = (clock-start)/1000f;
            if (elapsed >= screen.Duration) { overlays.RemoveAt(i); continue; }
            try
            {
                DrawScreen(screen,screen.Alpha(elapsed));
                i++;
            }
            catch (Exception ex)
            {
                overlays.RemoveAt(i);
                capi.Logger.Warning("[Aura] Cannot draw screen effect: {0}",ex.Message);
            }
        }
    }

    private void DrawScreen(ScreenLayer screen,float opacity)
    {
        var render = capi.Render;
        int w = render.FrameWidth, h = render.FrameHeight, c = screen.Color;
        float alpha = (c >>> 24)*opacity;
        if (alpha <= 0 || w <= 0 || h <= 0) return;
        var color = new Vec4f((c&255)/255f,((c>>8)&255)/255f,((c>>16)&255)/255f,alpha/255f);
        if (screen.Texture == null)
        {
            render.Render2DTexture(Mask(screen.Kind=="aura:screenFlash" ? "aura:tint" : screen.Kind),0,0,w,h,49,color);
            return;
        }
        var image = Icon(screen.Texture);
        if (image.Id <= 0) return;
        var box = FitTexture(screen.Fit,w,h,image.Width,image.Height);
        render.Render2DTexture(image.Id,box.X,box.Y,box.Width,box.Height,49,color);
    }
}
