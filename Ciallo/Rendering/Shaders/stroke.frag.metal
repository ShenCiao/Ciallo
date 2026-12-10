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

struct fragmentMain_out
{
    float4 m_697 [[color(0)]];
};

struct fragmentMain_in
{
    uint m_695 [[user(locn0)]];
};

static inline __attribute__((always_inline))
float _37(_9 _36, constant _19& _18)
{
    return (_36._m13 != 0u) ? fast::max(_18._m0._m2, _36._m14) : 1.0;
}

static inline __attribute__((always_inline))
float2 _505(float2 _504, constant _19& _18)
{
    return ((_18._m0._m4 * _504.x) + (_18._m0._m5 * _504.y)) / float2(_18._m0._m2);
}

static inline __attribute__((always_inline))
bool _195(_9 _193, float _194, constant _19& _18)
{
    float _205 = _193._m10 + ((_193._m11 > 0.0) ? _193._m11 : _193._m10);
    return (fract((_194 - (_18._m0._m3 * _193._m12)) / _205) * _205) > _193._m10;
}

static inline __attribute__((always_inline))
float _127(uint _124, uint _125, float _126, const device _28& _27)
{
    float _140 = fast::clamp((_126 * 512.0) - 0.5, 0.0, 511.0);
    uint _141 = uint(_140);
    uint _144 = (_124 * 1536u) + (_125 * 512u);
    return mix(_27._m0[_144 + _141], _27._m0[_144 + min((_141 + 1u), 511u)], fract(_140));
}

static inline __attribute__((always_inline))
float _293(_9 _286, float _287, float2 _288, float _289, float2 _290, float2 _291, float _292, const device _28& _27, texture2d<float> _30, texture2d<float> _32, sampler _33)
{
    float _304 = 0.0;
    float _306 = 0.0;
    _304 = _286._m8;
    if ((_286._m6 & 4u) != 0u)
    {
        _304 += (((fract(sin((floor(_287) * 127.09999847412109375) + 311.70001220703125) * 43758.546875) * 2.0) - 1.0) * _286._m9);
    }
    float2 _342 = float2(dot(_288, float2(cos(_304), sin(_304))), dot(_288, float2(-sin(_304), cos(_304)))) / float2(_289);
    float _343 = length(_342);
    if (_343 > 1.0)
    {
        return 0.0;
    }
    float2 _348 = (_342 + float2(1.0)) * 0.5;
    _306 = _292;
    float2 _353 = float2(cos(_304), sin(_304));
    float2 _357 = float2(-_353.y, _353.x);
    float2 _363 = (float2(dot(_290, _353), dot(_290, _357)) * 0.5) / float2(_289);
    float2 _369 = (float2(dot(_291, _353), dot(_291, _357)) * 0.5) / float2(_289);
    if ((_286._m6 & 1u) != 0u)
    {
        _306 *= _30.sample(_33, _348, gradient2d(_363, _369)).x;
    }
    if ((_286._m6 & 2u) != 0u)
    {
        _306 *= _32.sample(_33, _348, gradient2d(_363, _369)).x;
    }
    if ((_286._m6 & 8u) != 0u)
    {
        _306 *= _127(_286._m4, 2u, _343, _27);
    }
    return fast::clamp(_306, 0.0, 1.0);
}

static inline __attribute__((always_inline))
float _75(float _73, float _74)
{
    float _84 = fast::max(0.0, 1.0 - (abs(_73) / (1.5 * _74)));
    float _86 = (0.5 * _84) * _84;
    return (_73 >= 0.0) ? (1.0 - _86) : _86;
}

static inline __attribute__((always_inline))
float _221(float2 _218, float _219, float _220)
{
    float _224 = length(_218);
    return (_75(_219 - _224, _220) - _75((-_219) - _224, _220)) * (_75(_219, _220) - _75(-_219, _220));
}

static inline __attribute__((always_inline))
float _110(float _108, float _109)
{
    return ((sign(_108 - 0.5) * 1.5) * _109) * (1.0 - sqrt(2.0 * fast::min(_108, 1.0 - _108)));
}

static inline __attribute__((always_inline))
float _160(float _157, float _158, float _159)
{
    if (abs(_159) < 1.0000000116860974230803549289703e-07)
    {
        return _157 / _158;
    }
    return (-log(1.0 - ((_159 * _157) / _158))) / _159;
}

static inline __attribute__((always_inline))
float _243(float2 _237, float2 _238, float _239, float _240, float _241, float _242)
{
    float _246 = 0.0;
    float _252 = fast::min(_241, _221(_237, _238.x, _240));
    float _257 = fast::min(_241, _221(_237 - float2(_239, 0.0), _238.y, _240));
    _246 = sqrt((1.0 - (_242 * _252)) * (1.0 - (_242 * _257)));
    if ((_242 >= 0.999000012874603271484375) && (_239 < (_238.x + _238.y)))
    {
        _246 /= fast::max(1.0 - (_242 * fast::min(_252, _257)), 1.0000000116860974230803549289703e-07);
    }
    return fast::clamp(1.0 - ((1.0 - (_242 * _241)) / fast::max(_246, 1.0000000116860974230803549289703e-07)), 0.0, 1.0);
}

static inline __attribute__((always_inline))
float _179(float _176, float _177, float _178)
{
    if (abs(_178) < 1.0000000116860974230803549289703e-07)
    {
        return _176 * _177;
    }
    return (_177 * (1.0 - exp((-_178) * _176))) / _178;
}

static inline __attribute__((always_inline))
float _413(_9 _403, float2 _404, float _405, float _406, float _407, float _408, float2 _409, float2 _410, float2 _411, float _412, const device _28& _27, texture2d<float> _30, texture2d<float> _32, sampler _33)
{
    float _420 = 0.0;
    float _422 = 0.0;
    uint _423 = 0u;
    float _428 = _405 - (_406 * _404.x);
    float _434 = (_428 * _428) - ((_407 * _404.y) * _404.y);
    if (_434 <= 0.0)
    {
        return 0.0;
    }
    float _441 = _404.x - ((_406 * _428) / _407);
    float _443 = sqrt(_434) / _407;
    float _444 = _441 - _443;
    float _445 = _441 + _443;
    if ((_445 <= 0.0) || (_444 >= _408))
    {
        return 0.0;
    }
    float _457 = ceil((_409.x + _160(fast::max(_444, 0.0), _405, _406)) / _403._m7);
    _420 = _409.y / _403._m7;
    if (_445 <= _408)
    {
        _420 = (_409.x + _160(_445, _405, _406)) / _403._m7;
    }
    for (;;)
    {
        if (!(_423 < 128u))
        {
            break;
        }
        float _481 = _457 + float(_423);
        if (_481 >= _420)
        {
            break;
        }
        float _490 = _179((_481 * _403._m7) - _409.x, _405, _406);
        float _495 = _293(_403, _481, _404 - float2(_490, 0.0), _405 - (_406 * _490), _410, _411, _412, _27, _30, _32, _33);
        _422 = _495 + (_422 * (1.0 - _495));
        _423++;
        continue;
    }
    return _422;
}

static inline __attribute__((always_inline))
float _93(float _91, float _92)
{
    float _96 = 1.5 * _92;
    float _100 = fast::max(0.0, 1.0 - (abs(_91) / _96));
    return fast::max(_91, 0.0) + ((((_96 * 0.16666667163372039794921875) * _100) * _100) * _100);
}

fragment fragmentMain_out fragmentMain(fragmentMain_in in [[stage_in]], constant _19& _18 [[buffer(0)]], const device _22& _21 [[buffer(1)]], const device _25& _24 [[buffer(2)]], const device _28& _27 [[buffer(3)]], texture2d<float> _30 [[texture(0)]], texture2d<float> _32 [[texture(1)]], sampler _33 [[sampler(3)]], float4 gl_FragCoord [[position]])
{
    float _709 = 0.0;
    float _711 = 0.0;
    float _713 = 0.0;
    float _715 = 0.0;
    float _717 = 0.0;
    float _719 = 0.0;
    float _721 = 0.0;
    fragmentMain_out out = {};
    _15 _691 = _15{ gl_FragCoord, in.m_695 };
    uint _724 = _691._m1;
    float _730 = _37(_24._m0[_21._m0[_724]._m4], _18);
    float2 _734 = fast::max(_21._m0[_724]._m2, float2(1.0000000116860974230803549289703e-07)) / float2(_730);
    float _737 = distance(_21._m0[_724]._m0, _21._m0[_724]._m1);
    float2 _749 = _505(_691._m0.xy - (_18._m0._m0 * 0.5), _18) - (_21._m0[_724]._m0 - _18._m0._m1);
    if (_737 == 0.0)
    {
        if ((_21._m0[_724]._m2.x <= 0.0) || (((_24._m0[_21._m0[_724]._m4]._m2 & 2u) != 0u) && _195(_24._m0[_21._m0[_724]._m4], 0.0, _18)))
        {
            discard_fragment();
        }
        _709 = _24._m0[_21._m0[_724]._m4]._m0.w;
        if ((_24._m0[_21._m0[_724]._m4]._m2 & 1u) != 0u)
        {
            _709 *= _127(_24._m0[_21._m0[_724]._m4]._m4, 0u, fast::clamp(_21._m0[_724]._m3.x, 0.0, 1.0), _27);
        }
        float _780 = 1.0 / _18._m0._m2;
        if (_24._m0[_21._m0[_724]._m4]._m5 == 1u)
        {
            _711 = _293(_24._m0[_21._m0[_724]._m4], 0.0, _749, _734.x, _18._m0._m4 * _780, _18._m0._m5 * _780, _709, _27, _30, _32, _33);
        }
        else
        {
            float _796 = _221(_749, _734.x, _780);
            if (_24._m0[_21._m0[_724]._m4]._m5 == 2u)
            {
                _711 = _796 * (1.0 - exp(-(((0.00999999977648258209228515625 * _24._m0[_21._m0[_724]._m4]._m1) * _709) * _127(_24._m0[_21._m0[_724]._m4]._m4, 1u, fast::clamp(length(_749) / _734.x, 0.0, 1.0), _27))));
            }
            else
            {
                _711 = _796 * _709;
            }
        }
        out.m_697 = float4(_24._m0[_21._m0[_724]._m4]._m0.xyz * _711, _711);
        return out;
    }
    float2 _830 = (_21._m0[_724]._m1 - _21._m0[_724]._m0) / float2(_737);
    float2 _834 = float2(-_830.y, _830.x);
    float2 _837 = float2(dot(_749, _830), dot(_749, _834));
    float _841 = (_734.x - _734.y) / _737;
    float _843 = 1.0 - (_841 * _841);
    float _844 = sqrt(_843);
    float _847 = 1.0 / _18._m0._m2;
    float2 _851 = float2(_21._m0[_724]._m5, _21._m0[_724]._m6) * _730;
    if (_24._m0[_21._m0[_724]._m4]._m5 != 2u)
    {
        float _862 = fast::clamp(_837.x - ((abs(_837.y) * _841) / _844), 0.0, _737);
        float2 _864 = _837 - float2(_862, 0.0);
        float _865 = distance(_864, float2(0.0));
        float _869 = fast::max(_734.x - (_841 * _862), 1.0000000116860974230803549289703e-07);
        float _872 = _75((-_869) - _865, _847);
        float _874 = _75(_869 - _865, _847);
        float _887 = (_874 - _872) * (_75((_737 + _734.y) - _837.x, _847) - _75((-_734.x) - _837.x, _847));
        if (_887 <= 0.0)
        {
            discard_fragment();
        }
        float2 _901 = float2(_862, 0.0) + (_864 * (fast::clamp(_865 + _110(0.5 * (_872 + _874), _847), -_869, _869) / fast::max(_865, 1.0000000116860974230803549289703e-07)));
        if (((_24._m0[_21._m0[_724]._m4]._m2 & 2u) != 0u) && _195(_24._m0[_21._m0[_724]._m4], _851.x + _160(_901.x, _734.x, _841), _18))
        {
            discard_fragment();
        }
        _713 = _24._m0[_21._m0[_724]._m4]._m0.w;
        if ((_24._m0[_21._m0[_724]._m4]._m2 & 1u) != 0u)
        {
            _713 *= _127(_24._m0[_21._m0[_724]._m4]._m4, 0u, fast::clamp(mix(_21._m0[_724]._m3.x, _21._m0[_724]._m3.y, (_901.x - ((abs(_901.y) * _841) / _844)) / _737), 0.0, 1.0), _27);
        }
        if (_24._m0[_21._m0[_724]._m4]._m5 == 0u)
        {
            _715 = _243(_837, _734, _737, _847, _887, _713);
        }
        else
        {
            float2 _947 = _18._m0._m4 * _847;
            float2 _950 = _18._m0._m5 * _847;
            _715 = _887 * _413(_24._m0[_21._m0[_724]._m4], _901, _734.x, _841, _843, _737, _851, float2(dot(_947, _830), dot(_947, _834)), float2(dot(_950, _830), dot(_950, _834)), _713, _27, _30, _32, _33);
        }
        out.m_697 = float4(_24._m0[_21._m0[_724]._m4]._m0.xyz * _715, _715);
        return out;
    }
    if (((_24._m0[_21._m0[_724]._m4]._m2 & 2u) != 0u) && _195(_24._m0[_21._m0[_724]._m4], _851.x + _160(_837.x, _734.x, _841), _18))
    {
        discard_fragment();
    }
    float _983 = fast::max(_734.x - (_841 * _837.x), 1.0000000116860974230803549289703e-07);
    float _984 = _983 / _844;
    float _988 = _75((-_984) - _837.y, _847);
    float _991 = _75(_984 - _837.y, _847);
    float _992 = _991 - _988;
    if (_992 <= 0.0)
    {
        discard_fragment();
    }
    float _1002 = fast::clamp(_837.y + _110(0.5 * (_988 + _991), _847), -_984, _984);
    float _1009 = sqrt(fast::max((_983 * _983) - ((_843 * _1002) * _1002), 0.0)) / _843;
    float _1013 = _837.x - ((_841 * _983) / _843);
    float _1014 = _1013 - _1009;
    float _1015 = _1013 + _1009;
    if ((_1015 <= ((-1.5) * _847)) || (_1014 >= (_737 + (1.5 * _847))))
    {
        discard_fragment();
    }
    float _1024 = 2.0 * _1009;
    float _1039 = fast::clamp(((_1024 - (_93(-_1014, _847) - _93(-_1015, _847))) - (_93(_1015 - _737, _847) - _93(_1014 - _737, _847))) / fast::max(_1024, 1.0000000116860974230803549289703e-07), 0.0, 1.0);
    _717 = _1024 / _983;
    if (abs(_841) >= 0.001000000047497451305389404296875)
    {
        _717 = log((_983 - (_841 * ((((-_841) * _983) / _843) - _1009))) / (_983 - (_841 * ((((-_841) * _983) / _843) + _1009)))) / _841;
    }
    _719 = _24._m0[_21._m0[_724]._m4]._m0.w;
    if ((_24._m0[_21._m0[_724]._m4]._m2 & 1u) != 0u)
    {
        _719 *= _127(_24._m0[_21._m0[_724]._m4]._m4, 0u, fast::clamp(mix(_21._m0[_724]._m3.x, _21._m0[_724]._m3.y, fast::clamp(_837.x, 0.0, _737) / _737), 0.0, 1.0), _27);
    }
    float _1089 = ((_717 * _24._m0[_21._m0[_724]._m4]._m1) * _719) * _127(_24._m0[_21._m0[_724]._m4]._m4, 1u, abs(_1002) / _984, _27);
    _721 = exp((-_1089) * _1039);
    if (_992 < 1.0)
    {
        _721 = powr(mix(1.0, exp(-_1089), _992), _1039);
    }
    float _1101 = 1.0 - _721;
    out.m_697 = float4(_24._m0[_21._m0[_724]._m4]._m0.xyz * _1101, _1101);
    return out;
}

