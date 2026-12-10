// All generated channel values are exactly representable in FP16, including in the fused control.
float4 vs(uint id : SV_VertexID) : SV_Position {
    return float4(id == 1 ? 3 : -1, id == 2 ? 3 : -1, 0, 1);
}
float4 layer(uint2 p) {
    uint k = (p.x ^ (p.y * 3)) & 7;
    return float4(k, 7-k, (p.y & 7), 8) / 32.0;
}
float4 produce(float4 pos : SV_Position) : SV_Target { return layer(uint2(pos.xy)); }
Texture2D<float4> backdrop : register(t0);
#ifdef LOCAL_READ
[[vk::input_attachment_index(0)]] SubpassInput<float4> source : register(t1);
#else
Texture2D<float4> source : register(t1);
#endif
float4 composite(float4 pos : SV_Position) : SV_Target {
    int3 p = int3(pos.xy, 0);
#ifdef FUSED
    float4 s = layer(uint2(p.xy));
#elif defined(LOCAL_READ)
    float4 s = source.SubpassLoad();
#else
    float4 s = source.Load(p);
#endif
    float4 d = backdrop.Load(p);
    return float4(s.rgb*(1-d.a) + d.rgb*(s.rgb+1-s.a), s.a+d.a*(1-s.a));
}
