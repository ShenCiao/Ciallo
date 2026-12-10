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

struct vertexMain_out
{
    float2 m_46 [[user(locn0)]];
    float4 gl_Position [[position]];
};

static inline __attribute__((always_inline))
float2 _24(float2 _23, constant _17& _16)
{
    return float2(dot(_23, _16._m0._m4), dot(_23, _16._m0._m5));
}

vertex vertexMain_out vertexMain(constant _20& _19 [[buffer(1)]], constant _17& _16 [[buffer(2)]], uint gl_VertexIndex [[vertex_id]])
{
    _9 _63 = _9{ float4(0.0), float2(0.0) };
    vertexMain_out out = {};
    float2 _72 = float2(float(gl_VertexIndex & 1u), float((gl_VertexIndex >> 1u) & 1u));
    _63._m0 = float4((((_24(_19._m0._m0 - _16._m0._m1, _16) * _16._m0._m2) + (_24((_19._m0._m1 * (_72.x - 0.5)) + (_19._m0._m2 * (_72.y - 0.5)), _16) * ((_19._m0._m3 != 0u) ? 1.0 : _16._m0._m2))) / _16._m0._m0) * float2(2.0, -2.0), 0.0, 1.0);
    if (_19._m0._m3 == 2u)
    {
        _63._m0 = float4((_72 * float2(2.0, -2.0)) + float2(-1.0, 1.0), 0.0, 1.0);
    }
    _63._m1 = _72;
    out.gl_Position = _63._m0;
    out.gl_Position.y = -out.gl_Position.y;
    out.m_46 = _63._m1;
    out.gl_Position.y = -(out.gl_Position.y);    // Invert Y-axis for Metal
    return out;
}

