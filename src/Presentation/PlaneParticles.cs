using System.Numerics;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Vintagestory.API.MathTools;

namespace Aura;

// World-space axes scaled to the full width and height of the rectangle.
internal sealed record ParticlePlane(Vector3 Across, Vector3 Along, Vector3 Direction,
    SpanValue Speed, int DurationMs, bool Fixed, string? Point)
{
    internal static ParticlePlane Read(JObject settings, float width, float height, float duration, SpanValue speed, bool fixedOrigin, string? point)
    {
        Vector3 Unit(string key, Vector3 fallback)
        {
            if (settings[key] == null) return fallback;
            if (settings[key] is not JObject v || v.Properties().Any(p => p.Name is not ("x" or "y" or "z")))
                throw new ArgumentException($"Expected {key} with x, y or z");
            float Component(string axis) => v[axis] == null ? 0 : Definition.Number(v[axis]);
            var value = new Vector3(Component("x"),Component("y"),Component("z"));
            // Scale first so large or tiny finite inputs normalize reliably.
            var abs = Vector3.Abs(value);
            float scale = Math.Max(abs.X,Math.Max(abs.Y,abs.Z));
            if (scale == 0) throw new ArgumentException($"{key} must have a nonzero component");
            return Vector3.Normalize(value / scale);
        }
        var direction = Unit("direction",Vector3.UnitY);
        var normal = Unit("normal",direction);
        // Keep vertical planes upright. For a horizontal plane use X for width.
        var reference = Math.Abs(normal.Y) > .9999f ? Vector3.UnitZ : Vector3.UnitY;
        var across = Vector3.Normalize(Vector3.Cross(reference,normal));
        var along = Vector3.Cross(normal,across);
        return new(across*width,along*height,direction,speed,(int)Math.Round(duration*1000),fixedOrigin,point);
    }

    internal Vector3 Sample(Random rng) =>
        Across*(rng.NextSingle()-.5f) + Along*(rng.NextSingle()-.5f);

    // Include both endpoints. Multiple particles may fall on the same render frame.
    internal int Due(long elapsedMs, int count) =>
        elapsedMs < 0 ? 0 : elapsedMs >= DurationMs || count == 1 ? count :
        1 + (int)(elapsedMs*(count-1)/DurationMs);
}

internal sealed partial class StatusHud
{
    private readonly List<PlaneEmission> planes = [];

    internal sealed class PlaneEmission
    {
        internal readonly CastPacket Packet;
        internal readonly ParticlePlane Plane;
        private readonly ParticleLayer layer;
        private readonly int count;
        private readonly long start;
        private readonly Vector3 offset;
        private readonly float heightFraction;
        private int emitted;

        internal PlaneEmission(CastPacket packet, ParticleLayer layer, long start, Random rng)
        {
            Packet = packet;
            Plane = layer.Plane!;
            this.layer = layer;
            this.start = start;
            count = layer.Count(rng,int.MaxValue);
            // Roll the anchor once so a randomized offset doesn't thicken the plane.
            offset = new(layer.Offset.X.Sample(rng),layer.Offset.Y.Sample(rng),layer.Offset.Z.Sample(rng));
            heightFraction = Plane.Point != null ? 0 : layer.Position switch {
                "feet" or "ground" => 0, "body" => rng.NextSingle(), "head" => .9f, _ => .5f };
        }

        internal bool Advance(long now, Random rng, ref int budget,
            System.Func<PlaneEmission,Vec3d?> locate, Action<SimpleParticleProperties> emit)
        {
            int due = Plane.Due(now-start,count);
            if (due <= emitted) return true;
            int amount = Math.Min(due-emitted,budget);
            emitted = due; // Never defer over-budget emissions into a later window.
            if (amount == 0) return emitted < count;
            var center = Plane.Fixed ? new Vec3d(Packet.X,Packet.Y+heightFraction*Packet.Height,Packet.Z) : locate(this);
            if (center == null) return false;
            for (int i=0;i<amount;i++)
            {
                Vector3 delta = offset + Plane.Sample(rng);
                Vector3 motion = Plane.Direction * Plane.Speed.Sample(rng);
                var velocity = Velocity(layer,rng);
                velocity.Add(motion.X,motion.Y,motion.Z);
                budget--;
                emit(Particle(layer,center.AddCopy(delta.X,delta.Y,delta.Z),velocity,rng));
            }
            return emitted < count;
        }

        internal Vec3d BodyPosition(Vec3d feet, float height) => feet.AddCopy(0f,height*heightFraction,0f);
    }

    private Vec3d? PlaneOrigin(PlaneEmission emission)
    {
        var entity = capi.World.GetEntityById(emission.Packet.EntityId);
        if (entity == null || entity.Pos.Dimension != emission.Packet.Dimension) return null;
        if (emission.Plane.Point is not string code)
            return emission.BodyPosition(entity.Pos.XYZ,entity.SelectionBox?.YSize ?? emission.Packet.Height);

        return BodyPoint(entity,code);
    }

    private Vec3d? BodyPoint(Vintagestory.API.Common.Entities.Entity entity,string code)
    {
        var pose = entity.AnimManager?.Animator?.GetAttachmentPointPose(code);
        if (pose?.AttachPoint == null || entity.Properties.Client.Renderer is not EntityShapeRenderer renderer) return null;
        // VS model matrices here are camera-relative. Only transform the origin.
        var model = pose.MulUncentered(new Matrixf().Set(renderer.ModelMat));
        var pos = model.TransformVector(new Vec4f(0,0,0,1));
        var camera = capi.World.Player.Entity;
        if (entity == camera && code is "RightHand" or "LeftHand" &&
            renderer.pMatrixHandFov != null && renderer.pMatrixNormalFov != null)
        {
            var view = capi.Render.CameraMatrixOriginf;
            var clip = new Matrixf().Set(renderer.pMatrixHandFov).Mul(view).TransformVector(pos);
            pos = new Matrixf().Set(view).Invert().Mul(new Matrixf().Set(renderer.pMatrixNormalFov).Invert()).TransformVector(clip);
        }
        return camera.CameraPos.AddCopy(pos.X,pos.Y,pos.Z);
    }

    private void DrawPlanes()
    {
        for (int i=planes.Count-1;i>=0;i--)
        {
            var emission = planes[i];
            try
            {
                if (capi.World.Player?.Entity?.Pos.Dimension == emission.Packet.Dimension &&
                    emission.Advance(clock,Random.Shared,ref particleBudget,PlaneOrigin,EmitStream)) continue;
            }
            catch (Exception ex) { capi.Logger.Warning("[Aura] Cannot emit plane: {0}",ex.Message); }
            planes.RemoveAt(i);
        }
    }
}
