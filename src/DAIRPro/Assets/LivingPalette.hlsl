// Build: fxc /T ps_2_0 /E main /Fo LivingPalette.ps LivingPalette.hlsl
sampler2D fixedNoise : register(s1);
float4 primary : register(c0);
float4 secondary : register(c1);
float phase : register(c2);
float4 tiles : register(c3);
float bell(float2 uv, float2 center, float2 widths)
{
    float2 d = (uv - center) * widths;
    return exp2(-1.442695 * dot(d,d));
}
float4 main(float2 uv : TEXCOORD0) : COLOR
{
    float f0 = bell(uv,float2(.13,.17),float2(1.5625,1.2987));
    float f1 = bell(uv,float2(.83,.75),float2(1.5625,1.2987));
    float g0 = bell(uv,float2(.90,.87),float2(1.53846,1.28205));
    float g1 = bell(uv,float2(.12,.17),float2(1.53846,1.28205));
    float f = .035 + 1.11 * lerp(f0,f1,phase);
    float g = .035 + .73 * lerp(g0,g1,phase);
    float3 night = float3(10,10,13) / 255.0;
    float noise = (tex2D(fixedNoise,frac(uv * tiles.xy)).r - .5) * (2.7/255.0);
    return float4(saturate(night + f*(primary.rgb-night) + g*(secondary.rgb-night) + noise),1);
}