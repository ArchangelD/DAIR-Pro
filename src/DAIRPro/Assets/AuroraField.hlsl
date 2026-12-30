// Build: fxc /T ps_2_0 /E main /Fo <theme>.ps <theme>.hlsl
sampler2D fixedNoise : register(s1);
float4 primary : register(c0);
float4 secondary : register(c1);
float phase : register(c2);
float4 tiles : register(c3);
float4 anchor : register(c4);
float bell(float2 uv,float2 center,float2 width)
{
 float2 d=(uv-center)*width;
 return exp2(-1.442695*dot(d,d));
}
float noiseAt(float2 uv){return (tex2D(fixedNoise,frac(uv*tiles.xy)).r-.5)*(2.7/255.0);}
float4 main(float2 uv:TEXCOORD0):COLOR {
 // The bright lobes travel along the perimeter; the middle remains subdued.
 float top=bell(uv,float2(.10+.80*phase,.018+.035*phase),float2(3.00,6.00));
 float veil=bell(uv,float2(.18+.58*phase,.036),float2(1.70,7.00));
 float right=bell(uv,float2(.985,.14+.67*phase),float2(6.6,3.0));
 float3 night=float3(8,11,15)/255.0;
 return float4(saturate(night+(.65*top+.13*veil)*primary.rgb+(.48*right+.08*veil)*secondary.rgb+noiseAt(uv)),1);
}
