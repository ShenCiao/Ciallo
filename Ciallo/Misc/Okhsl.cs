// Copyright(c) 2021 Björn Ottosson
//
// Permission is hereby granted, free of charge, to any person obtaining a copy of
// this software and associated documentation files(the "Software"), to deal in
// the Software without restriction, including without limitation the rights to
// use, copy, modify, merge, publish, distribute, sublicense, and /or sell copies
// of the Software, and to permit persons to whom the Software is furnished to do
// so, subject to the following conditions :
// The above copyright notice and this permission notice shall be included in all
// copies or substantial portions of the Software.
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
// SOFTWARE.

using static Ciallo.ColorExtensions;

namespace Ciallo;

// OKHSL subset of Björn Ottosson’s reference implementation.
internal static class Okhsl
{
    private readonly record struct Lab(float L, float a, float b);

    internal readonly record struct RGB(float r, float g, float b);

    internal readonly record struct HSL(float h, float s, float l);

    private readonly record struct LC(float L, float C);

    private readonly record struct ST(float S, float T);

    private readonly record struct Cs(float C_0, float C_mid, float C_max);

    static Lab linear_srgb_to_oklab(RGB c)
    {
        float l = 0.4122214708f * c.r + 0.5363325363f * c.g + 0.0514459929f * c.b;
        float m = 0.2119034982f * c.r + 0.6806995451f * c.g + 0.1073969566f * c.b;
        float s = 0.0883024619f * c.r + 0.2817188376f * c.g + 0.6299787005f * c.b;

        float l_ = MathF.Cbrt(l);
        float m_ = MathF.Cbrt(m);
        float s_ = MathF.Cbrt(s);

        return new(
            0.2104542553f * l_ + 0.7936177850f * m_ - 0.0040720468f * s_,
            1.9779984951f * l_ - 2.4285922050f * m_ + 0.4505937099f * s_,
            0.0259040371f * l_ + 0.7827717662f * m_ - 0.8086757660f * s_
        );
    }

    static RGB oklab_to_linear_srgb(Lab c)
    {
        float l_ = c.L + 0.3963377774f * c.a + 0.2158037573f * c.b;
        float m_ = c.L - 0.1055613458f * c.a - 0.0638541728f * c.b;
        float s_ = c.L - 0.0894841775f * c.a - 1.2914855480f * c.b;

        float l = l_ * l_ * l_;
        float m = m_ * m_ * m_;
        float s = s_ * s_ * s_;

        return new(
            +4.0767416621f * l - 3.3077115913f * m + 0.2309699292f * s,
            -1.2684380046f * l + 2.6097574011f * m - 0.3413193965f * s,
            -0.0041960863f * l - 0.7034186147f * m + 1.7076147010f * s
        );
    }

    // Finds the maximum saturation possible for a given hue that fits in sRGB
    // Saturation here is defined as S = C/L
    // a and b must be normalized so a^2 + b^2 == 1
    static float compute_max_saturation(float a, float b)
    {
        // Max saturation will be when one of r, g or b goes below zero.

        // Select different coefficients depending on which component goes below zero first
        float k0,
            k1,
            k2,
            k3,
            k4,
            wl,
            wm,
            ws;

        if (-1.88170328f * a - 0.80936493f * b > 1)
        {
            // Red component
            k0 = +1.19086277f;
            k1 = +1.76576728f;
            k2 = +0.59662641f;
            k3 = +0.75515197f;
            k4 = +0.56771245f;
            wl = +4.0767416621f;
            wm = -3.3077115913f;
            ws = +0.2309699292f;
        }
        else if (1.81444104f * a - 1.19445276f * b > 1)
        {
            // Green component
            k0 = +0.73956515f;
            k1 = -0.45954404f;
            k2 = +0.08285427f;
            k3 = +0.12541070f;
            k4 = +0.14503204f;
            wl = -1.2684380046f;
            wm = +2.6097574011f;
            ws = -0.3413193965f;
        }
        else
        {
            // Blue component
            k0 = +1.35733652f;
            k1 = -0.00915799f;
            k2 = -1.15130210f;
            k3 = -0.50559606f;
            k4 = +0.00692167f;
            wl = -0.0041960863f;
            wm = -0.7034186147f;
            ws = +1.7076147010f;
        }

        // Approximate max saturation using a polynomial:
        float S = k0 + k1 * a + k2 * b + k3 * a * a + k4 * a * b;

        // Do one step Halley's method to get closer
        // this gives an error less than 10e6, except for some blue hues where the dS/dh is close to infinite
        // this should be sufficient for most applications, otherwise do two/three steps

        float k_l = +0.3963377774f * a + 0.2158037573f * b;
        float k_m = -0.1055613458f * a - 0.0638541728f * b;
        float k_s = -0.0894841775f * a - 1.2914855480f * b;

        {
            float l_ = 1f + S * k_l;
            float m_ = 1f + S * k_m;
            float s_ = 1f + S * k_s;

            float l = l_ * l_ * l_;
            float m = m_ * m_ * m_;
            float s = s_ * s_ * s_;

            float l_dS = 3f * k_l * l_ * l_;
            float m_dS = 3f * k_m * m_ * m_;
            float s_dS = 3f * k_s * s_ * s_;

            float l_dS2 = 6f * k_l * k_l * l_;
            float m_dS2 = 6f * k_m * k_m * m_;
            float s_dS2 = 6f * k_s * k_s * s_;

            float f = wl * l + wm * m + ws * s;
            float f1 = wl * l_dS + wm * m_dS + ws * s_dS;
            float f2 = wl * l_dS2 + wm * m_dS2 + ws * s_dS2;

            S = S - f * f1 / (f1 * f1 - 0.5f * f * f2);
        }

        return S;
    }

    // finds L_cusp and C_cusp for a given hue
    // a and b must be normalized so a^2 + b^2 == 1
    static LC find_cusp(float a, float b)
    {
        // First, find the maximum saturation (saturation S = C/L)
        float S_cusp = compute_max_saturation(a, b);

        // Convert to linear sRGB to find the first point where at least one of r,g or b >= 1:
        RGB rgb_at_max = oklab_to_linear_srgb(new(1, S_cusp * a, S_cusp * b));
        float L_cusp = MathF.Cbrt(
            1f / MathF.Max(MathF.Max(rgb_at_max.r, rgb_at_max.g), rgb_at_max.b)
        );
        float C_cusp = L_cusp * S_cusp;

        return new(L_cusp, C_cusp);
    }

    // Finds intersection of the line defined by
    // L = L0 * (1 - t) + t * L1;
    // C = t * C1;
    // a and b must be normalized so a^2 + b^2 == 1
    static float find_gamut_intersection(float a, float b, float L1, float C1, float L0, LC cusp)
    {
        // Find the intersection for upper and lower half seprately
        float t;
        if (((L1 - L0) * cusp.C - (cusp.L - L0) * C1) <= 0f)
        {
            // Lower half

            t = cusp.C * L0 / (C1 * cusp.L + cusp.C * (L0 - L1));
        }
        else
        {
            // Upper half

            // First intersect with triangle
            t = cusp.C * (L0 - 1f) / (C1 * (cusp.L - 1f) + cusp.C * (L0 - L1));

            // Then one step Halley's method
            {
                float dL = L1 - L0;
                float dC = C1;

                float k_l = +0.3963377774f * a + 0.2158037573f * b;
                float k_m = -0.1055613458f * a - 0.0638541728f * b;
                float k_s = -0.0894841775f * a - 1.2914855480f * b;

                float l_dt = dL + dC * k_l;
                float m_dt = dL + dC * k_m;
                float s_dt = dL + dC * k_s;

                // If higher accuracy is required, 2 or 3 iterations of the following block can be used:
                {
                    float L = L0 * (1f - t) + t * L1;
                    float C = t * C1;

                    float l_ = L + C * k_l;
                    float m_ = L + C * k_m;
                    float s_ = L + C * k_s;

                    float l = l_ * l_ * l_;
                    float m = m_ * m_ * m_;
                    float s = s_ * s_ * s_;

                    float ldt = 3 * l_dt * l_ * l_;
                    float mdt = 3 * m_dt * m_ * m_;
                    float sdt = 3 * s_dt * s_ * s_;

                    float ldt2 = 6 * l_dt * l_dt * l_;
                    float mdt2 = 6 * m_dt * m_dt * m_;
                    float sdt2 = 6 * s_dt * s_dt * s_;

                    float r = 4.0767416621f * l - 3.3077115913f * m + 0.2309699292f * s - 1;
                    float r1 = 4.0767416621f * ldt - 3.3077115913f * mdt + 0.2309699292f * sdt;
                    float r2 = 4.0767416621f * ldt2 - 3.3077115913f * mdt2 + 0.2309699292f * sdt2;

                    float u_r = r1 / (r1 * r1 - 0.5f * r * r2);
                    float t_r = -r * u_r;

                    float g = -1.2684380046f * l + 2.6097574011f * m - 0.3413193965f * s - 1;
                    float g1 = -1.2684380046f * ldt + 2.6097574011f * mdt - 0.3413193965f * sdt;
                    float g2 = -1.2684380046f * ldt2 + 2.6097574011f * mdt2 - 0.3413193965f * sdt2;

                    float u_g = g1 / (g1 * g1 - 0.5f * g * g2);
                    float t_g = -g * u_g;

                    float blue = -0.0041960863f * l - 0.7034186147f * m + 1.7076147010f * s - 1;
                    float b1 = -0.0041960863f * ldt - 0.7034186147f * mdt + 1.7076147010f * sdt;
                    float b2 = -0.0041960863f * ldt2 - 0.7034186147f * mdt2 + 1.7076147010f * sdt2;

                    float u_b = b1 / (b1 * b1 - 0.5f * b * b2);
                    float t_b = -blue * u_b;

                    t_r = u_r >= 0f ? t_r : float.MaxValue;
                    t_g = u_g >= 0f ? t_g : float.MaxValue;
                    t_b = u_b >= 0f ? t_b : float.MaxValue;

                    t += MathF.Min(t_r, MathF.Min(t_g, t_b));
                }
            }
        }

        return t;
    }

    static float toe(float x)
    {
        const float k_1 = 0.206f;
        const float k_2 = 0.03f;
        const float k_3 = (1f + k_1) / (1f + k_2);
        return 0.5f
            * (k_3 * x - k_1 + MathF.Sqrt((k_3 * x - k_1) * (k_3 * x - k_1) + 4 * k_2 * k_3 * x));
    }

    static float toe_inv(float x)
    {
        const float k_1 = 0.206f;
        const float k_2 = 0.03f;
        const float k_3 = (1f + k_1) / (1f + k_2);
        return (x * x + k_1 * x) / (k_3 * (x + k_2));
    }

    static ST to_ST(LC cusp)
    {
        float L = cusp.L;
        float C = cusp.C;
        return new(C / L, C / (1 - L));
    }

    // Returns a smooth approximation of the location of the cusp
    // This polynomial was created by an optimization process
    // It has been designed so that S_mid < S_max and T_mid < T_max
    static ST get_ST_mid(float a_, float b_)
    {
        float S =
            0.11516993f
            + 1f
                / (
                    +7.44778970f
                    + 4.15901240f * b_
                    + a_
                        * (
                            -2.19557347f
                            + 1.75198401f * b_
                            + a_
                                * (
                                    -2.13704948f
                                    - 10.02301043f * b_
                                    + a_ * (-4.24894561f + 5.38770819f * b_ + 4.69891013f * a_)
                                )
                        )
                );

        float T =
            0.11239642f
            + 1f
                / (
                    +1.61320320f
                    - 0.68124379f * b_
                    + a_
                        * (
                            +0.40370612f
                            + 0.90148123f * b_
                            + a_
                                * (
                                    -0.27087943f
                                    + 0.61223990f * b_
                                    + a_ * (+0.00299215f - 0.45399568f * b_ - 0.14661872f * a_)
                                )
                        )
                );

        return new(S, T);
    }

    static Cs get_Cs(float L, float a_, float b_, LC cusp, ST ST_mid)
    {

        float C_max = find_gamut_intersection(a_, b_, L, 1, L, cusp);
        ST ST_max = to_ST(cusp);

        // Scale factor to compensate for the curved part of gamut shape:
        float k = C_max / MathF.Min((L * ST_max.S), (1 - L) * ST_max.T);

        float C_mid;
        {
            // Use a soft minimum function, instead of a sharp triangle shape to get a smooth value for chroma.
            float C_a = L * ST_mid.S;
            float C_b = (1f - L) * ST_mid.T;
            C_mid =
                0.9f
                * k
                * MathF.Sqrt(
                    MathF.Sqrt(1f / (1f / (C_a * C_a * C_a * C_a) + 1f / (C_b * C_b * C_b * C_b)))
                );
        }

        float C_0;
        {
            // for C_0, the shape is independent of hue, so ST are constant. Values picked to roughly be the average values of ST.
            float C_a = L * 0.4f;
            float C_b = (1f - L) * 0.8f;

            // Use a soft minimum function, instead of a sharp triangle shape to get a smooth value for chroma.
            C_0 = MathF.Sqrt(1f / (1f / (C_a * C_a) + 1f / (C_b * C_b)));
        }

        return new(C_0, C_mid, C_max);
    }

    // Reuse the gamut boundary for samples along the same hue or saturation ramp.
    internal readonly struct Hue
    {
        private readonly float _a, _b;
        private readonly LC _cusp;
        private readonly ST _mid;

        internal Hue(float turns)
        {
            (_b, _a) = MathF.SinCos(2f * MathF.PI * turns);
            _cusp = find_cusp(_a, _b);
            _mid = get_ST_mid(_a, _b);
        }

        internal SaturationRamp AtLightness(float l)
        {
            if (l is 0 or 1) return new(l, 0, 0, 0, 0, 0);
            float L = toe_inv(l);
            Cs cs = get_Cs(L, _a, _b, _cusp, _mid);
            return new(L, _a, _b, cs.C_0, cs.C_mid, cs.C_max);
        }
    }

    internal readonly struct SaturationRamp(float L, float a, float b, float C_0, float C_mid, float C_max)
    {
        internal RGB LinearRgb(float s)
        {
            if (L is 0 or 1) return new(L, L, L);
            float mid = 0.8f;
            float mid_inv = 1.25f;

            float C,
                t,
                k_0,
                k_1,
                k_2;

            if (s < mid)
            {
                t = mid_inv * s;

                k_1 = mid * C_0;
                k_2 = (1f - k_1 / C_mid);

                C = t * k_1 / (1f - k_2 * t);
            }
            else
            {
                t = (s - mid) / (1 - mid);

                k_0 = C_mid;
                k_1 = (1f - mid) * C_mid * C_mid * mid_inv * mid_inv / C_0;
                k_2 = (1f - (k_1) / (C_max - C_mid));

                C = k_0 + t * k_1 / (1f - k_2 * t);
            }
            return oklab_to_linear_srgb(new(L, C * a, C * b));
        }
    }

    internal static RGB ToSrgb(HSL hsl)
    {
        if (hsl.l is 0 or 1) return new(hsl.l, hsl.l, hsl.l);
        RGB rgb = new Hue(hsl.h).AtLightness(hsl.l).LinearRgb(hsl.s);
        return new(Encode(rgb.r), Encode(rgb.g), Encode(rgb.b));
    }

    internal static HSL FromSrgb(RGB rgb)
    {
        // Fixes some precision errors.
        if (rgb.r == rgb.g && rgb.r == rgb.b)
        {
            return new(0, 0, toe(MathF.Cbrt(Decode(rgb.r))));
        }

        Lab lab = linear_srgb_to_oklab(new(Decode(rgb.r), Decode(rgb.g), Decode(rgb.b)));

        float C = MathF.Sqrt(lab.a * lab.a + lab.b * lab.b);
        float a_ = lab.a / C;
        float b_ = lab.b / C;

        float L = lab.L;
        float h = 0.5f + 0.5f * MathF.Atan2(-lab.b, -lab.a) / MathF.PI;

        Cs cs = get_Cs(L, a_, b_, find_cusp(a_, b_), get_ST_mid(a_, b_));
        float C_0 = cs.C_0;
        float C_mid = cs.C_mid;
        float C_max = cs.C_max;

        // Inverse of the interpolation in okhsl_to_srgb:

        float mid = 0.8f;
        float mid_inv = 1.25f;

        float s;
        if (C < C_mid)
        {
            float k_1 = mid * C_0;
            float k_2 = (1f - k_1 / C_mid);

            float t = C / (k_1 + k_2 * C);
            s = t * mid;
        }
        else
        {
            float k_0 = C_mid;
            float k_1 = (1f - mid) * C_mid * C_mid * mid_inv * mid_inv / C_0;
            float k_2 = (1f - (k_1) / (C_max - C_mid));

            float t = (C - k_0) / (k_1 + k_2 * (C - k_0));
            s = mid + (1f - mid) * t;
        }

        float l = toe(L);
        return new(h, s, l);
    }
}
