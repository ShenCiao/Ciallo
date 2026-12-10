#pragma clang diagnostic ignored "-Wmissing-prototypes"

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

struct vertexMain_out
{
    float4 gl_Position [[position]];
};

static inline __attribute__((always_inline))
float2 _21(float2 _20, constant _17& _16)
{
    return float2(dot(_20, _16._m0._m4), dot(_20, _16._m0._m5)) * _16._m0._m2;
}

vertex vertexMain_out vertexMain(constant _14& _13 [[buffer(0)]], constant _17& _16 [[buffer(2)]], uint gl_VertexIndex [[vertex_id]])
{
    vertexMain_out out = {};
    if (_13._m0._m2.x < (-3.0000000054977557577780399428115e+38))
    {
        out.gl_Position = float4(((gl_VertexIndex & 1u) != 0u) ? 1.0 : (-1.0), ((gl_VertexIndex & 2u) != 0u) ? (-1.0) : 1.0, 0.0, 1.0);
        out.gl_Position.y = -out.gl_Position.y;
        out.gl_Position.y = -(out.gl_Position.y);    // Invert Y-axis for Metal
        return out;
    }
    float2 _111 = _21(((_13._m0._m2 + _13._m0._m3) * 0.5) - _16._m0._m1, _16);
    float2 _120 = (_13._m0._m3 - _13._m0._m2) * (0.5 * _16._m0._m2);
    float2 _130 = float2(dot(_120, abs(_16._m0._m4)), dot(_120, abs(_16._m0._m5))) + float2(3.0);
    float2 _131 = _111 - _130;
    float2 _132 = _111 + _130;
    out.gl_Position = float4(((float2(((gl_VertexIndex & 1u) != 0u) ? _132.x : _131.x, ((gl_VertexIndex & 2u) != 0u) ? _132.y : _131.y) * 2.0) / _16._m0._m0) * float2(1.0, -1.0), 0.0, 1.0);
    out.gl_Position.y = -out.gl_Position.y;
    out.gl_Position.y = -(out.gl_Position.y);    // Invert Y-axis for Metal
    return out;
}

