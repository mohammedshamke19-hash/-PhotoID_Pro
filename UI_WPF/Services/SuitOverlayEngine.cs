using SkiaSharp;
using System;
using Serilog;
using UI_WPF.Models;

namespace UI_WPF.Services
{
    /// <summary>
    /// محرك رسم البدلات الرقمية مع الحسابات الفراغية
    /// Digital Suit Overlay Rendering Engine
    /// </summary>
    public class SuitOverlayEngine
    {
        private readonly ILogger _logger = Log.ForContext<SuitOverlayEngine>();

        /// <summary>
        /// رسم البدلة على الصورة مع محاذاة تلقائية
        /// Draw Suit on Image with Auto-Alignment
        /// </summary>
        public void DrawSuitOnCanvas(
            SKCanvas canvas,
            SKBitmap? suitBitmap,
            FaceLandmarks faceLandmarks,
            DigitalSuit suitConfig,
            float manualScaleAdjustment = 1.0f,
            float manualXOffset = 0f,
            float manualYOffset = 0f)
        {
            if (suitBitmap == null || !faceLandmarks.IsValid())
            {
                _logger.Warning("بيانات البدلة أو معالم الوجه غير صحيحة");
                return;
            }

            try
            {
                // 1️⃣ حساب حجم البدلة بناءً على عرض الوجه
                float eyeDistance = faceLandmarks.GetEyeDistance();
                float faceWidth = faceLandmarks.GetFaceWidth();
                
                // معادلة التكبير: S = (D_eyes × Scale Factor) / Reference Width
                float baseSuitWidth = (eyeDistance * suitConfig.DefaultScaleFactor) / suitConfig.ReferenceWidth;
                float finalSuitWidth = baseSuitWidth * manualScaleAdjustment * suitConfig.ReferenceWidth;
                float finalSuitHeight = (finalSuitWidth / suitBitmap.Width) * suitBitmap.Height;

                // 2️⃣ تحديد موضع البدلة
                float centerX = faceLandmarks.Nose.X + (manualXOffset * 10);
                float startX = centerX - (finalSuitWidth / 2f);
                
                // وضع البدلة أسفل الذقن مباشرة مع تداخل بسيط
                float chinY = faceLandmarks.Chin.Y;
                float startY = chinY - (finalSuitHeight * 0.15f) + (manualYOffset * 10);

                // تطبيق الإزاحات المرجعية من البدلة
                startX += (finalSuitWidth * suitConfig.PositionXOffset);
                startY += (finalSuitHeight * suitConfig.PositionYOffset);

                // 3️⃣ الرسم باستخدام SkiaSharp
                var destRect = new SKRect(startX, startY, startX + finalSuitWidth, startY + finalSuitHeight);
                
                using (var paint = new SKPaint
                {
                    IsAntialias = true,
                    FilterQuality = SKFilterQuality.High,
                    BlendMode = SKBlendMode.SrcOver
                })
                {
                    canvas.DrawBitmap(suitBitmap, destRect, paint);
                }

                _logger.Information(
                    "تم رسم البدلة: {SuitName} | الحجم: {Width}x{Height} | الموضع: ({X},{Y})",
                    suitConfig.Name, finalSuitWidth, finalSuitHeight, startX, startY);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "خطأ في رسم البدلة: {SuitName}", suitConfig.Name);
            }
        }

        /// <summary>
        /// حساب معامل التكبير الأمثل
        /// Calculate Optimal Scale Factor
        /// </summary>
        public float CalculateOptimalScale(FaceLandmarks faceLandmarks, DigitalSuit suitConfig)
        {
            if (!faceLandmarks.IsValid() || suitConfig.ReferenceWidth <= 0)
                return suitConfig.DefaultScaleFactor;

            float eyeDistance = faceLandmarks.GetEyeDistance();
            float targetWidth = eyeDistance * suitConfig.DefaultScaleFactor;
            return targetWidth / suitConfig.ReferenceWidth;
        }

        /// <summary>
        /// رسم معاينة البدلة على الصورة
        /// Preview Suit
        /// </summary>
        public SKBitmap? PreviewSuit(
            SKBitmap originalImage,
            SKBitmap suitBitmap,
            FaceLandmarks faceLandmarks,
            DigitalSuit suitConfig)
        {
            try
            {
                using (var surface = SKSurface.Create(new SKImageInfo(
                    originalImage.Width, originalImage.Height, SKColorType.Rgba8888)))
                {
                    var canvas = surface.Canvas;
                    
                    // رسم الصورة الأصلية
                    canvas.DrawBitmap(originalImage, 0, 0);

                    // رسم البدلة
                    DrawSuitOnCanvas(canvas, suitBitmap, faceLandmarks, suitConfig);

                    var image = surface.Snapshot();
                    return SKBitmap.FromImage(image);
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "خطأ في معاينة البدلة");
                return null;
            }
        }

        /// <summary>
        /// رسم شبكة محاذاة (للمساعدة في التموضع اليدوي)
        /// Draw Alignment Grid
        /// </summary>
        public void DrawAlignmentGrid(SKCanvas canvas, FaceLandmarks faceLandmarks)
        {
            using (var paint = new SKPaint { Color = SKColors.Red, StrokeWidth = 2, IsStroke = true })
            {
                // رسم دائرة حول الوجه
                float faceWidth = faceLandmarks.GetFaceWidth();
                float faceHeight = faceLandmarks.GetFaceHeight();
                
                var faceRect = new SKRect(
                    faceLandmarks.LeftEar.X,
                    (faceLandmarks.LeftEye.Y + faceLandmarks.RightEye.Y) / 2,
                    faceLandmarks.RightEar.X,
                    faceLandmarks.Mouth.Y);

                canvas.DrawRect(faceRect, paint);

                // رسم خط أفقي عند الذقن
                var chin = faceLandmarks.Chin;
                canvas.DrawLine(
                    faceLandmarks.LeftEar.X,
                    chin.Y,
                    faceLandmarks.RightEar.X,
                    chin.Y,
                    paint);
            }
        }

        /// <summary>
        /// تعديل موضع البدلة بالأسهم (للتحكم الدقيق)
        /// Adjust Suit Position Arrow Keys
        /// </summary>
        public (float X, float Y) AdjustPositionByArrows(
            float currentX,
            float currentY,
            ArrowDirection direction,
            float stepSize = 5f)
        {
            return direction switch
            {
                ArrowDirection.Up => (currentX, currentY - stepSize),
                ArrowDirection.Down => (currentX, currentY + stepSize),
                ArrowDirection.Left => (currentX - stepSize, currentY),
                ArrowDirection.Right => (currentX + stepSize, currentY),
                _ => (currentX, currentY)
            };
        }
    }

    /// <summary>
    /// اتجاهات الأسهم للتحكم الدقيق
    /// Arrow Directions for Fine Control
    /// </summary>
    public enum ArrowDirection
    {
        Up = 0,
        Down = 1,
        Left = 2,
        Right = 3
    }

    /// <summary>
    /// حالة تطبيق البدلة
    /// Suit Application State
    /// </summary>
    public class SuitApplicationState
    {
        /// <summary>البدلة المختارة / Selected Suit</summary>
        public DigitalSuit? CurrentSuit { get; set; }

        /// <summary>صورة البدلة المحملة / Loaded Suit Bitmap</summary>
        public SKBitmap? SuitBitmap { get; set; }

        /// <summary>معامل التكبير الحالي / Current Scale</summary>
        public float CurrentScale { get; set; } = 1.0f;

        /// <summary>الإزاحة الحالية X / Current X Offset</summary>
        public float CurrentXOffset { get; set; } = 0f;

        /// <summary>الإزاحة الحالية Y / Current Y Offset</summary>
        public float CurrentYOffset { get; set; } = 0f;

        /// <summary>هل البدلة مرئية / Is Visible</summary>
        public bool IsVisible { get; set; } = true;

        /// <summary>مستوى الشفافية / Opacity</summary>
        public byte Opacity { get; set; } = 255;

        /// <summary>
        /// إعادة تعيين الحالة
        /// Reset State
        /// </summary>
        public void Reset()
        {
            CurrentSuit = null;
            SuitBitmap?.Dispose();
            SuitBitmap = null;
            CurrentScale = 1.0f;
            CurrentXOffset = 0f;
            CurrentYOffset = 0f;
            IsVisible = true;
            Opacity = 255;
        }
    }
}
