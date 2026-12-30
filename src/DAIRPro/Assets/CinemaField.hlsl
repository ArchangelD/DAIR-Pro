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
 // The one-shot aperture rises and settles even when two tracks share an album colour.
 float t=saturate(phase);
 float rise=smoothstep(.03,.38,t),fall=1-smoothstep(.43,1,t),cue=rise*fall;
 float pool=bell(uv,anchor.xy,float2(2.85-.73*cue,2.1-.48*cue));
 float shade=bell(uv,float2(anchor.x+.08,anchor.y+.14),float2(1.95,1.75));
 float spill=bell(uv,float2(anchor.x+.20,anchor.y+.04),float2(2.7,2.45));
 float3 night=float3(10,9,13)/255.0;
 float3 light=lerp(primary.rgb,secondary.rgb,smoothstep(0,.62,t));
 return float4(saturate(night+(pool*.64+shade*.19)*light+cue*spill*(.36*light+float3(.086,.069,.061))+noiseAt(uv)),1);
}
