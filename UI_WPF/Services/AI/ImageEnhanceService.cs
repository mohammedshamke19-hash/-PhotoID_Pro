using System;
using System.Threading;
using System.Threading.Tasks;
using OpenCvSharp;
using Serilog;

namespace UI_WPF.Services.AI;

/// <summary>
/// تحسين الصور باستخدام CLAHE (OpenCV) — خفيف جداً على المعالج.
/// يعمل على قناة L في فضاء LAB للحفاظ على الألوان الأصلية.
/// </summary>
public sealed class ImageEnhanceService
{
    /// <summary>
    /// تحسين صورة كاملة (CLAHE + تفتيح + تقليل ضوضاء).
    /// </summary>
    public async Task<byte[]?> EnhanceAsync(byte[] imageBytes, EnhanceSettings? settings = null, CancellationToken ct = default)
    {
        settings ??= EnhanceSettings.Default;

        return await Task.Run(() =>
        {
            try
            {
                ct.ThrowIfCancellationRequested();

                using var mat = Mat.FromImageData(imageBytes, ImreadModes.Color);
                if (mat.Empty()) return null;

                var result = mat.Clone();

                // 1. CLAHE — تحسين التباين المحلي التكيفي
                if (settings.ClaheEnabled)
                {
                    ApplyClahe(result, settings.ClipLimit, settings.TileGridSize);
                    Log.Debug("[Enhance] CLAHE applied: clipLimit={Clip}, grid={Grid}",
                        settings.ClipLimit, settings.TileGridSize);
                }

                // 2. تفتيح تلقائي — تعديل السطوع والتباين العام
                if (settings.AutoBrightnessEnabled)
                {
                    ApplyAutoBrightness(result, settings.BrightnessTarget);
                    Log.Debug("[Enhance] Auto brightness applied: target={Target}", settings.BrightnessTarget);
                }

                // 3. تقليل الضوضاء — Gaussian أو Bilateral
                if (settings.DenoiseEnabled)
                {
                    ApplyDenoise(result, settings.DenoiseStrength);
                    Log.Debug("[Enhance] Denoise applied: strength={Str}", settings.DenoiseStrength);
                }

                ct.ThrowIfCancellationRequested();

                // إخراج PNG
                Cv2.ImEncode(".png", result, out byte[] outputBytes);
                result.Dispose();
                return outputBytes;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                Log.Error(ex, "[Enhance] Image enhancement failed");
                return null;
            }
        }, ct);
    }

    /// <summary>
    /// تطبيق CLAHE فقط (للاستخدام المباشر).
    /// </summary>
    public void ApplyClaheInPlace(Mat image, double clipLimit = 2.0, int tileGridSize = 8)
    {
        ApplyClahe(image, clipLimit, tileGridSize);
    }

    #region CLAHE

    private static void ApplyClahe(Mat image, double clipLimit, int tileGridSize)
    {
        // تحويل إلى LAB → تحسين قناة L فقط → إرجاع إلى BGR
        using var lab = new Mat();
        Cv2.CvtColor(image, lab, ColorConversionCodes.BGR2Lab);

        var channels = Cv2.Split(lab);
        try
        {
            using var clahe = Cv2.CreateCLAHE(
                clipLimit: clipLimit,
                tileGridSize: new Size(tileGridSize, tileGridSize));

            clahe.Apply(channels[0], channels[0]); // L channel only

            Cv2.Merge(channels, lab);
            Cv2.CvtColor(lab, image, ColorConversionCodes.Lab2BGR);
        }
        finally
        {
            foreach (var ch in channels) ch.Dispose();
        }
    }

    #endregion

    #region Auto Brightness

    private static void ApplyAutoBrightness(Mat image, double target)
    {
        // حساب متوسط السطوع الحالي
        using var gray = new Mat();
        Cv2.CvtColor(image, gray, ColorConversionCodes.BGR2GRAY);
        var mean = Cv2.Mean(gray);
        double currentBrightness = mean.Val0;

        if (Math.Abs(currentBrightness - target) < 5) return; // قريب كفاية

        // alpha (تباين) و beta (سطوع)
        double alpha = target / Math.Max(currentBrightness, 1.0);
        alpha = Math.Clamp(alpha, 0.5, 2.0); // حد أقصى للتعديل
        double beta = (target - currentBrightness * alpha) * 0.3;
        beta = Math.Clamp(beta, -50, 50);

        image.ConvertTo(image, image.Type(), alpha, beta);
    }

    #endregion

    #region Denoise

    private static void ApplyDenoise(Mat image, double strength)
    {
        // Bilateral filter: يحافظ على الحواف أثناء التنعيم
        int d = strength switch
        {
            <= 1.0 => 5,
            <= 2.0 => 7,
            _ => 9
        };

        double sigmaColor = strength * 25;
        double sigmaSpace = strength * 25;

        using var denoised = new Mat();
        Cv2.BilateralFilter(image, denoised, d, sigmaColor, sigmaSpace);
        denoised.CopyTo(image);
    }

    #endregion
}

/// <summary>
/// إعدادات تحسين الصورة.
/// </summary>
public class EnhanceSettings
{
    /// <summary>تفعيل CLAHE (تحسين التباين المحلي).</summary>
    public bool ClaheEnabled { get; set; } = true;

    /// <summary>حد القطع لـ CLAHE (1.0 – 4.0). أعلى = تباين أقوى.</summary>
    public double ClipLimit { get; set; } = 2.0;

    /// <summary>حجم شبكة CLAHE (4, 8, 16). أصغر = تفاصيل محلية أكثر.</summary>
    public int TileGridSize { get; set; } = 8;

    /// <summary>تفعيل التفتيح التلقائي.</summary>
    public bool AutoBrightnessEnabled { get; set; } = false;

    /// <summary>الهدف المطلوب للسطوع (0–255). 128 = متوسط.</summary>
    public double BrightnessTarget { get; set; } = 135;

    /// <summary>تفعيل تقليل الضوضاء.</summary>
    public bool DenoiseEnabled { get; set; } = false;

    /// <summary>قوة تقليل الضوضاء (0.5 – 3.0).</summary>
    public double DenoiseStrength { get; set; } = 1.0;

    /// <summary>الإعدادات الافتراضية: CLAHE فقط.</summary>
    public static EnhanceSettings Default => new();

    /// <summary>تحسين كامل لصور الإضاءة الضعيفة.</summary>
    public static EnhanceSettings LowLight => new()
    {
        ClaheEnabled = true,
        ClipLimit = 3.0,
        TileGridSize = 8,
        AutoBrightnessEnabled = true,
        BrightnessTarget = 140,
        DenoiseEnabled = true,
        DenoiseStrength = 1.5
    };
}
