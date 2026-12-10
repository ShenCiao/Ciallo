#include <metal_stdlib>
#include <simd/simd.h>

using namespace metal;

struct _6
{
    float2 _m0;
    float2 _m1;
    float _m2;
    float _m3;
    float2 _m4;
    float2 _m5;
    uint _m6;
};

struct _8
{
    float2 _m0;
    float2 _m1;
    float2 _m2;
    uint _m3;
    uint _m4;
    float4 _m5;
};

struct _9
{
    float4 _m0;
    float2 _m1;
};

struct _17
{
    _6 _m0;
};

struct _20
{
    _8 _m0;
};

struct fragmentMain_out
{
    float4 m_139 [[color(0)]];
};

struct fragmentMain_in
{
    float2 m_136 [[user(locn0)]];
};

fragment fragmentMain_out fragmentMain(fragmentMain_in in [[stage_in]], constant _20& _19 [[buffer(1)]], texture2d<float> _14 [[texture(0)]], sampler _12 [[sampler(3)]], float4 gl_FragCoord [[position]])
{
    fragmentMain_out out = {};
    _9 _132 = _9{ gl_FragCoord, in.m_136 };
    if (_19._m0._m4 == 2u)
    {
        uint2 _161 = uint2(_132._m0.xy) / uint2(uint(_19._m0._m5.z));
        out.m_139 = float4(float3((((_161.x + _161.y) % 2u) == 0u) ? _19._m0._m5.y : _19._m0._m5.x), 1.0);
        return out;
    }
    float2 _177 = dfdx(_132._m1);
    float2 _179 = dfdy(_132._m1);
    float4 _185 = _14.sample(_12, _132._m1, gradient2d(_177, _179)) * _19._m0._m5;
    float4 _190 = float4(_185.xyz * _185.w, _185.w);
    if (_19._m0._m4 != 0u)
    {
        float _198 = length(_132._m1 - float2(0.5));
        out.m_139 = _190 * (1.0 - smoothstep(0.5 - fwidth(_198), 0.5, _198));
        return out;
    }
    out.m_139 = _190;
    return out;
}

