using System.Numerics;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace Aura;

// VS matrices are column-major. Reading the same floats as rows gives System.Numerics'
// row-vector convention, so local transforms precede their parents.
internal sealed class ToolAnchor
{
    internal static Matrix4x4 Matrix(float[] m) => new(
        m[0],m[1],m[2],m[3], m[4],m[5],m[6],m[7], m[8],m[9],m[10],m[11], m[12],m[13],m[14],m[15]);

    private readonly record struct Box(Vector3 Origin,Vector3 X,Vector3 Y,Vector3 Z);
    private readonly record struct Face(string Code,Vector3 Origin,Vector3 U,Vector3 V,Vector3 AreaNormal);
    private readonly HashSet<(ShapeElement,int)> selected = [];
    internal bool Includes(ShapeElement element,int side) => selected.Contains((element,side));
    private readonly List<Box> boxes = [];
    private readonly List<Face> faces = [];
    private float[] cumulative = [];
    private float[] scratch = [];
    private Vector3 center;
    internal Vector3 Center => center;
    private static Vector3 Axis(string? code) => code switch {
        "east"=>Vector3.UnitX,"west"=>-Vector3.UnitX,"up"=>Vector3.UnitY,"down"=>-Vector3.UnitY,
        "south"=>Vector3.UnitZ,"north"=>-Vector3.UnitZ,_=>Vector3.Zero };

    internal static ToolAnchor Build(Shape shape,JObject map)
    {
        var anchor=new ToolAnchor();
        string? point=(string?)map["attachmentPoint"];
        var names=new HashSet<string>(StringComparer.Ordinal);
        if (map["element"] is {} single) names.Add(single.ToString());
        if (map["elements"] is JArray list) foreach (var name in list) names.Add(name.ToString());
        var excluded = new HashSet<string>(StringComparer.Ordinal);
        if (map["excludeFaces"] is JArray skip) foreach (var f in skip) excluded.Add(f.ToString());
        if (point!=null && names.Count>0) throw new ArgumentException("Choose elements or a native point");
        void Walk(ShapeElement[] elements,Matrix4x4 parent,string prefix)
        {
            foreach (var e in elements)
            {
                var m=Matrix(e.GetLocalTransformMatrix(0))*parent;
                if (point!=null && e.AttachmentPoints?.FirstOrDefault(a=>a.Code==point) is {} ap)
                    anchor.boxes.Add(new(Vector3.Transform(new Vector3((float)ap.PosX,(float)ap.PosY,(float)ap.PosZ)/16,m),default,default,default));
                var path=prefix+e.Name;
                if (e.Name!=null && (names.Remove(e.Name) | names.Remove(path)))
                {
                    Vector3 Edge(Vector3 axis,int i) => Vector3.TransformNormal(axis*(float)((e.To![i]-e.From![i])/16),m);
                    var x=Edge(Vector3.UnitX,0);
                    var y=Edge(Vector3.UnitY,1);
                    var z=Edge(Vector3.UnitZ,2);
                    var origin=m.Translation;
                    anchor.boxes.Add(new(origin,x,y,z));
                    void Add(BlockFacing side,Vector3 corner,Vector3 u,Vector3 v)
                    {
                        if (e.FacesResolved?[side.Index] is not { Enabled:true } ||
                            excluded.Contains(side.Code) || excluded.Contains(e.Name+"."+side.Code)) return;
                        var cross=Vector3.Cross(u,v);
                        if (cross.LengthSquared()<=0) return;
                        anchor.selected.Add((e,side.Index));
                        anchor.faces.Add(new(side.Code,origin+corner,u,v,cross));
                    }
                    Add(BlockFacing.EAST,x,y,z); Add(BlockFacing.WEST,default,z,y);
                    Add(BlockFacing.UP,y,z,x); Add(BlockFacing.DOWN,default,x,z);
                    Add(BlockFacing.SOUTH,z,x,y); Add(BlockFacing.NORTH,default,y,x);
                }
                if (e.Children!=null) Walk(e.Children,m,path+"/");
            }
        }
        Walk(shape.Elements,Matrix4x4.Identity,"");
        if (names.Count>0 || anchor.boxes.Count==0) throw new ArgumentException("Unknown shape element or attachment "+string.Join(",",names));
        foreach (var b in anchor.boxes) anchor.center+=b.Origin+(b.X+b.Y+b.Z)*.5f;
        anchor.center/=anchor.boxes.Count;
        if (map["offset"] is JObject offset)
            anchor.center+=new Vector3((float?)offset["x"]??0,(float?)offset["y"]??0,(float?)offset["z"]??0)/16;
        anchor.cumulative=new float[anchor.faces.Count];
        anchor.scratch=new float[anchor.faces.Count];
        float total=0;
        for (int i=0;i<anchor.faces.Count;i++) anchor.cumulative[i]=total+=anchor.faces[i].AreaNormal.Length();
        return anchor;
    }

    // One preparation per due batch on the render thread. Projected area weights
    // account for rotation and non-uniform scale. Never rescan the shape here.
    internal float[] Prepare(ToolEmitter tool,Matrix4x4 model)
    {
        if (tool.Face==null || tool.Distribution is "volume" or "center") return cumulative;
        float total=0;
        var axis=Axis(tool.Face);
        for (int i=0;i<faces.Count;i++)
        {
            var f=faces[i];
            if (tool.World)
                total+=Math.Max(0,Vector3.Dot(axis,Vector3.Cross(Vector3.TransformNormal(f.U,model),Vector3.TransformNormal(f.V,model))));
            else if (tool.Face==f.Code) total+=f.AreaNormal.Length();
            scratch[i]=total;
        }
        return scratch;
    }

    internal bool Sample(ToolEmitter tool,float[] weights,Matrix4x4 model,Random rng,out Vector3 pos,out Vector3 normal)
    {
        normal=default;
        pos=center;
        if (tool.Distribution=="volume")
        {
            var b=boxes[rng.Next(boxes.Count)];
            pos=b.Origin+b.X*rng.NextSingle()+b.Y*rng.NextSingle()+b.Z*rng.NextSingle();
        }
        else if (tool.Distribution is "surface" or "face")
        {
            if (weights.Length==0 || weights[^1]<=0) return false;
            double target=rng.NextDouble()*weights[^1];
            int lo=0,hi=weights.Length-1;
            while (lo<hi)
            {
                int mid=(lo+hi)/2;
                if (target<weights[mid]) hi=mid; else lo=mid+1;
            }
            var face=faces[lo];
            pos=face.Origin+face.U*rng.NextSingle()+face.V*rng.NextSingle();
            if (tool.Motion=="normal") normal=Vector3.Normalize(Vector3.Cross(
                Vector3.TransformNormal(face.U,model),Vector3.TransformNormal(face.V,model)));
        }
        pos=Vector3.Transform(pos,model);
        return true;
    }
}

internal sealed class ToolMaps
{
    private readonly Dictionary<(Item,string),ToolAnchor> anchors = new();
    internal ToolAnchor? Find(Item item,string name) => anchors.GetValueOrDefault((item,name));
    internal void Clear() => anchors.Clear();
    internal void Load(ICoreClientAPI api)
    {
        Clear();
        foreach (var asset in api.Assets.GetMany("config/auramodels/").OrderBy(a=>a.Location.Domain=="aura"?0:1)
                     .ThenBy(a=>a.Location.ToString(),StringComparer.Ordinal))
        {
            try
            {
                foreach (var pair in asset.ToObject<JObject>().Properties())
                {
                    var item=api.World.GetItem(new AssetLocation(pair.Name));
                    if (item?.Shape?.Base==null || pair.Value["anchors"] is not JObject mappings) continue;
                    var shape=api.TesselatorManager.GetCachedShape(item.Shape.Base);
                    if (shape==null) continue;
                    foreach (var mapping in mappings.Properties())
                    {
                        try { anchors[(item,mapping.Name)] = ToolAnchor.Build(shape,(JObject)mapping.Value); }
                        catch (Exception ex) { api.Logger.Warning("[Aura] Skipping {0}/{1}: {2}",pair.Name,mapping.Name,ex.Message); }
                    }
                }
            }
            catch (Exception ex) { api.Logger.Warning("[Aura] Invalid tool map {0}: {1}",asset.Location,ex.Message); }
        }
    }
}
