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

struct vertexMain_out
{
    float4 m_102 [[user(locn0)]];
    float m_103 [[user(locn1)]];
    uint m_105 [[user(locn2)]];
    float4 gl_Position [[position]];
};

struct vertexMain_in
{
    float2 m_81 [[attribute(0)]];
    float2 m_84 [[attribute(1)]];
    float2 m_86 [[attribute(2)]];
    float4 m_88 [[attribute(3)]];
    uint m_91 [[attribute(4)]];
    float3 m_93 [[attribute(5)]];
    float3 m_96 [[attribute(6)]];
    float3 m_98 [[attribute(7)]];
};

static inline __attribute__((always_inline))
float2 _15(float2 _14, constant _11& _10)
{
    return float2(dot(_14, _10._m0._m4), dot(_14, _10._m0._m5));
}

vertex vertexMain_out vertexMain(vertexMain_in in [[stage_in]], constant _11& _10 [[buffer(0)]], uint gl_VertexIndex [[vertex_id]])
{
    float2 _115 = float2(0.0);
    float3 _118 = float3(0.0);
    float2 _121 = float2(0.0);
    _8 _122 = _8{ float4(0.0), float4(0.0), 0.0, 0u };
    vertexMain_out out = {};
    _115 = in.m_81;
    _118 = in.m_93;
    bool _127 = (in.m_91 & 2u) != 0u;
    bool _129 = _127 && (gl_VertexIndex >= 2u);
    if (_127)
    {
        if ((gl_VertexIndex & 1u) != 0u)
        {
            _115 = in.m_84;
            _118 = in.m_96;
        }
    }
    else
    {
        if (gl_VertexIndex == 1u)
        {
            _115 = in.m_84;
            _118 = in.m_96;
        }
        else
        {
            if (gl_VertexIndex >= 2u)
            {
                _115 = in.m_86;
                _118 = in.m_98;
            }
        }
    }
    if (_10._m0._m6 != 0u)
    {
        _121 = _118.xy * fast::min(1.0, _118.z * _10._m0._m2);
    }
    _122._m0 = float4((((_15(_115 - _10._m0._m1, _10) * _10._m0._m2) + _15(select(-_121, _121, bool2(_129)), _10)) * float2(2.0, -2.0)) / _10._m0._m0, 0.0, 1.0);
    _122._m2 = _129 ? 0.0 : 1.0;
    _122._m1 = in.m_88;
    _122._m3 = in.m_91 & 1u;
    out.gl_Position = _122._m0;
    out.gl_Position.y = -out.gl_Position.y;
    out.m_102 = _122._m1;
    out.m_103 = _122._m2;
    out.m_105 = _122._m3;
    out.gl_Position.y = -(out.gl_Position.y);    // Invert Y-axis for Metal
    return out;
}

