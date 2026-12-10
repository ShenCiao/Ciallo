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

struct fragmentMain_out
{
    float4 m_196 [[color(0)]];
};

fragment fragmentMain_out fragmentMain(constant _14& _13 [[buffer(0)]], texture2d<float> _10 [[texture(0)]], texture2d<float> _12 [[texture(1)]], float4 gl_FragCoord [[position]])
{
    fragmentMain_out out = {};
    int2 _203 = int2(gl_FragCoord.xy);
    float4 _207 = _10.read(uint2(_203), 0) * _13._m0._m0;
    float4 _208 = _12.read(uint2(_203), 0);
    out.m_196 = float4((_207.xyz * (1.0 - _208.w)) + (_208.xyz * (_207.xyz + float3(1.0 - _207.w))), _207.w + (_208.w * (1.0 - _207.w)));
    return out;
}

