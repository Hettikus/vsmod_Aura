using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace Aura;

internal sealed class FullscreenShaders(ICoreClientAPI api) : IDisposable
{
    private sealed class Program(IShaderProgram shader)
    {
        internal readonly IShaderProgram Shader=shader;
        private Dictionary<string,float>? last;

        internal void Bind(ShaderPass pass,int texture,int w,int h)
        {
            Shader.BindTexture2D("scene",texture,0);
            Shader.Uniform("strength",pass.Strength);
            if (Shader.HasUniform("time")) Shader.Uniform("time",pass.Time);
            if (Shader.HasUniform("resolution")) Shader.Uniform("resolution",(float)w,h);
            var values=pass.Layer.Parameters;
            if (last!=null && last!=values)
                foreach (var key in last.Keys)
                    if (!values.ContainsKey(key) && Shader.HasUniform(key)) Shader.Uniform(key,0f);
            last=values;
            foreach (var (key,value) in values)
                if (Shader.HasUniform(key)) Shader.Uniform(key,value);
        }
    }

    private readonly Dictionary<string,Program?> cache=new(StringComparer.Ordinal);
    private MeshRef? quad;
    private SceneCopy? scene;
    private bool disabled;

    private Program Load(string name)
    {
        var location=new AssetLocation(name);
        string Source(string extension)
        {
            var path=new AssetLocation(location.Domain,"shaders/"+location.Path+extension);
            return api.Assets.TryGet(path)?.ToText() ?? throw new FileNotFoundException(path.ToString());
        }
        string vertex=Source(".vsh"),fragment=Source(".fsh");
        var program=api.Shader.NewShaderProgram();
        try
        {
            program.AssetDomain=location.Domain;
            program.VertexShader=api.Shader.NewShader(EnumShaderType.VertexShader);
            program.FragmentShader=api.Shader.NewShader(EnumShaderType.FragmentShader);
            program.VertexShader.Code=vertex;
            program.FragmentShader.Code=fragment;
            if (api.Shader.RegisterMemoryShaderProgram("aura-screen-"+name,program)<0 || !program.Compile())
                throw new InvalidOperationException("Shader compilation failed");
            if (!program.HasUniform("scene") || !program.HasUniform("strength"))
                throw new InvalidOperationException("Expected active uniforms scene and strength");
            return new(program);
        }
        catch { program.Dispose(); throw; }
    }

    private void Fail(string name,Exception error)
    {
        if (cache.TryGetValue(name,out var old) && old?.Shader.Disposed==false) old.Shader.Dispose();
        cache[name]=null;
        api.Logger.Warning("[Aura] Skipping fullscreen shader {0} until reload: {1}",name,error.Message);
    }

    internal void Draw(List<ShaderPass> passes)
    {
        if (disabled || passes.Count==0) return;
        var render=api.Render;
        IShaderProgram? previous=null;
        bool started=false;
        try
        {
            foreach (var pass in passes)
            {
                string name=pass.Layer.Name;
                if (!cache.TryGetValue(name,out var program))
                {
                    try { cache.Add(name,program=Load(name)); }
                    catch (Exception ex) { Fail(name,ex); continue; }
                }
                if (program==null) continue;
                if (!started)
                {
                    previous=render.CurrentActiveShader;
                    previous?.Stop();
                    scene??=new SceneCopy(render);
                    if (!scene.Begin()) return;
                    quad??=render.UploadMesh(QuadMeshUtil.GetCustomQuadModelData(-1,-1,0,2,2));
                    started=true;
                }
                try
                {
                    int texture=scene!.Capture();
                    program.Shader.Use();
                    try
                    {
                        program.Bind(pass,texture,scene.Width,scene.Height);
                        render.RenderMesh(quad);
                    }
                    finally { program.Shader.Stop(); }
                }
                catch (Exception ex) { Fail(name,ex); }
            }
        }
        catch (Exception ex)
        {
            disabled=true;
            api.Logger.Warning("[Aura] Fullscreen shader rendering unavailable until reload: {0}",ex.Message);
        }
        finally
        {
            scene?.End();
            previous?.Use();
        }
    }

    internal bool Reload()
    {
        Dispose();
        disabled=false;
        return true;
    }

    public void Dispose()
    {
        scene?.Dispose();
        scene=null;
        quad?.Dispose();
        quad=null;
        foreach (var entry in cache.Values)
            if (entry?.Shader.Disposed==false) entry.Shader.Dispose();
        cache.Clear();
    }
}
