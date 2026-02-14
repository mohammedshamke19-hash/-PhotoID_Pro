using SkiaSharp;
using System.Collections.Generic;
using Serilog;

namespace UI_WPF.Services
{
    /// <summary>
    /// محرك الرسم المتقدم للطبقات مع Blend Modes والماسكات
    /// Advanced Layer Rendering Engine with Blend Modes and Masks
    /// </summary>
    public class AdvancedLayerRenderer
    {
        private readonly ILogger _logger = Log.ForContext<AdvancedLayerRenderer>();
        private Dictionary<int, SKBitmap> _layerCache = new();

        /// <summary>
        /// رسم جميع الطبقات على الكانفس مع تطبيق أنماط الدمج والماسكات
        /// Render All Layers to Canvas with Blend Modes and Masks
        /// </summary>
        public void RenderLayersWithEffects(
            SKCanvas canvas,
            IList<Models.PhotoLayer> layers,
            int width,
            int height)
        {
            if (layers == null || layers.Count == 0)
            {
                canvas.Clear(SKColors.White);
                return;
            }

            // إنشاء سطح رسم مؤقت
            using (var tempSurface = SKSurface.Create(new SKImageInfo(width, height)))
            {
                var tempCanvas = tempSurface.Canvas;
                tempCanvas.Clear(SKColors.Transparent);

                // رسم كل طبقة
                for (int i = layers.Count - 1; i >= 0; i--)
                {
                    var layer = layers[i];
                    if (!layer.IsVisible)
                        continue;

                    RenderLayerToCanvas(tempCanvas, layer, width, height);
                }

                // نسخ النتيجة النهائية
                var image = tempSurface.Snapshot();
                canvas.DrawImage(image, 0, 0);
                image.Dispose();
            }
        }

        /// <summary>
        /// رسم طبقة واحدة مع تطبيق التأثيرات
        /// Render Single Layer with Effects
        /// </summary>
        private void RenderLayerToCanvas(SKCanvas canvas, Models.PhotoLayer layer, int width, int height)
        {
            if (layer.ImageData == null)
                return;

            // التحقق من الكاش
            if (_layerCache.TryGetValue(layer.Id.GetHashCode(), out var cached))
            {
                ApplyLayerToCanvas(canvas, cached, layer, width, height);
                return;
            }

            // معالجة الطبقة الأصلية
            var processed = ProcessLayer(layer, width, height);
            if (processed != null)
            {
                // حفظ في الكاش (مع حد أقصى)
                if (_layerCache.Count > 50)
                    ClearOldestCache();

                _layerCache[layer.Id.GetHashCode()] = processed.Copy();
                ApplyLayerToCanvas(canvas, processed, layer, width, height);
                processed.Dispose();
            }
        }

        /// <summary>
        /// معالجة الطبقة (تطبيق الماسك والتأثيرات)
        /// Process Layer (Apply Mask and Effects)
        /// </summary>
        private SKBitmap? ProcessLayer(Models.PhotoLayer layer, int width, int height)
        {
            var bitmap = layer.ImageData?.Copy();
            if (bitmap == null)
                return null;

            // تطبيق الماسك إن وجد
            if (layer.Mask != null && layer.Mask.IsEnabled)
            {
                ApplyMaskToLayer(bitmap, layer.Mask);
            }

            // تطبيق التأثيرات الأخرى (يمكن إضافتها لاحقاً)
            // مثل: Shadow, Glow, Blur إلخ

            return bitmap;
        }

        /// <summary>
        /// تطبيق الماسك على الطبقة
        /// Apply Mask to Layer
        /// </summary>
        private void ApplyMaskToLayer(SKBitmap layer, Models.LayerMask mask)
        {
            if (mask.MaskImage == null)
                return;

            var pixels = layer.Pixels;
            var maskPixels = mask.MaskImage.Pixels;

            // تطبيق الماسك pixel-by-pixel
            for (int i = 0; i < pixels.Length && i < maskPixels.Length; i++)
            {
                var maskValue = mask.GetMaskValue(i % layer.Width, i / layer.Width);
                var pixel = pixels[i];

                // تطبيق قيمة الماسك على Alpha
                pixels[i] = new SKColor(pixel.Red, pixel.Green, pixel.Blue,
                    (byte)((pixel.Alpha * maskValue) / 255));
            }

            layer.Pixels = pixels;
        }

        /// <summary>
        /// تطبيق الطبقة على الكانفس مع نمط الدمج
        /// Apply Layer to Canvas with Blend Mode
        /// </summary>
        private void ApplyLayerToCanvas(SKCanvas canvas, SKBitmap layer, Models.PhotoLayer data, int width, int height)
        {
            using (var paint = new SKPaint())
            {
                paint.IsAntialias = true;
                paint.Color = new SKColor(255, 255, 255, (byte)(data.Opacity * 255));

                // تطبيق نمط الدمج
                if (data.BlendMode != Models.BlendMode.Normal)
                {
                    paint.BlendMode = ConvertBlendMode(data.BlendMode);
                }

                canvas.DrawBitmap(layer, 0, 0, paint);
            }
        }

        /// <summary>
        /// تحويل BlendMode إلى SKBlendMode
        /// Convert BlendMode to SKBlendMode
        /// </summary>
        private SKBlendMode ConvertBlendMode(Models.BlendMode mode)
        {
            return mode switch
            {
                Models.BlendMode.Normal => SKBlendMode.SrcOver,
                Models.BlendMode.Multiply => SKBlendMode.Multiply,
                Models.BlendMode.Screen => SKBlendMode.Screen,
                Models.BlendMode.Overlay => SKBlendMode.Overlay,
                Models.BlendMode.Add => SKBlendMode.Plus,
                Models.BlendMode.Subtract => SKBlendMode.Difference,
                Models.BlendMode.Darken => SKBlendMode.Darken,
                Models.BlendMode.Lighten => SKBlendMode.Lighten,
                Models.BlendMode.Difference => SKBlendMode.Difference,
                Models.BlendMode.Exclusion => SKBlendMode.Exclusion,
                Models.BlendMode.ColorBurn => SKBlendMode.ColorBurn,
                Models.BlendMode.ColorDodge => SKBlendMode.ColorDodge,
                Models.BlendMode.SoftLight => SKBlendMode.SoftLight,
                Models.BlendMode.HardLight => SKBlendMode.HardLight,
                _ => SKBlendMode.SrcOver
            };
        }

        /// <summary>
        /// مسح الكاش الأقدم
        /// Clear Oldest Cache
        /// </summary>
        private void ClearOldestCache()
        {
            if (_layerCache.Count > 0)
            {
                var first = _layerCache.First();
                first.Value.Dispose();
                _layerCache.Remove(first.Key);
            }
        }

        /// <summary>
        /// مسح كل الكاش
        /// Clear All Cache
        /// </summary>
        public void ClearCache()
        {
            foreach (var item in _layerCache.Values)
                item?.Dispose();

            _layerCache.Clear();
        }

        /// <summary>
        /// حجم الكاش الحالي
        /// Current Cache Size
        /// </summary>
        public int CacheSize => _layerCache.Count;

        /// <summary>
        /// تحرير الموارد
        /// Dispose Resources
        /// </summary>
        public void Dispose()
        {
            ClearCache();
        }
    }
}
