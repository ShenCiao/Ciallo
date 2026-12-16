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

struct fragmentMain_out
{
    float4 m_722 [[color(0)]];
};

struct fragmentMain_in
{
    uint m_720 [[user(locn0)]];
};

static inline __attribute__((always_inline))
float _42(_11 _41, constant _24& _23)
{
    return (_41._m13 != 0u) ? fast::max(_23._m0._m2, _41._m14) : 1.0;
}

static inline __attribute__((always_inline))
float2 _510(float2 _509, constant _24& _23)
{
    return ((_23._m0._m4 * _509.x) + (_23._m0._m5 * _509.y)) / float2(_23._m0._m2);
}

static inline __attribute__((always_inline))
bool _200(_11 _198, float _199, constant _24& _23)
{
    float _210 = _198._m10 + ((_198._m11 > 0.0) ? _198._m11 : _198._m10);
    return (fract((_199 - (_23._m0._m3 * _198._m12)) / _210) * _210) > _198._m10;
}

static inline __attribute__((always_inline))
float _132(uint _129, uint _130, float _131, const device _33& _32)
{
    float _145 = fast::clamp((_131 * 512.0) - 0.5, 0.0, 511.0);
    uint _146 = uint(_145);
    uint _149 = (_129 * 1536u) + (_130 * 512u);
    return mix(_32._m0[_149 + _146], _32._m0[_149 + min((_146 + 1u), 511u)], fract(_145));
}

static inline __attribute__((always_inline))
float _298(_11 _291, float _292, float2 _293, float _294, float2 _295, float2 _296, float _297, const device _33& _32, texture2d<float> _35, texture2d<float> _37, sampler _38)
{
    float _309 = 0.0;
    float _311 = 0.0;
    _309 = _291._m8;
    if ((_291._m6 & 4u) != 0u)
    {
        _309 += (((fract(sin((floor(_292) * 127.09999847412109375) + 311.70001220703125) * 43758.546875) * 2.0) - 1.0) * _291._m9);
    }
    float2 _347 = float2(dot(_293, float2(cos(_309), sin(_309))), dot(_293, float2(-sin(_309), cos(_309)))) / float2(_294);
    float _348 = length(_347);
    if (_348 > 1.0)
    {
        return 0.0;
    }
    float2 _353 = (_347 + float2(1.0)) * 0.5;
    _311 = _297;
    float2 _358 = float2(cos(_309), sin(_309));
    float2 _362 = float2(-_358.y, _358.x);
    float2 _368 = (float2(dot(_295, _358), dot(_295, _362)) * 0.5) / float2(_294);
    float2 _374 = (float2(dot(_296, _358), dot(_296, _362)) * 0.5) / float2(_294);
    if ((_291._m6 & 1u) != 0u)
    {
        _311 *= _35.sample(_38, _353, gradient2d(_368, _374)).x;
    }
    if ((_291._m6 & 2u) != 0u)
    {
        _311 *= _37.sample(_38, _353, gradient2d(_368, _374)).x;
    }
    if ((_291._m6 & 8u) != 0u)
    {
        _311 *= _132(_291._m4, 2u, _348, _32);
    }
    return fast::clamp(_311, 0.0, 1.0);
}

static inline __attribute__((always_inline))
float _80(float _78, float _79)
{
    float _89 = fast::max(0.0, 1.0 - (abs(_78) / (1.5 * _79)));
    float _91 = (0.5 * _89) * _89;
    return (_78 >= 0.0) ? (1.0 - _91) : _91;
}

static inline __attribute__((always_inline))
float _226(float2 _223, float _224, float _225)
{
    float _229 = length(_223);
    return (_80(_224 - _229, _225) - _80((-_224) - _229, _225)) * (_80(_224, _225) - _80(-_224, _225));
}

static inline __attribute__((always_inline))
float _115(float _113, float _114)
{
    return ((sign(_113 - 0.5) * 1.5) * _114) * (1.0 - sqrt(2.0 * fast::min(_113, 1.0 - _113)));
}

static inline __attribute__((always_inline))
float _165(float _162, float _163, float _164)
{
    if (abs(_164) < 1.0000000116860974230803549289703e-07)
    {
        return _162 / _163;
    }
    return (-log(1.0 - ((_164 * _162) / _163))) / _164;
}

static inline __attribute__((always_inline))
float _248(float2 _242, float2 _243, float _244, float _245, float _246, float _247)
{
    float _251 = 0.0;
    float _257 = fast::min(_246, _226(_242, _243.x, _245));
    float _262 = fast::min(_246, _226(_242 - float2(_244, 0.0), _243.y, _245));
    _251 = sqrt((1.0 - (_247 * _257)) * (1.0 - (_247 * _262)));
    if ((_247 >= 0.999000012874603271484375) && (_244 < (_243.x + _243.y)))
    {
        _251 /= fast::max(1.0 - (_247 * fast::min(_257, _262)), 1.0000000116860974230803549289703e-07);
    }
    return fast::clamp(1.0 - ((1.0 - (_247 * _246)) / fast::max(_251, 1.0000000116860974230803549289703e-07)), 0.0, 1.0);
}

static inline __attribute__((always_inline))
float _184(float _181, float _182, float _183)
{
    if (abs(_183) < 1.0000000116860974230803549289703e-07)
    {
        return _181 * _182;
    }
    return (_182 * (1.0 - exp((-_183) * _181))) / _183;
}

static inline __attribute__((always_inline))
float _418(_11 _408, float2 _409, float _410, float _411, float _412, float _413, float2 _414, float2 _415, float2 _416, float _417, const device _33& _32, texture2d<float> _35, texture2d<float> _37, sampler _38)
{
    float _425 = 0.0;
    float _427 = 0.0;
    uint _428 = 0u;
    float _433 = _410 - (_411 * _409.x);
    float _439 = (_433 * _433) - ((_412 * _409.y) * _409.y);
    if (_439 <= 0.0)
    {
        return 0.0;
    }
    float _446 = _409.x - ((_411 * _433) / _412);
    float _448 = sqrt(_439) / _412;
    float _449 = _446 - _448;
    float _450 = _446 + _448;
    if ((_450 <= 0.0) || (_449 >= _413))
    {
        return 0.0;
    }
    float _462 = ceil((_414.x + _165(fast::max(_449, 0.0), _410, _411)) / _408._m7);
    _425 = _414.y / _408._m7;
    if (_450 <= _413)
    {
        _425 = (_414.x + _165(_450, _410, _411)) / _408._m7;
    }
    for (;;)
    {
        if (!(_428 < 128u))
        {
            break;
        }
        float _486 = _462 + float(_428);
        if (_486 >= _425)
        {
            break;
        }
        float _495 = _184((_486 * _408._m7) - _414.x, _410, _411);
        float _500 = _298(_408, _486, _409 - float2(_495, 0.0), _410 - (_411 * _495), _415, _416, _417, _32, _35, _37, _38);
        _427 = _500 + (_427 * (1.0 - _500));
        _428++;
        continue;
    }
    return _427;
}

static inline __attribute__((always_inline))
float _98(float _96, float _97)
{
    float _101 = 1.5 * _97;
    float _105 = fast::max(0.0, 1.0 - (abs(_96) / _101));
    return fast::max(_96, 0.0) + ((((_101 * 0.16666667163372039794921875) * _105) * _105) * _105);
}

fragment fragmentMain_out fragmentMain(fragmentMain_in in [[stage_in]], constant _24& _23 [[buffer(0)]], const device _27& _26 [[buffer(1)]], const device _30& _29 [[buffer(2)]], const device _33& _32 [[buffer(3)]], texture2d<float> _35 [[texture(0)]], texture2d<float> _37 [[texture(1)]], sampler _38 [[sampler(3)]], float4 gl_FragCoord [[position]])
{
    float _734 = 0.0;
    float _736 = 0.0;
    float _738 = 0.0;
    float _740 = 0.0;
    float _742 = 0.0;
    float _744 = 0.0;
    float _746 = 0.0;
    fragmentMain_out out = {};
    _17 _716 = _17{ gl_FragCoord, in.m_720 };
    uint _749 = _716._m1;
    float _755 = _42(_29._m0[_26._m0[_749]._m4], _23);
    float2 _759 = fast::max(_26._m0[_749]._m2, float2(1.0000000116860974230803549289703e-07)) / float2(_755);
    float _762 = distance(_26._m0[_749]._m0, _26._m0[_749]._m1);
    float2 _774 = _510(_716._m0.xy - (_23._m0._m0 * 0.5), _23) - (_26._m0[_749]._m0 - _23._m0._m1);
    if (_762 == 0.0)
    {
        if ((_26._m0[_749]._m2.x <= 0.0) || (((_29._m0[_26._m0[_749]._m4]._m2 & 2u) != 0u) && _200(_29._m0[_26._m0[_749]._m4], 0.0, _23)))
        {
            discard_fragment();
        }
        _734 = _29._m0[_26._m0[_749]._m4]._m0.w;
        if ((_29._m0[_26._m0[_749]._m4]._m2 & 1u) != 0u)
        {
            _734 *= _132(_29._m0[_26._m0[_749]._m4]._m4, 0u, fast::clamp(_26._m0[_749]._m3.x, 0.0, 1.0), _32);
        }
        float _805 = 1.0 / _23._m0._m2;
        if (_29._m0[_26._m0[_749]._m4]._m5 == 1u)
        {
            _736 = _298(_29._m0[_26._m0[_749]._m4], 0.0, _774, _759.x, _23._m0._m4 * _805, _23._m0._m5 * _805, _734, _32, _35, _37, _38);
        }
        else
        {
            float _821 = _226(_774, _759.x, _805);
            if (_29._m0[_26._m0[_749]._m4]._m5 == 2u)
            {
                _736 = _821 * (1.0 - exp(-(((0.00999999977648258209228515625 * _29._m0[_26._m0[_749]._m4]._m1) * _734) * _132(_29._m0[_26._m0[_749]._m4]._m4, 1u, fast::clamp(length(_774) / _759.x, 0.0, 1.0), _32))));
            }
            else
            {
                _736 = _821 * _734;
            }
        }
        out.m_722 = float4(_29._m0[_26._m0[_749]._m4]._m0.xyz * _736, _736);
        return out;
    }
    float2 _855 = (_26._m0[_749]._m1 - _26._m0[_749]._m0) / float2(_762);
    float2 _859 = float2(-_855.y, _855.x);
    float2 _862 = float2(dot(_774, _855), dot(_774, _859));
    float _866 = (_759.x - _759.y) / _762;
    float _868 = 1.0 - (_866 * _866);
    float _869 = sqrt(_868);
    float _872 = 1.0 / _23._m0._m2;
    float2 _876 = float2(_26._m0[_749]._m5, _26._m0[_749]._m6) * _755;
    if (_29._m0[_26._m0[_749]._m4]._m5 != 2u)
    {
        float _887 = fast::clamp(_862.x - ((abs(_862.y) * _866) / _869), 0.0, _762);
        float2 _889 = _862 - float2(_887, 0.0);
        float _890 = distance(_889, float2(0.0));
        float _894 = fast::max(_759.x - (_866 * _887), 1.0000000116860974230803549289703e-07);
        float _897 = _80((-_894) - _890, _872);
        float _899 = _80(_894 - _890, _872);
        float _912 = (_899 - _897) * (_80((_762 + _759.y) - _862.x, _872) - _80((-_759.x) - _862.x, _872));
        if (_912 <= 0.0)
        {
            discard_fragment();
        }
        float2 _926 = float2(_887, 0.0) + (_889 * (fast::clamp(_890 + _115(0.5 * (_897 + _899), _872), -_894, _894) / fast::max(_890, 1.0000000116860974230803549289703e-07)));
        if (((_29._m0[_26._m0[_749]._m4]._m2 & 2u) != 0u) && _200(_29._m0[_26._m0[_749]._m4], _876.x + _165(_926.x, _759.x, _866), _23))
        {
            discard_fragment();
        }
        _738 = _29._m0[_26._m0[_749]._m4]._m0.w;
        if ((_29._m0[_26._m0[_749]._m4]._m2 & 1u) != 0u)
        {
            _738 *= _132(_29._m0[_26._m0[_749]._m4]._m4, 0u, fast::clamp(mix(_26._m0[_749]._m3.x, _26._m0[_749]._m3.y, (_926.x - ((abs(_926.y) * _866) / _869)) / _762), 0.0, 1.0), _32);
        }
        if (_29._m0[_26._m0[_749]._m4]._m5 == 0u)
        {
            _740 = _248(_862, _759, _762, _872, _912, _738);
        }
        else
        {
            float2 _972 = _23._m0._m4 * _872;
            float2 _975 = _23._m0._m5 * _872;
            _740 = _912 * _418(_29._m0[_26._m0[_749]._m4], _926, _759.x, _866, _868, _762, _876, float2(dot(_972, _855), dot(_972, _859)), float2(dot(_975, _855), dot(_975, _859)), _738, _32, _35, _37, _38);
        }
        out.m_722 = float4(_29._m0[_26._m0[_749]._m4]._m0.xyz * _740, _740);
        return out;
    }
    if (((_29._m0[_26._m0[_749]._m4]._m2 & 2u) != 0u) && _200(_29._m0[_26._m0[_749]._m4], _876.x + _165(_862.x, _759.x, _866), _23))
    {
        discard_fragment();
    }
    float _1008 = fast::max(_759.x - (_866 * _862.x), 1.0000000116860974230803549289703e-07);
    float _1009 = _1008 / _869;
    float _1013 = _80((-_1009) - _862.y, _872);
    float _1016 = _80(_1009 - _862.y, _872);
    float _1017 = _1016 - _1013;
    if (_1017 <= 0.0)
    {
        discard_fragment();
    }
    float _1027 = fast::clamp(_862.y + _115(0.5 * (_1013 + _1016), _872), -_1009, _1009);
    float _1034 = sqrt(fast::max((_1008 * _1008) - ((_868 * _1027) * _1027), 0.0)) / _868;
    float _1038 = _862.x - ((_866 * _1008) / _868);
    float _1039 = _1038 - _1034;
    float _1040 = _1038 + _1034;
    if ((_1040 <= ((-1.5) * _872)) || (_1039 >= (_762 + (1.5 * _872))))
    {
        discard_fragment();
    }
    float _1049 = 2.0 * _1034;
    float _1064 = fast::clamp(((_1049 - (_98(-_1039, _872) - _98(-_1040, _872))) - (_98(_1040 - _762, _872) - _98(_1039 - _762, _872))) / fast::max(_1049, 1.0000000116860974230803549289703e-07), 0.0, 1.0);
    _742 = _1049 / _1008;
    if (abs(_866) >= 0.001000000047497451305389404296875)
    {
        _742 = log((_1008 - (_866 * ((((-_866) * _1008) / _868) - _1034))) / (_1008 - (_866 * ((((-_866) * _1008) / _868) + _1034)))) / _866;
    }
    _744 = _29._m0[_26._m0[_749]._m4]._m0.w;
    if ((_29._m0[_26._m0[_749]._m4]._m2 & 1u) != 0u)
    {
        _744 *= _132(_29._m0[_26._m0[_749]._m4]._m4, 0u, fast::clamp(mix(_26._m0[_749]._m3.x, _26._m0[_749]._m3.y, fast::clamp(_862.x, 0.0, _762) / _762), 0.0, 1.0), _32);
    }
    float _1114 = ((_742 * _29._m0[_26._m0[_749]._m4]._m1) * _744) * _132(_29._m0[_26._m0[_749]._m4]._m4, 1u, abs(_1027) / _1009, _32);
    _746 = exp((-_1114) * _1064);
    if (_1017 < 1.0)
    {
        _746 = powr(mix(1.0, exp(-_1114), _1017), _1064);
    }
    float _1126 = 1.0 - _746;
    out.m_722 = float4(_29._m0[_26._m0[_749]._m4]._m0.xyz * _1126, _1126);
    return out;
}

