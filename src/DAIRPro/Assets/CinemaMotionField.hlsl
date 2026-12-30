// Build: fxc /T ps_2_0 /E main /Fo CinemaMotionField.ps CinemaMotionField.hlsl
sampler2D fixedNoise : register(s1);
float4 primary : register(c0);
float4 secondary : register(c1);
float phase : register(c2);
float4 tiles : register(c3);
float4 anchor : register(c4);
float4 main(float2 uv:TEXCOORD0):COLOR {
 float t=saturate(phase);
 // A fixed source behind the cover: radii grow with the light, then contract on the way down.
 float2 d=(uv-anchor.xy)*anchor.zw;
 float core=exp2(-dot(d,d)*lerp(1.34,.66,t));
 float spill=exp2(-dot(d,d)*lerp(.46,.29,t));
 float3 night=float3(8,8,12)/255.0;
 float3 glow=lerp(.30,1.34,t)*core*(.055+primary.rgb);
 float3 bounce=lerp(.08,.38,t)*spill*secondary.rgb;
 float noise=(tex2D(fixedNoise,frac(uv*tiles.xy)).r-.5)*(2.7/255.0);
 return float4(saturate(night+glow+bounce+noise),1);
}