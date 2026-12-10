#pragma clang diagnostic ignored "-Wmissing-prototypes"
#pragma clang diagnostic ignored "-Wmissing-braces"

#include <metal_stdlib>
#include <simd/simd.h>

using namespace metal;

template<typename T, size_t Num>
struct spvUnsafeArray
{
    T elements[Num ? Num : 1];
    
    thread T& operator [] (size_t pos) thread
    {
        return elements[pos];
    }
    constexpr const thread T& operator [] (size_t pos) const thread
    {
        return elements[pos];
    }
    
    device T& operator [] (size_t pos) device
    {
        return elements[pos];
    }
    constexpr const device T& operator [] (size_t pos) const device
    {
        return elements[pos];
    }
    
    constexpr const constant T& operator [] (size_t pos) const constant
    {
        return elements[pos];
    }
    
    threadgroup T& operator [] (size_t pos) threadgroup
    {
        return elements[pos];
    }
    constexpr const threadgroup T& operator [] (size_t pos) const threadgroup
    {
        return elements[pos];
    }
};

struct _10
{
    uint _m0;
    uint _m1;
};

struct _17
{
    _10 _m0;
};

constant spvUnsafeArray<float2, 3> _58 = spvUnsafeArray<float2, 3>({ float2(-1.0), float2(3.0, -1.0), float2(-1.0, 3.0) });

struct fragmentMain_out
{
    float4 m_75 [[color(0)]];
};

static inline __attribute__((always_inline))
float3 _21(float3 _20)
{
    float3 _36 = fast::clamp(_20, float3(0.0), float3(1.0));
    return select((powr(_36, float3(0.4166666567325592041015625)) * 1.05499994754791259765625) - float3(0.054999999701976776123046875), _36 * 12.9200000762939453125, _36 <= float3(0.003130800090730190277099609375));
}

fragment fragmentMain_out fragmentMain(constant _17& _16 [[buffer(0)]], texture2d<float> _12 [[texture(0)]], texture2d<float> _14 [[texture(1)]], texture2d<float> _15 [[texture(3)]], float4 gl_FragCoord [[position]])
{
    float4 _87 = float4(0.0);
    fragmentMain_out out = {};
    int2 _92 = int2(gl_FragCoord.xy);
    if (_16._m0._m1 != 0u)
    {
        _87 = _15.read(uint2(_92), 0);
    }
    float4 _100 = _12.read(uint2(_92), 0);
    _87 = _100 + (_87 * (1.0 - _100.w));
    if (_16._m0._m0 != 0u)
    {
        float4 _113 = _14.read(uint2(int2(gl_FragCoord.xy)), 0);
        _87 = _113 + (_87 * (1.0 - _113.w));
    }
    out.m_75 = float4(_21(_87.xyz / float3(fast::max(_87.w, 9.9999999392252902907785028219223e-09))), _87.w);
    return out;
}

