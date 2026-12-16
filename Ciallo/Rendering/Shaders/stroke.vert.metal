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

struct _9
{
    float2 _m0;
    float2 _m1;
    float2 _m2;
    float2 _m3;
    uint _m4;
    float _m5;
    float _m6;
    uint _m7;
};

struct _11
{
    float4 _m0;
    float _m1;
    uint _m2;
    uint _m3;
    uint _m4;
    uint _m5;
    uint _m6;
    float _m7;
    float _m8;
    float _m9;
    float _m10;
    float _m11;
    float _m12;
    uint _m13;
    float _m14;
    uint _m15;
    uint _m16;
};

struct _17
{
    float4 _m0;
    uint _m1;
};

struct _21
{
    _4 _m0[1];
};

struct _24
{
    _8 _m0;
};

struct _27
{
    _9 _m0[1];
};

struct _30
{
    _11 _m0[1];
};

struct _33
{
    float _m0[1];
};

struct vertexMain_out
{
    uint m_534 [[user(locn0)]];
    float4 gl_Position [[position]];
};

static inline __attribute__((always_inline))
float _42(_11 _41, constant _24& _23)
{
    return (_41._m13 != 0u) ? fast::max(_23._m0._m2, _41._m14) : 1.0;
}

static inline __attribute__((always_inline))
float2 _60(float2 _59, constant _24& _23)
{
    return float2(dot(_59, _23._m0._m4), dot(_59, _23._m0._m5)) * _23._m0._m2;
}

vertex vertexMain_out vertexMain(constant _24& _23 [[buffer(0)]], const device _27& _26 [[buffer(1)]], const device _30& _29 [[buffer(2)]], const device _21& _20 [[buffer(4)]], uint gl_VertexIndex [[vertex_id]], uint gl_InstanceIndex [[instance_id]])
{
    _17 _555 = _17{ float4(0.0), 0u };
    float2 _558 = float2(0.0);
    _17 _561 = _17{ float4(0.0), 0u };
    vertexMain_out out = {};
    if (_20._m0[_29._m0[_26._m0[gl_InstanceIndex]._m4]._m15]._m0 == 0u)
    {
        _17 _579 = _17{ float4(2.0, 2.0, 0.0, 1.0), gl_InstanceIndex };
        out.gl_Position = _579._m0;
        out.gl_Position.y = -out.gl_Position.y;
        out.m_534 = _579._m1;
        out.gl_Position.y = -(out.gl_Position.y);    // Invert Y-axis for Metal
        return out;
    }
    float2 _593 = fast::max(_26._m0[gl_InstanceIndex]._m2, float2(1.0000000116860974230803549289703e-07)) / float2(_42(_29._m0[_26._m0[gl_InstanceIndex]._m4], _23));
    float _596 = distance(_26._m0[gl_InstanceIndex]._m0, _26._m0[gl_InstanceIndex]._m1);
    float2 _603 = float2(((gl_VertexIndex & 2u) != 0u) ? 1.0 : (-1.0), ((gl_VertexIndex & 1u) != 0u) ? 1.0 : (-1.0));
    if (_596 == 0.0)
    {
        _555._m0 = float4(((_60(_26._m0[gl_InstanceIndex]._m0 - _23._m0._m1, _23) + (_603 * ((_593.x * _23._m0._m2) + 1.5))) / _23._m0._m0) * float2(2.0, -2.0), 0.0, 1.0);
        _555._m1 = gl_InstanceIndex;
        out.gl_Position = _555._m0;
        out.gl_Position.y = -out.gl_Position.y;
        out.m_534 = _555._m1;
        out.gl_Position.y = -(out.gl_Position.y);    // Invert Y-axis for Metal
        return out;
    }
    float2 _637 = (_26._m0[gl_InstanceIndex]._m1 - _26._m0[gl_InstanceIndex]._m0) / float2(_596);
    float _645 = (_593.x - _593.y) / _596;
    float _649 = sqrt((1.0 + _645) / (1.0 - _645));
    bool _651 = _603.x < 0.0;
    float _653 = _651 ? _649 : (1.0 / _649);
    float _660 = (_651 ? _593.x : _593.y) + (1.5 / _23._m0._m2);
    _558 = ((select(_26._m0[gl_InstanceIndex]._m1, _26._m0[gl_InstanceIndex]._m0, bool2(_651)) - _23._m0._m1) + (_637 * (_603.x * _660))) + ((float2(-_637.y, _637.x) * (_603.y * _660)) * _653);
    if (((_653 > 10.0) || (_653 < 0.100000001490116119384765625)) || (((fast::max(_593.x, _593.y) * 2.0) * _23._m0._m2) < 0.00999999977648258209228515625))
    {
        _558 = float2(999999995904.0);
    }
    float2 _693 = _60(_558, _23);
    _561._m0 = float4((_693.x * 2.0) / _23._m0._m0.x, ((-_693.y) * 2.0) / _23._m0._m0.y, 0.0, 1.0);
    _561._m1 = gl_InstanceIndex;
    out.gl_Position = _561._m0;
    out.gl_Position.y = -out.gl_Position.y;
    out.m_534 = _561._m1;
    out.gl_Position.y = -(out.gl_Position.y);    // Invert Y-axis for Metal
    return out;
}

