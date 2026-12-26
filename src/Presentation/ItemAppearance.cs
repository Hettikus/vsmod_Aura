using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace Aura;

internal sealed record ItemAppearance(string? Anchor,string? Texture,int Glow,int Faces,int Priority)
    : VisualLayer("self",0)
{
    internal static ItemAppearance ReadLayer(JObject settings)
    {
        foreach (var p in settings.Properties())
            if (p.Name is not ("type" or "anchor" or "texture" or "glow" or "faces" or "priority" or "uvMode"))
                throw AuraValidationException.At(p.Value, "A supported appearance field");
        string? Text(string name) => settings[name] switch {
            null=>null, {Type:JTokenType.String} t=>t.ToString(), _=>throw new ArgumentException("Invalid "+name) };
        int Integer(string name)
        {
            if (settings[name]==null) return 0;
            if (settings[name]!.Type!=JTokenType.Integer || !int.TryParse(settings[name]!.ToString(),out var n))
                throw new ArgumentException("Expected integer "+name);
            return n;
        }
        var anchor=Text("anchor");
        if (anchor!=null && (string.IsNullOrWhiteSpace(anchor) || anchor.Length>128))
            throw AuraValidationException.ForField(settings, "anchor", "Invalid appearance anchor");
        if (Text("uvMode") is not (null or "preserve")) throw AuraValidationException.ForField(settings, "uvMode", "Expected uvMode preserve");
        var path=Text("texture");
        if (path!=null && (path.Length>256 || path.Contains("..") ||
            !Regex.IsMatch(path,@"\A[a-z0-9_.-]+:textures/(?:[a-z0-9_.-]+/)*[a-z0-9_.-]+\.png\z")))
            throw AuraValidationException.ForField(settings, "texture", "Expected domain:textures/path.png");
        int glow=Integer("glow");
        if (glow is <0 or >255 || path==null && settings["glow"]==null)
            throw AuraValidationException.ForField(settings, "glow", "Expected texture or glow from 0 to 255");
        int mask=63;
        if (settings["faces"]!=null)
        {
            if (settings["faces"] is not JArray {Count:>0} list) throw new ArgumentException("Expected faces array");
            mask=0;
            foreach (var side in list)
            {
                var facing=BlockFacing.ALLFACES.FirstOrDefault(f=>f.Code==side.ToString());
                if (facing==null) throw new ArgumentException("Invalid appearance face");
                mask|=1<<facing.Index;
            }
        }
        return new(anchor,path,glow,mask,Integer("priority"));
    }
}

// Build one copy for all layers. Original face objects, texture tables and render meshes
// belong to VS and can be shared by unrelated stacks.
internal static class AppearanceShape
{
    internal static Shape? Build(Shape source,IReadOnlyList<ItemAppearance> layers,
        System.Func<string,ToolAnchor?> find,System.Func<string,AssetLocation?> resolve)
    {
        var anchors=new ToolAnchor?[layers.Count];
        for (int i=0;i<layers.Count;i++)
            if (layers[i].Anchor is string name) anchors[i]=find(name);
        var result=new Shape { Elements=source.CloneElements(),TextureWidth=source.TextureWidth,TextureHeight=source.TextureHeight,
            TextureSizes=source.TextureSizes==null ? new() : new(source.TextureSizes),
            Textures=source.Textures==null ? new() : new(source.Textures) };
        var aliases=new Dictionary<(string,string),string>();
        bool changed=false;
        void Walk(ShapeElement[] originals,ShapeElement[] copies)
        {
            for (int n=0;n<originals.Length;n++)
            {
                var element=originals[n];
                var copy=copies[n];
                if (element.Children!=null) Walk(element.Children,copy.Children!);
                if (element.FacesResolved==null) continue;
                for (int side=0;side<6;side++)
                {
                    if (element.FacesResolved[side] is not { Enabled:true } face) continue;
                    int glow=face.Glow;
                    ItemAppearance? winner=null;
                    for (int i=0;i<layers.Count;i++)
                    {
                        var layer=layers[i];
                        if ((layer.Faces&(1<<side))==0 ||
                            layer.Anchor!=null && anchors[i]?.Includes(element,side)!=true) continue;
                        glow=Math.Max(glow,layer.Glow);
                        if (layer.Texture!=null && (winner==null || layer.Priority>=winner.Priority)) winner=layer;
                    }
                    string code=face.Texture;
                    if (winner?.Texture is string path)
                    {
                        if (aliases.TryGetValue((code,path),out var alias)) code=alias;
                        else if (resolve(path) is {} location)
                        {
                            alias="auraappearance"+aliases.Count;
                            while (result.Textures.ContainsKey(alias) || result.TextureSizes.ContainsKey(alias)) alias+="_";
                            aliases[(code,path)]=alias;
                            result.Textures[alias]=location;
                            result.TextureSizes[alias]=result.TextureSizes.TryGetValue(code,out var size)
                                ? (int[])size.Clone() : [source.TextureWidth,source.TextureHeight];
                            code=alias;
                        }
                    }
                    if (code==face.Texture && glow==face.Glow) continue;
                    changed=true;
                    copy.FacesResolved![side]=new ShapeElementFace {
                        Texture=code,Glow=glow,Rotation=face.Rotation,Enabled=true,ReflectiveMode=face.ReflectiveMode,
                        Uv=face.Uv?.ToArray(),WindMode=face.WindMode?.ToArray(),WindData=face.WindData?.ToArray()
                    };
                }
            }
        }
        Walk(source.Elements,result.Elements);
        return changed ? result : null;
    }
}

internal sealed class AppearanceCache
{
    private sealed record Entry(Item Item,ItemAppearance[] Layers,MultiTextureMeshRef? Mesh);
    private readonly LinkedList<Entry> entries=new();
    internal readonly HashSet<string> Warnings=new();
    private readonly List<ItemAppearance> layers=[];
    internal const int Limit=128;
    private System.Func<Item,MultiTextureMeshRef?>? create;

    internal void Clear()
    {
        foreach (var entry in entries) entry.Mesh?.Dispose();
        entries.Clear();
        create=null;
        layers.Clear();
        Warnings.Clear();
    }

    internal MultiTextureMeshRef? Get(Item item,List<ItemAppearance> selection,System.Func<Item,MultiTextureMeshRef?> build)
    {
        for (var node=entries.First;node!=null;node=node.Next)
        {
            var entry=node.Value;
            if (entry.Item!=item || entry.Layers.Length!=selection.Count) continue;
            int i=0;
            while (i<selection.Count && entry.Layers[i]==selection[i]) i++;
            if (i<selection.Count) continue;
            entries.Remove(node);
            entries.AddFirst(node);
            return entry.Mesh;
        }
        var mesh=build(item);
        entries.AddFirst(new Entry(item,selection.ToArray(),mesh));
        if (entries.Count>Limit)
        {
            entries.Last!.Value.Mesh?.Dispose();
            entries.RemoveLast();
        }
        return mesh;
    }

    private sealed class Textures(ITexPositionSource original) : ITexPositionSource
    {
        internal readonly Dictionary<string,TextureAtlasPosition> Replacements=new();
        public Size2i? AtlasSize=>original.AtlasSize;
        public TextureAtlasPosition? this[string code]=>Replacements.TryGetValue(code,out var pos) ? pos : original[code];
    }

    internal void Apply(ICoreClientAPI api,ToolMaps maps,Item item,ItemModifiers.Snapshot snapshot,ItemRenderInfo info)
    {
        layers.Clear();
        foreach (var def in snapshot.Visuals)
            if (snapshot.Passes(def.Conditions))
                foreach (var layer in def.Spec.Continuous)
                    if (layer.Visual is ItemAppearance appearance) layers.Add(appearance);
        if (layers.Count==0 || item.Shape is not { Base:not null, Format:EnumShapeFormat.VintageStory, VoxelizeTexture:false } shape ||
            shape.Overlays is {Length:>0} || shape.Alternates is {Length:>0} ||
            shape.Scale!=1 || shape.offsetX!=0 || shape.offsetY!=0 || shape.offsetZ!=0 ||
            info.ModelRef!=api.TesselatorManager.GetDefaultItemMeshRef(item)) return;
        create ??= Factory(api,maps);
        if (Get(item,layers,create) is {} mesh) info.ModelRef=mesh;
    }

    // One callback per client and reload. Cache failed builds until reload as well.
    private System.Func<Item,MultiTextureMeshRef?> Factory(ICoreClientAPI api,ToolMaps maps) => item =>
    {
        try { return Build(api,maps,item,item.Shape); }
        catch (Exception ex)
        {
            if (Warnings.Add("build:"+item.Code)) api.Logger.Warning("[Aura] Cannot build appearance on {0}: {1}",item.Code,ex.Message);
            return null;
        }
    };

    private MultiTextureMeshRef? Build(ICoreClientAPI api,ToolMaps maps,Item item,CompositeShape shape)
    {
        var source=api.TesselatorManager.GetCachedShape(shape.Base);
        if (source==null) return null;
        var data=BuildMesh(api,api.ItemTextureAtlas,api.Tesselator.GetTextureSource(item),
            shape,source,layers,name=>maps.Find(item,name),"item");
        return data==null ? null : api.Render.UploadMultiTextureMesh(data);
    }

    internal MeshData? BuildMesh(ICoreClientAPI api,ITextureAtlasAPI atlas,ITexPositionSource original,
        CompositeShape shape,Shape source,IReadOnlyList<ItemAppearance> layers,
        System.Func<string,ToolAnchor?> find,string kind)
    {
        var paths=new Dictionary<string,AssetLocation?>();
        var positions=new Dictionary<AssetLocation,TextureAtlasPosition>();
        AssetLocation? Resolve(string path)
        {
            if (paths.TryGetValue(path,out var known)) return known;
            var file=new AssetLocation(path);
            var id=new AssetLocation(file.Domain,file.Path["textures/".Length..^4]);
            if (api.Assets.Exists(file) && atlas.GetOrInsertTexture(id,out _,out var position))
            {
                positions[id]=position;
                return paths[path]=id;
            }
            paths[path]=null;
            if (Warnings.Add(path)) api.Logger.Warning("[Aura] Cannot load texture {0}, keeping original",path);
            return null;
        }
        var variant=AppearanceShape.Build(source,layers,find,Resolve);
        if (variant==null) return null;
        var textures=new Textures(original);
        foreach (var (code,location) in variant.Textures)
            if (source.Textures?.ContainsKey(code)!=true)
                textures.Replacements[code]=positions[location];
        var meta=new TesselationMetaData {
            TypeForLogging=kind, TexSource=textures, Rotation=shape.RotateXYZCopy,
            QuantityElements=shape.QuantityElements, SelectiveElements=shape.SelectiveElements,
            IgnoreElements=shape.IgnoreElements, TexturesSizes=variant.TextureSizes
        };
        api.Tesselator.TesselateShape(meta,variant,out var data);
        return data;
    }
}

internal sealed partial class StatusHud
{
    private readonly AppearanceCache appearances=new();
    internal void ApplyAppearance(ItemStack stack,ItemRenderInfo info)
    {
        if (disposed || generation<0 || !worldRenderer.Ready) return;
        try { appearances.Apply(capi,tools,stack.Item,ItemModifiers.ReadStack(stack,worldOffset+clock,generation),info); }
        catch (Exception ex)
        {
            if (appearances.Warnings.Add("appearance:"+stack.Item.Code))
                capi.Logger.Warning("[Aura] Cannot render appearance on {0}: {1}",stack.Item.Code,ex.Message);
        }
    }
}
