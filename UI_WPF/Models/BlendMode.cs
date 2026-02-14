using SkiaSharp;
using System.Collections.Generic;

namespace UI_WPF.Models
{
    /// <summary>
    /// أنماط الدمج المتقدمة للطبقات
    /// Advanced Blend Modes for Layers
    /// </summary>
    public enum BlendMode
    {
        /// <summary>البريطاني / Normal</summary>
        Normal = 0,

        /// <summary>اضرب / Multiply - يضاعف الألوان</summary>
        Multiply = 1,

        /// <summary>شاشة / Screen - يعكس الضرب</summary>
        Screen = 2,

        /// <summary>تراكب / Overlay - مزيج من Multiply و Screen</summary>
        Overlay = 3,

        /// <summary>إضافة / Add - إضافة قيم الألوان</summary>
        Add = 4,

        /// <summary>اطرح / Subtract - طرح قيم الألوان</summary>
        Subtract = 5,

        /// <summary>غمق / Darken - الاحتفاظ بأغمق لون</summary>
        Darken = 6,

        /// <summary>إضاءة / Lighten - الاحتفاظ بأفتح لون</summary>
        Lighten = 7,

        /// <summary>اختلاف / Difference - الفرق بين الألوان</summary>
        Difference = 8,

        /// <summary>عكس / Exclusion - مشابه للاختلاف لكن أقل جراءة</summary>
        Exclusion = 9,

        /// <summary>حرق اللون / ColorBurn</summary>
        ColorBurn = 10,

        /// <summary>تجاوز اللون / ColorDodge</summary>
        ColorDodge = 11,

        /// <summary>ضوء ناعم / SoftLight</summary>
        SoftLight = 12,

        /// <summary>ضوء قاسي / HardLight</summary>
        HardLight = 13,

        /// <summary>فريق الظل / Shadow</summary>
        Shadow = 14,

        /// <summary>هيلايت / Highlight</summary>
        Highlight = 15
    }

    /// <summary>
    /// محرك حساب أنماط الدمج
    /// Blend Mode Calculation Engine
    /// </summary>
    public static class BlendModeCalculator
    {
        /// <summary>
        /// دمج لونين باستخدام نمط الدمج المحدد
        /// Blend two colors using specified blend mode
        /// </summary>
        public static SKColor BlendColors(SKColor background, SKColor foreground, BlendMode mode, byte opacity = 255)
        {
            if (mode == BlendMode.Normal)
                return AlphaBlend(background, foreground, opacity);

            var c1 = foreground;
            var c2 = background;
            byte outR = 0, outG = 0, outB = 0, outA = 255;

            // تحويل إلى 0-1
            float f_r = c1.Red / 255f, f_g = c1.Green / 255f, f_b = c1.Blue / 255f;
            float b_r = c2.Red / 255f, b_g = c2.Green / 255f, b_b = c2.Blue / 255f;

            float result_r = 0, result_g = 0, result_b = 0;

            switch (mode)
            {
                case BlendMode.Multiply:
                    result_r = f_r * b_r;
                    result_g = f_g * b_g;
                    result_b = f_b * b_b;
                    break;

                case BlendMode.Screen:
                    result_r = 1 - (1 - f_r) * (1 - b_r);
                    result_g = 1 - (1 - f_g) * (1 - b_g);
                    result_b = 1 - (1 - f_b) * (1 - b_b);
                    break;

                case BlendMode.Overlay:
                    result_r = OverlayBlend(b_r, f_r);
                    result_g = OverlayBlend(b_g, f_g);
                    result_b = OverlayBlend(b_b, f_b);
                    break;

                case BlendMode.Add:
                    result_r = System.Math.Min(f_r + b_r, 1);
                    result_g = System.Math.Min(f_g + b_g, 1);
                    result_b = System.Math.Min(f_b + b_b, 1);
                    break;

                case BlendMode.Subtract:
                    result_r = System.Math.Max(f_r + b_r - 1, 0);
                    result_g = System.Math.Max(f_g + b_g - 1, 0);
                    result_b = System.Math.Max(f_b + b_b - 1, 0);
                    break;

                case BlendMode.Darken:
                    result_r = System.Math.Min(f_r, b_r);
                    result_g = System.Math.Min(f_g, b_g);
                    result_b = System.Math.Min(f_b, b_b);
                    break;

                case BlendMode.Lighten:
                    result_r = System.Math.Max(f_r, b_r);
                    result_g = System.Math.Max(f_g, b_g);
                    result_b = System.Math.Max(f_b, b_b);
                    break;

                case BlendMode.Difference:
                    result_r = System.Math.Abs(f_r - b_r);
                    result_g = System.Math.Abs(f_g - b_g);
                    result_b = System.Math.Abs(f_b - b_b);
                    break;

                case BlendMode.Exclusion:
                    result_r = f_r + b_r - 2 * f_r * b_r;
                    result_g = f_g + b_g - 2 * f_g * b_g;
                    result_b = f_b + b_b - 2 * f_b * b_b;
                    break;

                case BlendMode.SoftLight:
                    result_r = SoftLightBlend(b_r, f_r);
                    result_g = SoftLightBlend(b_g, f_g);
                    result_b = SoftLightBlend(b_b, f_b);
                    break;

                case BlendMode.HardLight:
                    result_r = HardLightBlend(b_r, f_r);
                    result_g = HardLightBlend(b_g, f_g);
                    result_b = HardLightBlend(b_b, f_b);
                    break;

                default:
                    result_r = f_r;
                    result_g = f_g;
                    result_b = f_b;
                    break;
            }

            // تحويل من 0-1 إلى 0-255
            outR = (byte)(System.Math.Min(System.Math.Max(result_r, 0), 1) * 255);
            outG = (byte)(System.Math.Min(System.Math.Max(result_g, 0), 1) * 255);
            outB = (byte)(System.Math.Min(System.Math.Max(result_b, 0), 1) * 255);
            outA = (byte)((opacity / 255f) * 255);

            return new SKColor(outR, outG, outB, outA);
        }

        private static float OverlayBlend(float base_, float blend)
        {
            return base_ < 0.5f
                ? 2 * base_ * blend
                : 1 - 2 * (1 - base_) * (1 - blend);
        }

        private static float SoftLightBlend(float base_, float blend)
        {
            return blend < 0.5f
                ? base_ - (1 - 2 * blend) * base_ * (1 - base_)
                : base_ + (2 * blend - 1) * (Gamma(base_) - base_);
        }

        private static float HardLightBlend(float base_, float blend)
        {
            return blend < 0.5f
                ? 2 * base_ * blend
                : 1 - 2 * (1 - base_) * (1 - blend);
        }

        private static float Gamma(float value)
        {
            return value < 0.25f
                ? 7.7160493827160494f * value * value
                : 0.9038695460137605f * (float)System.Math.Sqrt(value) + 0.09613054398623947f;
        }

        private static SKColor AlphaBlend(SKColor background, SKColor foreground, byte opacity)
        {
            float alpha = opacity / 255f;
            float inv_alpha = 1 - alpha;

            byte r = (byte)(foreground.Red * alpha + background.Red * inv_alpha);
            byte g = (byte)(foreground.Green * alpha + background.Green * inv_alpha);
            byte b = (byte)(foreground.Blue * alpha + background.Blue * inv_alpha);

            return new SKColor(r, g, b);
        }

        /// <summary>
        /// الحصول على اسم الوضع
        /// Get Mode Name
        /// </summary>
        public static string GetModeName(BlendMode mode)
        {
            return mode switch
            {
                BlendMode.Normal => "عادي",
                BlendMode.Multiply => "اضرب",
                BlendMode.Screen => "شاشة",
                BlendMode.Overlay => "تراكب",
                BlendMode.Add => "إضافة",
                BlendMode.Subtract => "طرح",
                BlendMode.Darken => "غمق",
                BlendMode.Lighten => "إضاءة",
                BlendMode.Difference => "اختلاف",
                BlendMode.Exclusion => "عكس",
                BlendMode.ColorBurn => "حرق اللون",
                BlendMode.ColorDodge => "تجاوز اللون",
                BlendMode.SoftLight => "ضوء ناعم",
                BlendMode.HardLight => "ضوء قاسي",
                _ => mode.ToString()
            };
        }
    }
}
