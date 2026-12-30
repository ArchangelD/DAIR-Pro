// Small header-only wave distortion and luminance-preserving artwork tint.
// Normalized phase has a 7.5 s period; original alpha always wins.
sampler2D art : register(s0);
float phase : register(c0);
float waterAmount : register(c1);
float4 tint : register(c2); // precomputed zero-luma artwork hue offset RGB, strength A
float4 main(float2 uv:TEXCOORD0):COLOR {
 // Main letters and the centered smaller PRO share the central water region.
 float sy=uv.y;
 float band=saturate((sy-.25)*6.5)*saturate((.985-sy)*8.0)*waterAmount;
 float t=phase*6.28318530718;
 float wave=sin(uv.x*25.0+t);
 float crest=sin(uv.x*41.0-t*2.0+sy*4.0);
 float2 delta=float2(.010*wave+.003*crest,.056*wave+.021*crest)*band;
 float4 still=tex2D(art,uv);
 float4 flowed=tex2D(art,uv+delta);
 float edge=saturate((still.a-.18)*3.2)*saturate((flowed.a-.22)*3.0);
 float3 water=flowed.rgb*(still.a/max(.025,flowed.a));
 float3 rgb=lerp(still.rgb,min(water,still.a),band*edge*.98);
 // Tint only chroma: keep luminance (dark relief and highlights), alpha and
 // premultiplied range. Zero-luma color offsets leave the embossing intact.
 const float3 lumaWeights=float3(.2126,.7152,.0722);
 float lum=dot(rgb,lumaWeights);
 float chromaRoom=min(lum,still.a-lum);
 float3 hueOffset=tint.rgb;
 float3 colored=lum+hueOffset*chromaRoom;
 rgb=lerp(rgb,colored,tint.a);
 return float4(rgb,still.a);
}