#include <metal_stdlib>
#include <simd/simd.h>

using namespace metal;

struct _6
{
    float _m0;
    uint _m1;
    float2 _m2;
    float2 _m3;
};

struct _8
{
    float2 _m0;
    float2 _m1;
    float _m2;
    float _m3;
    float2 _m4;
    float2 _m5;
    uint _m6;
};

struct _14
{
    _6 _m0;
};

struct _17
{
    _8 _m0;
};

struct sourceMain_out
{
    float4 m_157 [[color(0)]];
};

fragment sourceMain_out sourceMain(constant _14& _13 [[buffer(0)]], texture2d<float> _10 [[texture(0)]], float4 gl_FragCoord [[position]])
{
    sourceMain_out out = {};
    float4 _173 = _10.read(uint2(int2(gl_FragCoord.xy)), 0) * _13._m0._m0;
    if (_13._m0._m1 == 0u)
    {
        out.m_157 = _173;
        return out;
    }
    if (_173.w < 0.001000000047497451305389404296875)
    {
        out.m_157 = float4(0.0);
        return out;
    }
    out.m_157 = float4(unpack_unorm4x8_to_float(_13._m0._m1).xyz * _173.w, _173.w);
    return out;
}

