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

namespace Ciallo.Widget;

// Forward OKHSL only. This is the constant-lightness slice of the conversion in Misc/Okhsl.cs.
internal static class PickerOkhslShader
{
    internal const string Source = """
        uniform float value;

        const float3 red   = float3( 4.0767416621, -3.3077115913,  0.2309699292);
        const float3 green = float3(-1.2684380046,  2.6097574011, -0.3413193965);
        const float3 blue  = float3(-0.0041960863, -0.7034186147,  1.7076147010);
        float3 rgb(float3 lms) { return float3(dot(red, lms), dot(green, lms), dot(blue, lms)); }
        float3 cube(float3 x) { return x*x*x; }

        float2 cusp(float a, float b, float3 k) {
            float S;
            float3 w;
            if (-1.88170328*a - 0.80936493*b > 1) {
                S = 1.19086277 + 1.76576728*a + 0.59662641*b + 0.75515197*a*a + 0.56771245*a*b;
                w = red;
            } else if (1.81444104*a - 1.19445276*b > 1) {
                S = 0.73956515 - 0.45954404*a + 0.08285427*b + 0.12541070*a*a + 0.14503204*a*b;
                w = green;
            } else {
                S = 1.35733652 - 0.00915799*a - 1.15130210*b - 0.50559606*a*a + 0.00692167*a*b;
                w = blue;
            }
            float3 q = 1 + S*k;
            float f = dot(w, cube(q)), d = dot(w, 3*k*q*q), dd = dot(w, 6*k*k*q);
            S -= f*d / (d*d - 0.5*f*dd);
            float3 peak = rgb(cube(1 + S*k));
            float L = pow(1 / max(peak.r, max(peak.g, peak.b)), 1./3.);
            return float2(L, L*S);
        }

        float midS(float a, float b) {
            return 0.11516993 + 1 / (7.44778970 + 4.15901240*b + a*(-2.19557347 + 1.75198401*b
                + a*(-2.13704948 - 10.02301043*b + a*(-4.24894561 + 5.38770819*b + 4.69891013*a))));
        }
        float midT(float a, float b) {
            return 0.11239642 + 1 / (1.61320320 - 0.68124379*b + a*(0.40370612 + 0.90148123*b
                + a*(-0.27087943 + 0.61223990*b + a*(0.00299215 - 0.45399568*b - 0.14661872*a))));
        }
        float advance(float f, float d, float dd) {
            float u = d / (d*d - 0.5*f*dd);
            return u >= 0 ? -f*u : 1e20;
        }
        float chroma(float L, float a, float b, float s, float3 k) {
            float2 lc = cusp(a, b, k);
            float triangle = min(L*lc.y/lc.x, (1-L)*lc.y/(1-lc.x));
            float cMax = triangle;
            if (L > lc.x) {
                float3 q = L + k*triangle;
                float3 f = rgb(cube(q)) - 1, d = rgb(3*k*q*q), dd = rgb(6*k*k*q);
                cMax += min(advance(f.r,d.r,dd.r), min(advance(f.g,d.g,dd.g), advance(f.b,d.b,dd.b)));
            }
            if (s == 1) return cMax;
            float ca = L*midS(a,b), cb = (1-L)*midT(a,b);
            float t = min(ca,cb)/max(ca,cb);
            float cMid = 0.9*(cMax/triangle)*min(ca,cb)/sqrt(sqrt(1+t*t*t*t));
            ca = 0.4*L; cb = 0.8*(1-L);
            float c0 = ca*cb / sqrt(ca*ca + cb*cb);
            if (s < 0.8) {
                t = s*1.25;
                float k1 = 0.8*c0;
                return t*k1 / (1-(1-k1/cMid)*t);
            }
            t = (s-0.8)*5;
            float k1 = 0.3125*cMid*cMid/c0;
            return cMid + t*k1 / (1-(1-k1/(cMax-cMid))*t);
        }

        // Emit the same sRGB-encoded channels as the color readout, including on untagged UI surfaces.
        float encode(float v) {
            v = saturate(v);
            return v <= 0.0031308 ? 12.92*v : 1.055*pow(v, 1./2.4) - 0.055;
        }

        half4 main(float2 p) {
            if (value <= 0 || value >= 1) return half4(value, value, value, 1);
            float L = (value*value + 0.206*value) / ((1.206/1.03)*(value+0.03));
            float radius = length(p);
            float3 linear = float3(L*L*L);
            if (radius > 0) {
                float2 h = p/radius;
                float3 k = h.x*float3(0.3963377774, -0.1055613458, -0.0894841775)
                         + h.y*float3(0.2158037573, -0.0638541728, -1.2914855480);
                float C = chroma(L, h.x, h.y, min(radius,1.0), k);
                linear = rgb(cube(L + C*k));
            }
            return half4(encode(linear.r), encode(linear.g), encode(linear.b), 1);
        }
        """;
}
