namespace Aura;

internal static class HighlightShaders
{
    internal const string ModelVertex="""
        #version 330 core
        layout(location=0) in vec3 position;
        layout(location=1) in vec2 uvIn;
        layout(location=5) in int jointId;
        layout(std140) uniform Animation { mat4 bones[256]; };
        uniform mat4 projectionMatrix;
        uniform mat4 viewMatrix;
        uniform mat4 modelMatrix;
        out vec2 uv;
        void main() {
            uv=uvIn;
            vec4 world=(modelMatrix*bones[clamp(jointId,0,255)])*vec4(position,1.0);
            gl_Position=projectionMatrix*(viewMatrix*world);
        }
        """;

    // Always write the frontmost creature surface into the separate depth buffer.
    // Leaving a zero ID on rejected surfaces prevents the hidden back of a visible
    // animal from showing up in occluded-only mode.
    internal const string ModelFragment="""
        #version 330 core
        uniform sampler2D sceneDepth;
        uniform sampler2D skin;
        uniform vec2 marker;
        uniform int visibility;
        in vec2 uv;
        layout(location=0) out vec4 result;
        void main() {
            if (texture(skin,uv).a<0.05) discard;
            float depth=texelFetch(sceneDepth,ivec2(gl_FragCoord.xy),0).r;
            bool behind=gl_FragCoord.z>depth+0.0000005;
            bool keep=visibility==0 || (visibility==1 && !behind) || (visibility==2 && behind);
            result=keep ? vec4(marker/255.0,0.0,1.0) : vec4(0.0);
        }
        """;

    internal const string OverlayVertex="""
        #version 330 core
        layout(location=0) in vec3 position;
        out vec2 uv;
        void main() {
            gl_Position=vec4(position.xy,0.0,1.0);
            uv=position.xy*0.5+0.5;
        }
        """;

    internal const string OverlayFragment="""
        #version 330 core
        uniform sampler2D markers;
        uniform vec2 pixel;
        uniform vec4 palette[64];
        in vec2 uv;
        layout(location=0) out vec4 result;
        void main() {
            vec2 data=texture(markers,uv).rg;
            int id=int(round(data.r*255.0));
            if (id==0 || id>64) discard;
            if (data.g>0.0) {
                vec2 stepSize=pixel*round(data.g*255.0);
                bool edge=false;
                for (int i=-1;i<=1;i++) for (int j=-1;j<=1;j++) {
                    if ((i!=0 || j!=0) && texture(markers,uv+vec2(i,j)*stepSize).r!=data.r) edge=true;
                }
                if (!edge) discard;
            }
            result=palette[id-1];
        }
        """;
}
