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

struct vertexMain_out
{
    float4 m_109 [[user(locn0)]];
    float m_110 [[user(locn1)]];
    uint m_112 [[user(locn2)]];
    float4 gl_Position [[position]];
};

struct vertexMain_in
{
    float2 m_86 [[attribute(0)]];
    float2 m_89 [[attribute(1)]];
    float2 m_91 [[attribute(2)]];
    float4 m_93 [[attribute(3)]];
    uint m_96 [[attribute(4)]];
    float3 m_98 [[attribute(5)]];
    float3 m_101 [[attribute(6)]];
    float3 m_103 [[attribute(7)]];
    uint m_105 [[attribute(8)]];
};

static inline __attribute__((always_inline))
float2 _20(float2 _19, constant _16& _15)
{
    return float2(dot(_19, _15._m0._m4), dot(_19, _15._m0._m5));
}

vertex vertexMain_out vertexMain(vertexMain_in in [[stage_in]], constant _16& _15 [[buffer(0)]], const device _13& _12 [[buffer(4)]], uint gl_VertexIndex [[vertex_id]])
{
    float2 _125 = float2(0.0);
    float3 _128 = float3(0.0);
    float2 _131 = float2(0.0);
    _10 _132 = _10{ float4(0.0), float4(0.0), 0.0, 0u };
    vertexMain_out out = {};
    if (_12._m0[in.m_105]._m0 == 0u)
    {
        _10 _143 = _10{ float4(2.0, 2.0, 0.0, 1.0), in.m_93, 0.0, 0u };
        out.gl_Position = _143._m0;
        out.gl_Position.y = -out.gl_Position.y;
        out.m_109 = _143._m1;
        out.m_110 = _143._m2;
        out.m_112 = _143._m3;
        out.gl_Position.y = -(out.gl_Position.y);    // Invert Y-axis for Metal
        return out;
    }
    _125 = in.m_86;
    _128 = in.m_98;
    bool _153 = (in.m_96 & 2u) != 0u;
    bool _155 = _153 && (gl_VertexIndex >= 2u);
    if (_153)
    {
        if ((gl_VertexIndex & 1u) != 0u)
        {
            _125 = in.m_89;
            _128 = in.m_101;
        }
    }
    else
    {
        if (gl_VertexIndex == 1u)
        {
            _125 = in.m_89;
            _128 = in.m_101;
        }
        else
        {
            if (gl_VertexIndex >= 2u)
            {
                _125 = in.m_91;
                _128 = in.m_103;
            }
        }
    }
    if (_15._m0._m6 != 0u)
    {
        _131 = _128.xy * fast::min(1.0, _128.z * _15._m0._m2);
    }
    _132._m0 = float4((((_20(_125 - _15._m0._m1, _15) * _15._m0._m2) + _20(select(-_131, _131, bool2(_155)), _15)) * float2(2.0, -2.0)) / _15._m0._m0, 0.0, 1.0);
    _132._m2 = _155 ? 0.0 : 1.0;
    _132._m1 = in.m_93;
    _132._m3 = in.m_96 & 1u;
    out.gl_Position = _132._m0;
    out.gl_Position.y = -out.gl_Position.y;
    out.m_109 = _132._m1;
    out.m_110 = _132._m2;
    out.m_112 = _132._m3;
    out.gl_Position.y = -(out.gl_Position.y);    // Invert Y-axis for Metal
    return out;
}

