using System;

namespace GlowDown
{
    // Builds the 5x5 colour matrix for the full-screen colour filter.
    // Windows applies it to row vectors: [r g b a 1] x M, so row 4 holds offsets.
    // Order: invert, then contrast (white level and saturation), then warmth and extra dim.
    static class ColorMath
    {
        public const double MinBrightness = -50, MaxBrightness = 100;

        public static float[] Identity()
        {
            var m = new float[25];
            for (int i = 0; i < 5; i++) m[i * 5 + i] = 1f;
            return m;
        }

        public static bool IsIdentity(float[] m)
        {
            for (int r = 0; r < 5; r++)
                for (int c = 0; c < 5; c++)
                    if (Math.Abs(m[r * 5 + c] - (r == c ? 1f : 0f)) > 1e-4f) return false;
            return true;
        }

        // How much the colour filter darkens for a brightness below 0 %:
        // 0 % -> 1.0 (no change), -50 % -> 0.25.
        public static double ExtraDimFactor(double brightness)
        {
            if (brightness >= 0) return 1.0;
            return 1.0 + 1.5 * Math.Max(MinBrightness, brightness) / 100.0;
        }

        // Contrast runs from -2 (Crisper) through 0 (Normal) to 2 (Softer).
        // Soft (positive) lowers the white level and mutes colours a little, for big white pages
        // that glow in the dark; it never lifts blacks, which would make an OLED's black areas glow.
        // Crisp (negative) steepens the tone line around a dark pivot: dark greys go towards black,
        // light greys towards white, so dim text separates from its background. Whites clip at 1
        // and near-blacks at 0, which costs photos some detail and costs text nothing.
        public const double MinContrast = -2, MaxContrast = 2, CrispPivot = 0.2;
        public static double WhiteLevel(double contrast) { return 1.0 - 0.10 * Clamp(contrast, 0, 2); }
        public static double Saturation(double contrast) { return 1.0 - 0.08 * Clamp(contrast, 0, 2); }
        // Slope of the tone line: 1 at Normal, 1.1 at Crisp, 1.2 at Crisper. Chosen so each step
        // changes dim text's contrast by about as much as each Soft step does, in the other direction:
        // grey text on dark grey reads 4.8, 5.7, 6.8, 7.9 and 9.3 to 1 from Softer to Crisper.
        public static double CrispSlope(double contrast)
        {
            return 1 + 0.1 * Clamp(-contrast, 0, 2);
        }

        // Channel multipliers for a colour temperature, scaled so 6500 K is neutral
        // and no channel exceeds 1 (warming only ever removes light).
        public static void WarmthGains(double kelvin, out double r, out double g, out double b)
        {
            if (kelvin <= 0 || kelvin >= 6500) { r = g = b = 1; return; }
            double r0, g0, b0, r1, g1, b1;
            Blackbody(kelvin, out r0, out g0, out b0);
            Blackbody(6500, out r1, out g1, out b1);
            r = r0 / r1; g = g0 / g1; b = b0 / b1;
            double max = Math.Max(r, Math.Max(g, b));
            r /= max; g /= max; b /= max;
        }

        // Approximate sRGB colour of a black body (Tanner Helland's fit), 0..1 per channel.
        static void Blackbody(double kelvin, out double r, out double g, out double b)
        {
            double t = Clamp(kelvin, 1000, 40000) / 100.0;
            r = t <= 66 ? 255 : 329.698727446 * Math.Pow(t - 60, -0.1332047592);
            g = t <= 66 ? 99.4708025861 * Math.Log(t) - 161.1195681661 : 288.1221695283 * Math.Pow(t - 60, -0.0755148492);
            b = t >= 66 ? 255 : t <= 19 ? 0 : 138.5177312231 * Math.Log(t - 10) - 305.0447927307;
            r = Clamp(r, 0, 255) / 255; g = Clamp(g, 0, 255) / 255; b = Clamp(b, 0, 255) / 255;
        }

        // invertAmount 0..1 blends towards a hue-preserving inversion, so invert can fade.
        public static float[] Build(double brightness, double kelvin, double contrast, double invertAmount)
        {
            double[] m = IdentityD();
            if (invertAmount > 0)
            {
                // Inverts lightness and keeps hues roughly where they were (white -> black, red stays reddish).
                double[] inv = {
                     1.0/3, -2.0/3, -2.0/3, 0, 0,
                    -2.0/3,  1.0/3, -2.0/3, 0, 0,
                    -2.0/3, -2.0/3,  1.0/3, 0, 0,
                     0,      0,      0,     1, 0,
                     1,      1,      1,     0, 1 };
                m = Lerp(m, inv, Clamp(invertAmount, 0, 1));
            }
            double s = Saturation(contrast);
            const double lr = 0.2126, lg = 0.7152, lb = 0.0722;
            double[] sat = {
                (1 - s) * lr + s, (1 - s) * lr,     (1 - s) * lr,     0, 0,
                (1 - s) * lg,     (1 - s) * lg + s, (1 - s) * lg,     0, 0,
                (1 - s) * lb,     (1 - s) * lb,     (1 - s) * lb + s, 0, 0,
                0, 0, 0, 1, 0,
                0, 0, 0, 0, 1 };
            m = Multiply(m, sat);

            double k0 = CrispSlope(contrast);
            if (k0 > 1)
            {
                double o = (1 - k0) * CrispPivot;
                double[] crisp = {
                    k0, 0, 0, 0, 0,
                    0, k0, 0, 0, 0,
                    0, 0, k0, 0, 0,
                    0, 0, 0, 1, 0,
                    o, o, o, 0, 1 };
                m = Multiply(m, crisp);
            }

            double wr, wg, wb;
            WarmthGains(kelvin, out wr, out wg, out wb);
            double k = ExtraDimFactor(brightness) * WhiteLevel(contrast);
            double[] scale = {
                k * wr, 0, 0, 0, 0,
                0, k * wg, 0, 0, 0,
                0, 0, k * wb, 0, 0,
                0, 0, 0, 1, 0,
                0, 0, 0, 0, 1 };
            m = Multiply(m, scale);

            var f = new float[25];
            for (int i = 0; i < 25; i++) f[i] = (float)m[i];
            return f;
        }

        // Relative light output of a look, for choosing the fade speed. The panel's
        // own scale is roughly perceptual, so this only needs to rank looks correctly.
        public static double Light(double brightness, double contrast)
        {
            double panel = 0.05 + 0.95 * Clamp(brightness, 0, 100) / 100.0;
            // Crisp brightens light greys a little; that counts as brighter for the fade speed.
            panel *= 1 + 0.1 * (CrispSlope(contrast) - 1);
            return panel * ExtraDimFactor(brightness) * WhiteLevel(contrast);
        }

        static double[] IdentityD()
        {
            var m = new double[25];
            for (int i = 0; i < 5; i++) m[i * 5 + i] = 1;
            return m;
        }

        static double[] Multiply(double[] a, double[] b)
        {
            var m = new double[25];
            for (int r = 0; r < 5; r++)
                for (int c = 0; c < 5; c++)
                {
                    double sum = 0;
                    for (int k = 0; k < 5; k++) sum += a[r * 5 + k] * b[k * 5 + c];
                    m[r * 5 + c] = sum;
                }
            return m;
        }

        static double[] Lerp(double[] a, double[] b, double t)
        {
            var m = new double[25];
            for (int i = 0; i < 25; i++) m[i] = a[i] + (b[i] - a[i]) * t;
            return m;
        }

        public static double Clamp(double v, double lo, double hi) { return v < lo ? lo : v > hi ? hi : v; }
    }
}
