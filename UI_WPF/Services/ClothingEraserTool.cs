using SkiaSharp;
using System;
using Serilog;

namespace UI_WPF.Services
{
    /// <summary>
    /// أداة المحاية للتحكم الدقيق بطبقات الملابس
    /// Eraser Tool for Fine-Tuning Clothing Layers
    /// </summary>
    public class ClothingEraserTool
    {
        private readonly ILogger _logger = Log.ForContext<ClothingEraserTool>();

        /// <summary>حجم فرشاة المحاية / Brush Size</summary>
        public int BrushSize { get; set; } = 20;

        /// <summary>قسوة المحاية (0-1) / Brush Hardness</summary>
        public float BrushHardness { get; set; } = 0.7f;

        /// <summary>هل متفعل / Is Active</summary>
        public bool IsActive { get; set; } = false;

        /// <summary>
        /// حذف منطقة من الصورة (تطبيق شفافية)
        /// Erase Area from Bitmap
        /// </summary>
        public void Erase(SKBitmap bitmap, float x, float y)
        {
            if (bitmap == null || !IsActive)
                return;

            try
            {
                var pixels = bitmap.Pixels;
                int width = bitmap.Width;
                int height = bitmap.Height;

                int centerX = (int)x;
                int centerY = (int)y;
                int radius = BrushSize / 2;

                // حذف البكسلات في نطاق الفرشاة
                for (int py = centerY - radius; py <= centerY + radius; py++)
                {
                    if (py < 0 || py >= height)
                        continue;

                    for (int px = centerX - radius; px <= centerX + radius; px++)
                    {
                        if (px < 0 || px >= width)
                            continue;

                        int distance = (int)Math.Sqrt(
                            Math.Pow(px - centerX, 2) + Math.Pow(py - centerY, 2));

                        if (distance <= radius)
                        {
                            int index = py * width + px;
                            if (index >= 0 && index < pixels.Length)
                            {
                                // حساب مستوى الشفافية بناءً على البعد من المركز
                                float eraseFactor = 1.0f - (distance / (float)radius);
                                eraseFactor = (float)Math.Pow(eraseFactor, BrushHardness);

                                var pixel = pixels[index];
                                byte newAlpha = (byte)(pixel.Alpha * (1.0f - eraseFactor));
                                pixels[index] = new SKColor(pixel.Red, pixel.Green, pixel.Blue, newAlpha);
                            }
                        }
                    }
                }

                bitmap.Pixels = pixels;
                _logger.Debug("تم حذف المنطقة: ({X},{Y}) بحجم {Size}", x, y, BrushSize);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "خطأ في أداة المحاية");
            }
        }

        /// <summary>
        /// حذف خط (رسم بفرشاة المحاية)
        /// Erase Stroke (Draw with Eraser)
        /// </summary>
        public void EraseStroke(SKBitmap bitmap, float startX, float startY, float endX, float endY)
        {
            if (bitmap == null || !IsActive)
                return;

            try
            {
                // رسم خط من النقطة الأولى إلى الثانية
                float distance = (float)Math.Sqrt(
                    Math.Pow(endX - startX, 2) + Math.Pow(endY - startY, 2));

                int steps = Math.Max(1, (int)distance);
                for (int i = 0; i <= steps; i++)
                {
                    float t = steps > 0 ? i / (float)steps : 0;
                    float x = startX + (endX - startX) * t;
                    float y = startY + (endY - startY) * t;
                    Erase(bitmap, x, y);
                }

                _logger.Debug("تم رسم حد محاية من ({StartX},{StartY}) إلى ({EndX},{EndY})",
                    startX, startY, endX, endY);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "خطأ في رسم حد المحاية");
            }
        }

        /// <summary>
        /// عكس المحاية (ملء بدلاً من حذف)
        /// Invert Eraser (Fill instead of Erase)
        /// </summary>
        public void Fill(SKBitmap bitmap, float x, float y, SKColor color)
        {
            if (bitmap == null)
                return;

            try
            {
                var pixels = bitmap.Pixels;
                int width = bitmap.Width;
                int height = bitmap.Height;

                int centerX = (int)x;
                int centerY = (int)y;
                int radius = BrushSize / 2;

                for (int py = centerY - radius; py <= centerY + radius; py++)
                {
                    if (py < 0 || py >= height)
                        continue;

                    for (int px = centerX - radius; px <= centerX + radius; px++)
                    {
                        if (px < 0 || px >= width)
                            continue;

                        int distance = (int)Math.Sqrt(
                            Math.Pow(px - centerX, 2) + Math.Pow(py - centerY, 2));

                        if (distance <= radius)
                        {
                            int index = py * width + px;
                            if (index >= 0 && index < pixels.Length)
                            {
                                float blendFactor = 1.0f - (distance / (float)radius);
                                blendFactor = (float)Math.Pow(blendFactor, BrushHardness);

                                var pixel = pixels[index];
                                pixels[index] = new SKColor(
                                    (byte)(pixel.Red * (1 - blendFactor) + color.Red * blendFactor),
                                    (byte)(pixel.Green * (1 - blendFactor) + color.Green * blendFactor),
                                    (byte)(pixel.Blue * (1 - blendFactor) + color.Blue * blendFactor),
                                    (byte)(pixel.Alpha * (1 - blendFactor) + color.Alpha * blendFactor));
                            }
                        }
                    }
                }

                bitmap.Pixels = pixels;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "خطأ في أداة الملء");
            }
        }

        /// <summary>
        /// استرجاع البدلة الأصلية (Undo)
        /// Restore Original (لا يمكن من هنا، يجب من نظام Undo/Redo)
        /// </summary>
        public void SetBrushSizePreset(EraserPreset preset)
        {
            BrushSize = preset switch
            {
                EraserPreset.Small => 10,
                EraserPreset.Medium => 20,
                EraserPreset.Large => 40,
                EraserPreset.ExtraLarge => 60,
                _ => 20
            };

            BrushHardness = preset switch
            {
                EraserPreset.Small => 0.9f,
                EraserPreset.Medium => 0.7f,
                EraserPreset.Large => 0.5f,
                EraserPreset.ExtraLarge => 0.3f,
                _ => 0.7f
            };

            _logger.Debug("تم تعيين إعدادات المحاية: {Preset}", preset);
        }
    }

    /// <summary>
    /// إعدادات محددة مسبقاً للمحاية
    /// Eraser Presets
    /// </summary>
    public enum EraserPreset
    {
        /// <summary>صغيرة (دقيقة) / Small (Precise)</summary>
        Small = 0,

        /// <summary>متوسطة / Medium</summary>
        Medium = 1,

        /// <summary>كبيرة / Large</summary>
        Large = 2,

        /// <summary>كبيرة جداً / Extra Large</summary>
        ExtraLarge = 3
    }

    /// <summary>
    /// مدير طلقات المحاية المتعددة (Undo Stack)
    /// Eraser Operations History
    /// </summary>
    public class EraserHistoryManager
    {
        private readonly Stack<SKBitmap> _eraserHistory = new();
        private const int MaxHistorySize = 20;

        /// <summary>
        /// حفظ حالة البدلة قبل المحاية
        /// Save State Before Erasing
        /// </summary>
        public void SaveState(SKBitmap bitmap)
        {
            if (bitmap == null)
                return;

            // حفظ نسخة من البيتماب
            var copy = bitmap.Copy();
            _eraserHistory.Push(copy);

            // تحديد الحد الأقصى للسجل
            if (_eraserHistory.Count > MaxHistorySize)
            {
                var toRemove = new Stack<SKBitmap>(_eraserHistory).Reverse().Last();
                toRemove?.Dispose();
            }
        }

        /// <summary>
        /// استرجاع آخر حالة
        /// Undo Last Erase
        /// </summary>
        public SKBitmap? Undo()
        {
            return _eraserHistory.Count > 0 ? _eraserHistory.Pop() : null;
        }

        /// <summary>
        /// هل هناك حالات للاسترجاع
        /// Can Undo
        /// </summary>
        public bool CanUndo => _eraserHistory.Count > 0;

        /// <summary>
        /// حذف السجل
        /// Clear History
        /// </summary>
        public void Clear()
        {
            foreach (var bitmap in _eraserHistory)
                bitmap?.Dispose();
            _eraserHistory.Clear();
        }
    }
}
