// Final pass: compose straight display RGB over the opaque canvas background and under
// Avalonia's premultiplied GUI. No canvas-sized output texture between paint and Present.
Texture2D<float4> gui : register(t4);
Texture2D<float4> content : register(t0), overlay : register(t1), underlay : register(t3);
cbuffer Output : register(b5) {uint hasOverlay,hasUnderlay;float2 origin;float4 clip;};
float3 srgb(float3 v){v=saturate(v);return float3(v.x<=.0031308?12.92*v.x:1.055*pow(v.x,1/2.4)-.055,v.y<=.0031308?12.92*v.y:1.055*pow(v.y,1/2.4)-.055,v.z<=.0031308?12.92*v.z:1.055*pow(v.z,1/2.4)-.055);}
float4 main(float4 pixel:SV_Position):SV_Target {
    float4 ui=gui.Load(int3(pixel.xy,0));
    if(ui.a>=1 || any(pixel.xy<clip.xy) || any(pixel.xy>=clip.zw))return float4(ui.rgb,1);
    float2 at=pixel.xy-origin;int3 coord=int3(at,0);
    float4 c=hasUnderlay?underlay.Load(coord):0;
    float4 art=content.Load(coord); c=art+c*(1-art.a);
    if(hasOverlay){float4 a=overlay.Load(coord);c=a+c*(1-a.a);}
    return float4(ui.rgb+(1-ui.a)*srgb(c.rgb/max(c.a,1e-8)),1);
}
