using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace Aura;

// All eligible creatures share one mask. Never mutate the vanilla meshes,
// depth buffer or per-entity render colors.
internal sealed class HighlightRenderer(ICoreClientAPI api,StatusHud hud) : IRenderer
{
    private readonly HighlightTargets targets=new(api);
    private readonly float[] clear=new float[4],palette=new float[HighlightLayer.Limit*4];
    private AccessTools.FieldRef<EntityShapeRenderer,MultiTextureMeshRef>? mesh;
    private SceneCopy? state;
    private IShaderProgram? model,overlay;
    private UBORef? bones;
    private MeshRef? quad;
    private FrameBufferRef? mask;
    private bool disabled,ready,running;
    private int count;
    public double RenderOrder=>1;
    public int RenderRange=>1;

    internal void SetActive(ActiveLayer[] layers,long now,Dictionary<string,string>? groups)=>targets.SetActive(layers,now,groups);
    private bool Enabled=>!disabled && targets.Active && hud.Config.EnableContinuousEffects && hud.Config.ShowEntityHighlights;

    private IShaderProgram Compile(string name,string vertex,string fragment)
    {
        var p=api.Shader.NewShaderProgram();
        try
        {
            p.AssetDomain="aura";
            p.VertexShader=api.Shader.NewShader(EnumShaderType.VertexShader);
            p.FragmentShader=api.Shader.NewShader(EnumShaderType.FragmentShader);
            p.VertexShader.Code=vertex;
            p.FragmentShader.Code=fragment;
            if (api.Shader.RegisterMemoryShaderProgram("aura-highlight-"+name,p)<0 || !p.Compile())
                throw new InvalidOperationException("Failed to compile "+name);
            return p;
        }
        catch { p.Dispose(); throw; }
    }

    private void Prepare(int w,int h)
    {
        var render=api.Render;
        mesh??=AccessTools.FieldRefAccess<EntityShapeRenderer,MultiTextureMeshRef>("meshRefOpaque");
        model??=Compile("mask",HighlightShaders.ModelVertex,HighlightShaders.ModelFragment);
        overlay??=Compile("overlay",HighlightShaders.OverlayVertex,HighlightShaders.OverlayFragment);
        bones??=render.CreateUBO(model,0,"Animation",256*16*sizeof(float));
        quad??=render.UploadMesh(QuadMeshUtil.GetCustomQuadModelData(-1,-1,0,2,2));
        if (mask is {Disposed:false} && mask.Width==w && mask.Height==h) return;
        ReleaseMask();
        RawTexture Texture(bool depth)=>new()
        {
            Width=w,Height=h,MinFilter=EnumTextureFilter.Nearest,MagFilter=EnumTextureFilter.Nearest,
            PixelFormat=depth ? EnumTexturePixelFormat.DepthComponent : EnumTexturePixelFormat.Rgba,
            PixelInternalFormat=depth ? EnumTextureInternalFormat.DepthComponent32 : EnumTextureInternalFormat.Rgba8
        };
        mask=render.CreateFrameBuffer(new FramebufferAttrs("aura-creatures",w,h) { Attachments=[
            new() {AttachmentType=EnumFramebufferAttachment.ColorAttachment0,Texture=Texture(false)},
            new() {AttachmentType=EnumFramebufferAttachment.DepthAttachment,Texture=Texture(true)}
        ]});
    }

    public void OnRenderFrame(float dt,EnumRenderStage stage)
    {
        ready=false;
        try
        {
            if (!Enabled)
            {
                if (running) { targets.Clear(); ReleaseMask(); running=false; }
                return;
            }
            running=true;
            targets.Collect(hud.Elapsed,hud.Config.MaxHighlightedEntities);
            if (targets.Selected.Count==0) return;
            var render=api.Render;
            var world=render.FrameBuffers[(int)EnumFrameBuffer.Primary];
            if (world is not {DepthTextureId:>0,Width:>0,Height:>0,Disposed:false}) return;
            var previous=render.CurrentActiveShader;
            var framebuffer=render.CurrentFrameBuffer;
            previous?.Stop();
            try
            {
                state??=new(render);
                if (!state.Begin(false)) return;
                Prepare(world.Width,world.Height);
                render.CurrentFrameBuffer=mask!;
                render.GlViewport(0,0,world.Width,world.Height);
                render.GLDepthMask(true);
                render.GLEnableDepthTest();
                render.ClearFrameBuffer(mask!,clear,true,true);
                model!.Use();
                try
                {
                    bones!.Bind();
                    model.BindTexture2D("sceneDepth",world.DepthTextureId,1);
                    model.UniformMatrix("projectionMatrix",render.CurrentProjectionMatrix);
                    model.UniformMatrix("viewMatrix",render.CameraMatrixOriginf);
                    count=0;
                    foreach (var target in targets.Selected) Draw(target);
                    ready=count>0;
                }
                finally { bones?.Unbind(); model.Stop(); }
            }
            finally
            {
                render.CurrentFrameBuffer=framebuffer;
                state?.End();
                previous?.Use();
            }
        }
        catch (Exception ex) { Fail(ex); }
    }

    private void Draw(HighlightTargets.Target target)
    {
        var (entity,layer,alpha)=target;
        if (entity.Properties.Client.Renderer is not EntityShapeRenderer shape ||
            mesh!(shape) is not {Disposed:false,Initialized:true} geometry) return;
        var animator=entity is EntityPlayer player ? player.TpAnimManager?.Animator : entity.AnimManager?.Animator;
        if (animator?.Matrices is not {Length:>=16} matrices || animator.MaxJointId is <1 or >256) return;
        // The opaque pass already advanced step pitch and water bobbing.
        // For culled entities use the transform-only path without advancing animation.
        if (!entity.IsRendered)
        {
            if (shape is EntityPlayerShapeRenderer other) other.loadModelMatrixForPlayer(entity,false,0,true);
            else shape.loadModelMatrix(entity,0,true);
        }
        bones!.Update(matrices,0,Math.Min(matrices.Length,animator.MaxJointId*16)*sizeof(float));
        model!.UniformMatrix("modelMatrix",shape.ModelMat);
        model.Uniform("visibility",layer.Occlusion switch { "visible"=>1,"occluded"=>2,_=>0 });
        model.Uniform("marker",count+1f,layer.Mode=="outline" ? layer.Thickness : 0);
        int index=count++*4;
        for (int c=0;c<3;c++) palette[index+c]=((layer.Rgba>>(8*c))&255)/255f;
        palette[index+3]=alpha;
        api.Render.RenderMultiTextureMesh(geometry,"skin",0);
    }

    internal void Composite()
    {
        if (!ready || !Enabled) return;
        ready=false;
        var render=api.Render;
        var previous=render.CurrentActiveShader;
        try
        {
            previous?.Stop();
            if (!state!.Begin(false)) return;
            render.GlToggleBlend(true);
            render.GLDepthMask(false);
            overlay!.Use();
            try
            {
                overlay.BindTexture2D("markers",mask!.ColorTextureIds[0],0);
                overlay.Uniform("pixel",1f/state.Width,1f/state.Height);
                overlay.Uniforms4(overlay.HasUniform("palette") ? "palette" : "palette[0]",count,palette);
                render.RenderMesh(quad!);
            }
            finally { overlay.Stop(); }
        }
        catch (Exception ex) { Fail(ex); }
        finally { state?.End(); previous?.Use(); }
    }

    private void Fail(Exception ex)
    {
        disabled=true;
        ready=false;
        api.Logger.Warning("[Aura] Entity highlighting unavailable until shader reload: {0}",ex.Message);
    }

    private void ReleaseMask()
    {
        if (mask is {Disposed:false}) api.Render.DestroyFrameBuffer(mask);
        mask=null;
    }

    internal bool Reload()
    {
        disabled=ready=false;
        ReleaseMask();
        if (bones is {Disposed:false}) bones.Dispose();
        if (model is {Disposed:false}) model.Dispose();
        if (overlay is {Disposed:false}) overlay.Dispose();
        if (quad is {Disposed:false}) quad.Dispose();
        state?.Dispose();
        state=null;
        bones=null;
        model=overlay=null;
        quad=null;
        return true;
    }

    public void Dispose()
    {
        targets.SetActive([],0,null);
        Reload();
    }
}
