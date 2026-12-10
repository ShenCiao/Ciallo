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

struct _7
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

struct _9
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

struct _15
{
    float4 _m0;
    uint _m1;
};

struct _19
{
    _6 _m0;
};

struct _22
{
    _7 _m0[1];
};

struct _25
{
    _9 _m0[1];
};

struct _28
{
    float _m0[1];
};

struct vertexMain_out
{
    uint m_529 [[user(locn0)]];
    float4 gl_Position [[position]];
};

static inline __attribute__((always_inline))
float _37(_9 _36, constant _19& _18)
{
    return (_36._m13 != 0u) ? fast::max(_18._m0._m2, _36._m14) : 1.0;
}

static inline __attribute__((always_inline))
float2 _55(float2 _54, constant _19& _18)
{
    return float2(dot(_54, _18._m0._m4), dot(_54, _18._m0._m5)) * _18._m0._m2;
}

vertex vertexMain_out vertexMain(constant _19& _18 [[buffer(0)]], const device _22& _21 [[buffer(1)]], const device _25& _24 [[buffer(2)]], uint gl_VertexIndex [[vertex_id]], uint gl_InstanceIndex [[instance_id]])
{
    _15 _547 = _15{ float4(0.0), 0u };
    float2 _550 = float2(0.0);
    _15 _553 = _15{ float4(0.0), 0u };
    vertexMain_out out = {};
    float2 _567 = fast::max(_21._m0[gl_InstanceIndex]._m2, float2(1.0000000116860974230803549289703e-07)) / float2(_37(_24._m0[_21._m0[gl_InstanceIndex]._m4], _18));
    float _570 = distance(_21._m0[gl_InstanceIndex]._m0, _21._m0[gl_InstanceIndex]._m1);
    float2 _577 = float2(((gl_VertexIndex & 2u) != 0u) ? 1.0 : (-1.0), ((gl_VertexIndex & 1u) != 0u) ? 1.0 : (-1.0));
    if (_570 == 0.0)
    {
        _547._m0 = float4(((_55(_21._m0[gl_InstanceIndex]._m0 - _18._m0._m1, _18) + (_577 * ((_567.x * _18._m0._m2) + 1.5))) / _18._m0._m0) * float2(2.0, -2.0), 0.0, 1.0);
        _547._m1 = gl_InstanceIndex;
        out.gl_Position = _547._m0;
        out.gl_Position.y = -out.gl_Position.y;
        out.m_529 = _547._m1;
        out.gl_Position.y = -(out.gl_Position.y);    // Invert Y-axis for Metal
        return out;
    }
    float2 _612 = (_21._m0[gl_InstanceIndex]._m1 - _21._m0[gl_InstanceIndex]._m0) / float2(_570);
    float _620 = (_567.x - _567.y) / _570;
    float _624 = sqrt((1.0 + _620) / (1.0 - _620));
    bool _626 = _577.x < 0.0;
    float _628 = _626 ? _624 : (1.0 / _624);
    float _635 = (_626 ? _567.x : _567.y) + (1.5 / _18._m0._m2);
    _550 = ((select(_21._m0[gl_InstanceIndex]._m1, _21._m0[gl_InstanceIndex]._m0, bool2(_626)) - _18._m0._m1) + (_612 * (_577.x * _635))) + ((float2(-_612.y, _612.x) * (_577.y * _635)) * _628);
    if (((_628 > 10.0) || (_628 < 0.100000001490116119384765625)) || (((fast::max(_567.x, _567.y) * 2.0) * _18._m0._m2) < 0.00999999977648258209228515625))
    {
        _550 = float2(999999995904.0);
    }
    float2 _668 = _55(_550, _18);
    _553._m0 = float4((_668.x * 2.0) / _18._m0._m0.x, ((-_668.y) * 2.0) / _18._m0._m0.y, 0.0, 1.0);
    _553._m1 = gl_InstanceIndex;
    out.gl_Position = _553._m0;
    out.gl_Position.y = -out.gl_Position.y;
    out.m_529 = _553._m1;
    out.gl_Position.y = -(out.gl_Position.y);    // Invert Y-axis for Metal
    return out;
}

