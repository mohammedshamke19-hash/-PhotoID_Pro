using System;
using System.Collections.Generic;
using System.Linq;
using SkiaSharp;
using Serilog;

namespace UI_WPF.Services;

/// <summary>
/// محرر الطبقات (LayerRenderer) — فئة ثابتة لرسم وتجميع الطبقات على Canvas
/// توفر وظائف متقدمة لرسم طبقات متعددة مع دعم الشفافية وأوضاع الدمج
/// </summary>
public static class LayerRenderer
{
    /// <summary>
    /// رسم جميع الطبقات على Canvas بترتيب من الأسفل إلى الأعلى
    /// تفحص فقط الطبقات المرئية (IsVisible = true) وتطبق الشفافية بشكل صحيح
    /// </summary>
    public static void RenderLayersToCanvas(SKCanvas canvas, IList<UI_WPF.Models.PhotoLayer> layers, SKImageInfo canvasInfo)
    {
        if (canvas == null)
        {
            Log.Warning("محرر الطبقات: Canvas فارغ (null) — تم تخطي الرسم");
            return;
        }

        if (layers == null || layers.Count == 0)
        {
            Log.Debug("محرر الطبقات: قائمة الطبقات فارغة");
            return;
        }

        try
        {
            canvas.Save();

            var clipRect = SKRect.Create(canvasInfo.Width, canvasInfo.Height);
            canvas.ClipRect(clipRect);

            // رسم الطبقات من الأسفل للأعلى
            for (int i = 0; i < layers.Count; i++)
            {
                var layer = layers[i];

                if (!layer.IsVisible)
                    continue;

                var bitmap = layer.GetImage();
                if (bitmap == null)
                    continue;

                RenderSingleLayer(canvas, layer, bitmap, canvasInfo);
            }

            canvas.Restore();

            Log.Debug("محرر الطبقات: تم رسم {Count} طبقات بنجاح", layers.Count(l => l.IsVisible));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "محرر الطبقات: خطأ أثناء رسم الطبقات");
        }
    }

    /// <summary>
    /// دمج جميع الطبقات المرئية في صورة واحدة مع خلفية محددة
    /// </summary>
    public static SKBitmap FlattenLayers(
        IList<UI_WPF.Models.PhotoLayer> layers,
        SKColor backgroundColor,
        int width,
        int height)
    {
        if (layers == null || layers.Count == 0)
        {
            Log.Warning("محرر الطبقات: قائمة الطبقات فارغة - إنشاء صورة فارغة");
            layers = [];
        }

        if (width < 1 || height < 1)
        {
            Log.Error("محرر الطبقات: أبعاد غير صالحة (العرض: {Width}, الارتفاع: {Height})", width, height);
            throw new ArgumentException("يجب أن يكون العرض والارتفاع أكبر من 0");
        }

        try
        {
            var imageInfo = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
            var resultBitmap = new SKBitmap(imageInfo);

            using (var canvas = new SKCanvas(resultBitmap))
            {
                canvas.Clear(backgroundColor);
                var canvasInfo = resultBitmap.Info;
                RenderLayersToCanvas(canvas, layers.ToList(), canvasInfo);
            }

            Log.Debug("محرر الطبقات: تم دمج {Count} طبقة بنجاح ({Width}x{Height})", 
                layers.Count, width, height);
            return resultBitmap;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "محرر الطبقات: خطأ أثناء دمج الطبقات");
            throw;
        }
    }

    /// <summary>
    /// رسم خطوط إرشادية على Canvas لمساعدة المستخدم في محاذاة الوجه
    /// </summary>
    public static void DrawGuideLines(SKCanvas canvas, int width, int height, SKColor color)
    {
        if (canvas == null)
        {
            Log.Warning("محرر الطبقات: لا يمكن رسم الخطوط الإرشادية - Canvas فارغ");
            return;
        }

        if (width < 1 || height < 1)
        {
            Log.Warning("محرر الطبقات: أبعاد غير صالحة للخطوط الإرشادية");
            return;
        }

        try
        {
            using (var paint = new SKPaint())
            {
                paint.Color = color;
                paint.StrokeWidth = 2f;
                paint.IsAntialias = true;
                paint.Style = SKPaintStyle.Stroke;

                float centerX = width / 2f;
                float centerY = height / 2f;
                float thirdHeight = height / 3f;
                float thirdWidth = width / 3f;

                // خطوط الثلثين
                canvas.DrawLine(thirdWidth, 0, thirdWidth, height, paint);
                canvas.DrawLine(thirdWidth * 2, 0, thirdWidth * 2, height, paint);
                canvas.DrawLine(0, thirdHeight, width, thirdHeight, paint);
                canvas.DrawLine(0, thirdHeight * 2, width, thirdHeight * 2, paint);

                // خطوط مركزية
                canvas.DrawLine(centerX, 0, centerX, height, paint);
                canvas.DrawLine(0, centerY, width, centerY, paint);

                // مناطق الوجه
                float eyeRegionTop = thirdHeight * 0.8f;
                float eyeRegionBottom = thirdHeight * 1.6f;
                float chinRegionTop = thirdHeight * 2.2f;
                float foreheadRegion = thirdHeight * 0.4f;

                paint.StrokeWidth = 1.5f;
                paint.Color = new SKColor(color.Red, color.Green, color.Blue, 128);
                
                canvas.DrawLine(0, eyeRegionTop, width, eyeRegionTop, paint);
                canvas.DrawLine(0, eyeRegionBottom, width, eyeRegionBottom, paint);
                canvas.DrawLine(0, chinRegionTop, width, chinRegionTop, paint);
                canvas.DrawLine(0, foreheadRegion, width, foreheadRegion, paint);

                Log.Debug("محرر الطبقات: تم رسم الخطوط الإرشادية بنجاح ({Width}x{Height})", width, height);
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "محرر الطبقات: خطأ أثناء رسم الخطوط الإرشادية");
        }
    }

    /// <summary>
    /// رسم طبقة واحدة على Canvas مع تطبيق الشفافية
    /// </summary>
    private static void RenderSingleLayer(
        SKCanvas canvas,
        UI_WPF.Models.PhotoLayer layer,
        SKBitmap image,
        SKImageInfo canvasInfo)
    {
        try
        {
            using (var paint = new SKPaint())
            {
                float opacity = Math.Clamp(layer.Opacity, 0f, 1f);
                paint.Color = paint.Color.WithAlpha((byte)(opacity * 255));
                paint.IsAntialias = true;

                var destRect = new SKRect(0, 0, layer.Width, layer.Height);
                canvas.DrawBitmap(image, destRect, paint);

                Log.Debug("محرر الطبقات: تم رسم طبقة بشفافية {Opacity}%", opacity * 100);
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "محرر الطبقات: خطأ أثناء رسم طبقة واحدة");
        }
    }
}
