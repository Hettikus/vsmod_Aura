using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

internal static class AppearanceTests
{
    internal static void Run(Action<bool,string> check)
    {
        var catalog=new Catalog();
        catalog.RegisterBuiltins();
        var spec=EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","gilded-spear.json")));
        var layers=catalog.Compile(spec).Spec.Continuous.Select(l=>(ItemAppearance)l.Visual).ToArray();
        var gold=layers[0];
        check(gold.Anchor=="blade" && gold.Priority==1 && gold.Glow==150 && gold.Faces==63,"appearance example");
        static ShapeElement Cube(string name) => new() {Name=name,From=[0,0,0],To=[16,16,16],
            FacesResolved=Enumerable.Range(0,6).Select(_=>new ShapeElementFace {
                Texture="iron",Uv=[2,4,8,12],Rotation=90,WindMode=[1,2,3,4] }).ToArray()};
        var tip=Cube("Point3");
        var shaft=Cube("handle");
        shaft.Children=[tip];
        tip.FacesResolved![1].Enabled=false;
        tip.FacesResolved[2]=null!;
        tip.FacesResolved[5].Glow=245;
        var shape=new Shape {Elements=[shaft],Textures=new() {["iron"]=new("game:iron")},
            TextureSizes=new() {["iron"]=[32,16]}};
        var blade=ToolAnchor.Build(shape,JObject.Parse("{element:'Point3',excludeFaces:['Point3.west']}"));
        var point=ToolAnchor.Build(shape,JObject.Parse("{element:'Point3'}"));
        ToolAnchor? Find(string key)=>key switch { "blade"=>blade,"tip"=>point,_=>null };
        AssetLocation? Resolve(string key)=>key.Contains("missing") ? null : new AssetLocation(key);
        Shape? Apply(params ItemAppearance[] values)=>AppearanceShape.Build(shape,values,Find,Resolve);
        var result=Apply(layers)!;
        var faces=result.Elements[0].Children![0].FacesResolved!;
        check(faces[0].Glow==230 && faces[5].Glow==245 && faces[1].Glow==0 && faces[2]==null &&
            faces[3].Texture=="iron" && faces[3].Glow==230,"overlapping anchors, exclusions, null and disabled faces, native glow floor");
        check(result.Textures[faces[0].Texture].Path.EndsWith("gold.png") && result.Elements[0].FacesResolved![0].Texture=="iron" &&
            result.TextureSizes[faces[0].Texture].SequenceEqual([32,16]),"replacement confined to anchor with original logical texture size");
        check(faces[0].Uv.SequenceEqual(tip.FacesResolved[0].Uv) && faces[0].Uv!=tip.FacesResolved[0].Uv &&
            faces[0].Rotation==90 && faces[0].WindMode!=tip.FacesResolved[0].WindMode &&
            tip.FacesResolved[0].Glow==0 && shape.Textures.Count==1 && shape.TextureSizes.Count==1,"UV, rotation and original mesh data preserved");
        var other=gold with {Texture="test:textures/other.png",Glow=200};
        string Texture(Shape s)=>s.Textures[s.Elements[0].Children![0].FacesResolved![0].Texture].Path;
        check(Texture(Apply(gold,other)!).EndsWith("other.png") && Texture(Apply(other,gold)!).EndsWith("gold.png") &&
            Texture(Apply(gold,other with {Priority=-1})!).EndsWith("gold.png"),"later equal priority wins, lower priority loses");
        check(Apply(gold with {Anchor="absent"})==null && Apply(gold with {Texture="test:textures/missing.png",Glow=0})==null,
            "missing anchor or texture preserves model");
        var selected=ItemAppearance.ReadLayer(JObject.Parse("{faces:['up'],glow:190}"));
        var whole=Apply(selected)!.Elements[0].FacesResolved!;
        check(whole[BlockFacing.UP.Index].Glow==190 && whole[0].Glow==0,"whole item local face filter");
        long now=0;
        var effects=new Effects(catalog,()=>now,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
        var item=new Item {Code=new("game:spear-generic-iron")};
        var stack=new ItemStack(item);
        var store=new EffectStorage(effects,stack.Attributes,new("item",item.Code.ToString()),()=>{},_=>{},null,stack);
        store.Add("coat",spec);
        var second=spec.ToJson();
        second["code"]="example:second";
        store.Add("another",new(second));
        int Active()=>ItemModifiers.ReadStack(stack,now,0).Visuals.Length;
        check(Active()==2 && ItemModifiers.ReadStack(stack,now,0).Visuals[1].Code=="example:second" &&
            ItemModifiers.ReadStack(new ItemStack(item),now,0).Visuals.Length==0,"application order and stack isolation");
        store.Set(store.Get("another")! with {Enabled=false});
        check(Active()==1,"disabled coating drops from appearance");
        now=60000;
        check(Active()==0,"expiration restores base selection");

        var cache=new AppearanceCache();
        MultiTextureMeshRef Make(Item _)=>new([],[]);
        var first=cache.Get(item,[gold],Make)!;
        var evict=cache.Get(item,[other],Make)!;
        check(cache.Get(item,[gold with {}],Make)==first,"equivalent layers reuse mesh");
        for (int i=0;i<AppearanceCache.Limit-1;i++) cache.Get(item,[gold with {Priority=10+i}],Make);
        check(!first.Disposed && evict.Disposed,"least recently used variant disposed");
        cache.Clear();
        check(first.Disposed,"appearance reload releases meshes");
        foreach (var bad in new[]{"","glow:-1","glow:256","glow:1.2","glow:1,faces:[]","glow:1,faces:['sky']",
            "glow:1,uvMode:'stretch'","texture:'test:textures/../x.png'","glow:1,priority:1.1","glow:1,interval:1"})
        {
            try { ActiveLayer.ReadOne(JObject.Parse("{type:'aura:itemAppearance',"+bad+"}")); throw new Exception("Invalid appearance accepted"); }
            catch (ArgumentException) { check(true,"reject invalid appearance "+bad); }
        }
        var entity=JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","brew.json")));
        entity["presentation"]=spec.ToJson()["presentation"];
        try { catalog.Compile(new(entity)); throw new Exception("entity appearance accepted"); }
        catch (ArgumentException) { check(true,"appearance requires an item host"); }
    }
}
