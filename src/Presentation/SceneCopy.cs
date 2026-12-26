using System.Runtime.InteropServices;
using Vintagestory.API.Client;

namespace Aura;

// At AfterBlit the color-graded world is on the window framebuffer. Primary
// is an earlier intermediate. VS exposes no method to copy the window color
// buffer into a texture. Resolve these GL calls only on a rendering client.
internal sealed class SceneCopy : IDisposable
{
    private delegate void GetInteger(int pname,out int value);
    private delegate void GetViewport(int pname,[Out,MarshalAs(UnmanagedType.LPArray,SizeConst=4)] int[] values);
    private delegate void SetOption(int value);
    private delegate void Bind(int target,int id);
    private delegate void BlendFunc(int srcRgb,int dstRgb,int srcAlpha,int dstAlpha);
    private delegate void Copy(int target,int level,int dx,int dy,int x,int y,int width,int height);

    private const int Viewport=0x0BA2,ReadBinding=0x8CAA,DrawBinding=0x8CA6,ReadFramebuffer=0x8CA8,
        ActiveTexture=0x84E0,Texture0=0x84C0,TextureBinding=0x8069,Texture2D=0x0DE1;
    private readonly int[] flags=[0x0BE2,0x0B71,0x0B44,0x0C11,0x0B90]; // blend, depth, cull, scissor, stencil
    private readonly int[] enabled=new int[5], viewport=new int[4];
    private readonly GetInteger get;
    private readonly GetViewport size;
    private readonly SetOption enable,disable,active;
    private readonly Bind framebuffer,bind;
    private readonly Copy copy;
    private readonly IRenderAPI render;
    private int read,draw,unit,texture;
    private RawTexture? buffer;
    private bool saved,overlay;
    private int depthWrite,texture1,srcRgb,dstRgb,srcAlpha,dstAlpha;
    private readonly BlendFunc blend;
    internal int Width=>viewport[2];
    internal int Height=>viewport[3];

    internal SceneCopy(IRenderAPI render)
    {
        this.render=render;
        var glfw=Type.GetType("OpenTK.Windowing.GraphicsLibraryFramework.GLFW, OpenTK.Windowing.GraphicsLibraryFramework",true)!;
        var resolve=glfw.GetMethod("GetProcAddress",[typeof(string)])!.CreateDelegate<Func<string,IntPtr>>();
        T Load<T>(string name) where T:Delegate
        {
            var address=resolve(name);
            if (address==IntPtr.Zero) throw new NotSupportedException(name);
            return Marshal.GetDelegateForFunctionPointer<T>(address);
        }
        get=Load<GetInteger>("glGetIntegerv");
        size=Load<GetViewport>("glGetIntegerv");
        enable=Load<SetOption>("glEnable");
        disable=Load<SetOption>("glDisable");
        active=Load<SetOption>("glActiveTexture");
        framebuffer=Load<Bind>("glBindFramebuffer");
        bind=Load<Bind>("glBindTexture");
        blend=Load<BlendFunc>("glBlendFuncSeparate");
        copy=Load<Copy>("glCopyTexSubImage2D");
    }

    internal bool Begin(bool capture=true)
    {
        size(Viewport,viewport);
        if (Width<=0 || Height<=0) return false;
        get(ReadBinding,out read);
        get(DrawBinding,out draw);
        get(ActiveTexture,out unit);
        for (int i=0;i<flags.Length;i++) get(flags[i],out enabled[i]);
        active(Texture0);
        get(TextureBinding,out texture);
        saved=true;
        if (read!=draw) framebuffer(ReadFramebuffer,draw);
        for (int i=0;i<flags.Length;i++) if (enabled[i]!=0) disable(flags[i]);
        overlay=!capture;
        if (overlay)
        {
            get(0x0B72,out depthWrite);
            get(0x80C9,out srcRgb);
            get(0x80C8,out dstRgb);
            get(0x80CB,out srcAlpha);
            get(0x80CA,out dstAlpha);
            active(Texture0+1);
            get(TextureBinding,out texture1);
            active(Texture0);
            return true;
        }
        if (buffer==null || buffer.Width!=Width || buffer.Height!=Height)
        {
            Release();
            buffer=new RawTexture {Width=Width,Height=Height,PixelInternalFormat=EnumTextureInternalFormat.Rgba8};
            render.GenTexture(buffer);
            if (buffer.TextureId<=0) throw new InvalidOperationException("Cannot allocate the scene texture");
        }
        return true;
    }

    internal int Capture()
    {
        active(Texture0);
        bind(Texture2D,buffer!.TextureId);
        copy(Texture2D,0,0,0,viewport[0],viewport[1],Width,Height);
        return buffer.TextureId;
    }

    internal void End()
    {
        if (!saved) return;
        saved=false;
        if (overlay)
        {
            active(Texture0+1);
            bind(Texture2D,texture1);
            blend(srcRgb,dstRgb,srcAlpha,dstAlpha);
            render.GLDepthMask(depthWrite!=0);
            render.GlViewport(viewport[0],viewport[1],Width,Height);
            framebuffer(0x8D40,draw);
        }
        active(Texture0);
        bind(Texture2D,texture);
        active(unit);
        if (read!=draw) framebuffer(ReadFramebuffer,read);
        for (int i=0;i<flags.Length;i++)
            if (enabled[i]!=0) enable(flags[i]);
            else if (overlay) disable(flags[i]);
    }

    private void Release()
    {
        if (buffer is {TextureId:>0}) render.GLDeleteTexture(buffer.TextureId);
        buffer=null;
    }

    public void Dispose() { End(); Release(); }
}
