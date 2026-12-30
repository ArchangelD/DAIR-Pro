// Air veil: advect the real internal detail, without moving the cutout or other glyphs.
// A frozen D-only signed-distance-like mask protects the thin glass rim and apostrophe.
sampler2D art : register(s0);
sampler2D veil : register(s1);
float phase : register(c0);
float airAmount : register(c1);
float4 tint : register(c2);
float4 main(float2 uv:TEXCOORD0):COLOR {
 float4 still=tex2D(art,uv);
 float inside=tex2D(veil,uv).r*airAmount;
 float x=uv.x*4.05;
 float y=uv.y;
 float t=phase*6.28318530718;
 // Two smooth travelling waves bend around the letter's central fold.
 float bend=y-.43*x+.27*x*x;
 float stream=sin(bend*9.5+x*2.7-t);
 float cross=sin(y*11.0-x*4.1-t*2.0);
 float2 drift=float2(.0080*stream-.0028*cross,.045*stream+.015*cross)*inside;
 float4 advected=tex2D(art,uv+drift);
 // Sample moving material, never its alpha. Keep the stationary original rim and silhouette.
 float accept=saturate((advected.a-.75)*4.0)*inside;
 float3 material=min(advected.rgb*(still.a/max(.025,advected.a)),still.a);
 float3 lit=lerp(still.rgb,material,accept*.92);
 // Keep the existing independent artwork-driven color transition.
 const float3 lumaWeights=float3(.2126,.7152,.0722);
 float lum=dot(lit,lumaWeights);
 float chromaRoom=min(lum,still.a-lum);
 float3 colored=lum+tint.rgb*chromaRoom;
 return float4(lerp(lit,colored,tint.a),still.a);
}
