// Regenerate: fxc /nologo /T ps_2_0 /E main /Fo Bend.ps Bend.hlsl
// In WPF the first texture is the already-antialiased tint and edge, the
// second the visible region of the home under the block, both premultiplied.
sampler2D plate : register(s0);
sampler2D home : register(s1);
float4 box : register(c0); // width, height, inverse width, inverse height (DIP)
float4 curve : register(c1); // four corners clockwise from top left

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float4 unlit = tex2D(plate, uv);
    float2 unit = uv * 2 - 1;
    float2 size = box.xy;
    float2 ends = uv.y < 0.5 ? curve.xy : curve.wz;
    float radius = min(uv.x < 0.5 ? ends.x : ends.y, min(size.x, size.y) * .5);
    float2 local = (abs(unit) - 1) * (.5 * size) + radius;
    float inset = radius - length(max(local, 0)) - min(max(local.x, local.y), 0);
    float depth = min(12, min(size.x, size.y) * .2);
    float bend = saturate(1 - inset / depth);
    float2 from = uv - unit * (depth * .66 * bend * bend) * box.zw;

    float4 below = tex2D(home, from);
    float weight = (.20 + .61 * bend) * bend;
    // Keep type on the lifted block legible and don't sample the desktop.
    float3 light = lerp(unlit.rgb, below.rgb * unlit.a + unlit.rgb * (1 - below.a), weight);
    return float4(light, unlit.a);
}
