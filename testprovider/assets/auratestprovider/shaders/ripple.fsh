#version 330 core
in vec2 uv;
out vec4 outColor;
uniform sampler2D scene;
uniform float time;
uniform float strength;
uniform vec2 resolution;
uniform float waveSpeed;
uniform float distortion;

void main() {
    vec2 aspect = resolution / resolution.y;
    vec2 p = (uv - vec2(0.5)) * aspect;
    float r = length(p);
    float wave = sin(48.0 * r - time * waveSpeed);
    vec2 offset = p * (wave * distortion * strength / (r + 0.15)) / aspect;
    vec3 color = texture(scene, clamp(uv + offset, 0.0, 1.0)).rgb;
    outColor = vec4(color, 1.0);
}
