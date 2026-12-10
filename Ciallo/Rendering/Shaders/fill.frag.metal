#pragma clang diagnostic ignored "-Wmissing-prototypes"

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
    float4 _m0;
    float4 _m1;
    float _m2;
    uint _m3;
};

struct _11
{
    _6 _m0;
};

struct fragmentMain_out
{
    float4 m_211 [[color(0)]];
};

struct fragmentMain_in
{
    float4 m_204 [[user(locn0), flat]];
    float m_206 [[user(locn1)]];
    uint m_209 [[user(locn2)]];
};

static inline __attribute__((always_inline))
float _33(float2 _32, constant _11& _10)
{
    float2 _62 = fract(((_32 * _10._m0._m2) / float2(64.0)) + (float2(0.4000000059604644775390625, -0.4000000059604644775390625) * _10._m0._m3)) - float2(0.5);
    return float(abs(((float2(_62.x + _62.y, _62.y - _62.x) * 1.41421353816986083984375) / float2(0.032999999821186065673828125, 0.4000000059604644775390625)).y) < 0.100000001490116119384765625);
}

fragment fragmentMain_out fragmentMain(fragmentMain_in in [[stage_in]], constant _11& _10 [[buffer(0)]], float4 gl_FragCoord [[position]])
{
    float _214 = 0.0;
    fragmentMain_out out = {};
    _8 _201 = _8{ gl_FragCoord, in.m_204, in.m_206, in.m_209 };
    float _217 = _201._m2;
    float4 _218 = _201._m1;
    float _219 = _218.w;
    _214 = _219 * (_217 + (((_219 * _219) * _217) * (1.0 - _217)));
    if (_201._m3 != 0u)
    {
        float2 _239 = (_201._m0.xy - (_10._m0._m0 * 0.5)) / float2(_10._m0._m2);
        _214 *= _33(_10._m0._m1 + ((_10._m0._m4 * _239.x) + (_10._m0._m5 * _239.y)), _10);
    }
    out.m_211 = float4(_201._m1.xyz * _214, _214);
    return out;
}

