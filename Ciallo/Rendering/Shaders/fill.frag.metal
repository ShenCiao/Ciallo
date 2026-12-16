#pragma clang diagnostic ignored "-Wmissing-prototypes"

#include <metal_stdlib>
#include <simd/simd.h>

using namespace metal;

struct _4
{
    uint _m0;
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

struct _10
{
    float4 _m0;
    float4 _m1;
    float _m2;
    uint _m3;
};

struct _13
{
    _4 _m0[1];
};

struct _16
{
    _8 _m0;
};

struct fragmentMain_out
{
    float4 m_236 [[color(0)]];
};

struct fragmentMain_in
{
    float4 m_229 [[user(locn0), flat]];
    float m_231 [[user(locn1)]];
    uint m_234 [[user(locn2)]];
};

static inline __attribute__((always_inline))
float _38(float2 _37, constant _16& _15)
{
    float2 _67 = fract(((_37 * _15._m0._m2) / float2(64.0)) + (float2(0.4000000059604644775390625, -0.4000000059604644775390625) * _15._m0._m3)) - float2(0.5);
    return float(abs(((float2(_67.x + _67.y, _67.y - _67.x) * 1.41421353816986083984375) / float2(0.032999999821186065673828125, 0.4000000059604644775390625)).y) < 0.100000001490116119384765625);
}

fragment fragmentMain_out fragmentMain(fragmentMain_in in [[stage_in]], constant _16& _15 [[buffer(0)]], float4 gl_FragCoord [[position]])
{
    float _239 = 0.0;
    fragmentMain_out out = {};
    _10 _226 = _10{ gl_FragCoord, in.m_229, in.m_231, in.m_234 };
    float _242 = _226._m2;
    float4 _243 = _226._m1;
    float _244 = _243.w;
    _239 = _244 * (_242 + (((_244 * _244) * _242) * (1.0 - _242)));
    if (_226._m3 != 0u)
    {
        float2 _264 = (_226._m0.xy - (_15._m0._m0 * 0.5)) / float2(_15._m0._m2);
        _239 *= _38(_15._m0._m1 + ((_15._m0._m4 * _264.x) + (_15._m0._m5 * _264.y)), _15);
    }
    out.m_236 = float4(_226._m1.xyz * _239, _239);
    return out;
}

