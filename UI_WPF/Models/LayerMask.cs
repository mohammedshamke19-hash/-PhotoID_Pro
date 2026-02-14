using SkiaSharp;
using System;
using System.IO;

namespace UI_WPF.Models
{
    /// <summary>
    /// قناع الطبقة لإخفاء أجزاء من الصورة
    /// Layer Mask for hiding parts of the image
    /// </summary>
    public class LayerMask : IDisposable
    {
        /// <summary>صورة القناع / Mask Image</summary>
        public SKBitmap? MaskImage { get; set; }

        /// <summary>هل القناع مفعل / Is Mask Enabled</summary>
        public bool IsEnabled { get; set; } = true;

        /// <summary>وضع القناع / Mask Mode</summary>
        public MaskMode Mode { get; set; } = MaskMode.Grayscale;

        /// <summary>معكوس القناع / Invert Mask</summary>
        public bool IsInverted { get; set; } = false;

        /// <summary>درجة حرية القناع / Mask Feather</summary>
        public int FeatherRadius { get; set; } = 0;

        /// <summary>
        /// إنشاء قناع جديد
        /// Create New Mask
        /// </summary>
        public LayerMask(int width, int height)
        {
            // إنشاء قناع أبيض (مرئي تماماً)
            MaskImage = new SKBitmap(width, height, SKColorType.Gray8, SKAlphaType.Opaque);
            using (var canvas = new SKCanvas(MaskImage))
            {
                canvas.Clear(SKColors.White); // أبيض = مرئي
            }
        }

        /// <summary>
        /// إنشاء قناع من صورة موجودة
        /// Create Mask from Existing Image
        /// </summary>
        public LayerMask(SKBitmap maskImage)
        {
            if (maskImage == null)
                throw new ArgumentNullException(nameof(maskImage));

            MaskImage = maskImage.Copy();
        }

        /// <summary>
        /// الحصول على قيمة الشفافية للنقطة
        /// Get Opacity Value for Point
        /// </summary>
        public byte GetMaskValue(int x, int y)
        {
            if (MaskImage == null || !IsEnabled)
                return 255;

            if (x < 0 || y < 0 || x >= MaskImage.Width || y >= MaskImage.Height)
                return IsInverted ? (byte)0 : (byte)255;

            var color = MaskImage.GetPixel(x, y);
            byte value = color.Red; // في صورة رمادية، R=G=B

            return IsInverted ? (byte)(255 - value) : (byte)color.Red;
        }

        /// <summary>
        /// ملء القناع بلون
        /// Fill Mask with Color
        /// </summary>
        public void Fill(SKColor color)
        {
            if (MaskImage == null)
                return;

            using (var canvas = new SKCanvas(MaskImage))
            {
                canvas.Clear(color);
            }
        }

        /// <summary>
        /// تطبيق التدرج على القناع
        /// Apply Gradient to Mask
        /// </summary>
        public void ApplyGradient(SKPoint start, SKPoint end, SKColor startColor, SKColor endColor)
        {
            if (MaskImage == null)
                return;

            var shader = SKShader.CreateLinearGradient(start, end, 
                new[] { startColor, endColor }, null, SKShaderTileMode.Clamp);

            using (var paint = new SKPaint { Shader = shader })
            using (var canvas = new SKCanvas(MaskImage))
            {
                canvas.DrawRect(new SKRect(0, 0, MaskImage.Width, MaskImage.Height), paint);
            }
        }

        /// <summary>
        /// تطبيق التمويه على القناع
        /// Apply Blur to Mask
        /// </summary>
        public void ApplyBlur(int radius)
        {
            if (MaskImage == null || radius <= 0)
                return;

            var blurred = MaskImage.Copy();
            using (var canvas = new SKCanvas(blurred))
            using (var paint = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(radius, radius) })
            {
                canvas.DrawBitmap(MaskImage, 0, 0, paint);
            }

            MaskImage.Dispose();
            MaskImage = blurred;
        }

        /// <summary>
        /// نسخ القناع
        /// Clone Mask
        /// </summary>
        public LayerMask Clone()
        {
            var cloned = new LayerMask(MaskImage?.Copy() ?? throw new InvalidOperationException())
            {
                IsEnabled = IsEnabled,
                Mode = Mode,
                IsInverted = IsInverted,
                FeatherRadius = FeatherRadius
            };
            return cloned;
        }

        /// <summary>
        /// تحرير الذاكرة
        /// Dispose Resources
        /// </summary>
        public void Dispose()
        {
            MaskImage?.Dispose();
            MaskImage = null;
        }
    }

    /// <summary>
    /// أنواع قنوات الالقناع
    /// Mask Modes
    /// </summary>
    public enum MaskMode
    {
        /// <summary>رمادي / Grayscale</summary>
        Grayscale = 0,

        /// <summary>ثنائي / Binary (أبيض/أسود فقط)</summary>
        Binary = 1,

        /// <summary>ألفا / Alpha Channel</summary>
        Alpha = 2,

        /// <summary>تدرج / Gradient</summary>
        Gradient = 3
    }
}
