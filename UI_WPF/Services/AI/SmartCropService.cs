using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using OpenCvSharp;
using Serilog;

namespace UI_WPF.Services.AI;

/// <summary>
/// القص الذكي + تحجيم Bicubic لصور الهوية.
/// يستخدم BlazeFace لتحديد الوجه → حساب ROI → قص بدون نسخ → تحجيم Bicubic.
/// </summary>
public sealed class SmartCropService : IDisposable
{
    private readonly BlazeFaceService _blazeFace = new();

    #region Presets — مقاسات صور الهوية (بالمليمتر)

    /// <summary>مقاسات صور الهوية الشائعة.</summary>
    public static readonly Dictionary<string, IdPhotoSpec> Presets = new()
    {
        ["3.5x4.5"]  = new(35,  45,  "هوية سعودية / GCC ID"),
        ["4x6"]      = new(40,  60,  "صورة شخصية 4×6"),
        ["5.1x5.1"]  = new(51,  51,  "جواز سفر دولي (ICAO)"),
        ["3.5x3.5"]  = new(35,  35,  "تأشيرة أمريكا"),
        ["2x2inch"]  = new(51,  51,  "US Passport 2×2 inch"),
        ["Custom"]   = new(35,  45,  "مخصص"),
    };

    #endregion

    /// <summary>
    /// قص ذكي + تحجيم Bicubic.
    /// </summary>
    public async Task<SmartCropResult> CropAsync(byte[] imageBytes, IdPhotoSpec? spec = null, CancellationToken ct = default)
    {
        spec ??= Presets["3.5x4.5"];

        return await Task.Run(async () =>
        {
            var result = new SmartCropResult();

            try
            {
                ct.ThrowIfCancellationRequested();

                using var mat = Mat.FromImageData(imageBytes, ImreadModes.Color);
                if (mat.Empty())
                {
                    result.ErrorMessage = "Could not decode image.";
                    return result;
                }

                int origW = mat.Width, origH = mat.Height;
                float targetAspect = (float)spec.WidthMm / spec.HeightMm;

                // 1. كشف الوجه بـ BlazeFace
                var face = await _blazeFace.DetectPrimaryFaceAsync(imageBytes, ct);

                Rect cropRect;

                if (face != null)
                {
                    result.FaceDetected = true;
                    result.Confidence = face.Confidence;

                    var eyeCenter = face.EyeCenter;
                    var mouth = face.Mouth;

                    // حساب ارتفاع الوجه
                    float faceH = Math.Abs(mouth.Y - eyeCenter.Y);
                    if (faceH < 10) faceH = face.BoxPixel.Height * 0.5f;

                    // معيار ICAO: الوجه يشكل 70-80% من ارتفاع الصورة
                    // العيون عند ~40% من الأعلى
                    float eyeTargetRatio = 0.38f;

                    // حساب ROI
                    int cropH = Math.Min(origH, (int)(faceH / 0.32f));
                    int cropW = Math.Min(origW, (int)(cropH * targetAspect));

                    // إعادة حساب الارتفاع إذا تم تقليص العرض
                    if (cropW < (int)(cropH * targetAspect))
                        cropH = (int)(cropW / targetAspect);

                    // توسيط أفقي على الوجه
                    int cx = (int)eyeCenter.X;
                    int cropX = Math.Clamp(cx - cropW / 2, 0, origW - cropW);

                    // وضع العيون عند 38% من الأعلى
                    int eyeRow = (int)eyeCenter.Y;
                    int cropY = Math.Clamp(eyeRow - (int)(cropH * eyeTargetRatio), 0, origH - cropH);

                    cropRect = new Rect(cropX, cropY, cropW, cropH);

                    Log.Debug("[SmartCrop] Face at ({Ex},{Ey}), crop={Rect}",
                        eyeCenter.X, eyeCenter.Y, cropRect);
                }
                else
                {
                    result.FaceDetected = false;

                    // Fallback: قص مركزي
                    float imageAspect = (float)origW / origH;
                    int cropW, cropH;

                    if (imageAspect > targetAspect)
                    {
                        cropH = origH;
                        cropW = (int)(origH * targetAspect);
                    }
                    else
                    {
                        cropW = origW;
                        cropH = (int)(origW / targetAspect);
                    }

                    int cropX = (origW - cropW) / 2;
                    int cropY = (origH - cropH) / 2;
                    cropRect = new Rect(cropX, cropY, cropW, cropH);

                    Log.Debug("[SmartCrop] No face, center crop={Rect}", cropRect);
                }

                ct.ThrowIfCancellationRequested();

                // 2. قص باستخدام ROI (بدون نسخ بيانات — مؤشر فقط)
                using var roi = new Mat(mat, cropRect);

                // 3. تحجيم Bicubic إلى الأبعاد المطلوبة (بكسل عند 300 DPI)
                int dpi = spec.Dpi;
                int pixelW = (int)(spec.WidthMm * dpi / 25.4);
                int pixelH = (int)(spec.HeightMm * dpi / 25.4);

                using var resized = new Mat();
                Cv2.Resize(roi, resized, new Size(pixelW, pixelH), 0, 0, InterpolationFlags.Cubic);

                // 4. إخراج PNG
                Cv2.ImEncode(".png", resized, out byte[] outputBytes);

                result.ImageBytes = outputBytes;
                result.Success = true;
                result.FinalWidth = pixelW;
                result.FinalHeight = pixelH;
                result.CropRect = cropRect;

                Log.Information("[SmartCrop] Done: {W}×{H}px @ {Dpi}DPI ({Spec})",
                    pixelW, pixelH, dpi, spec.Description);

                return result;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                Log.Error(ex, "[SmartCrop] Smart crop failed");
                result.ErrorMessage = ex.Message;
                return result;
            }
        }, ct);
    }

    /// <summary>
    /// تحجيم Bicubic فقط (بدون قص ذكي).
    /// </summary>
    public static byte[]? ResizeBicubic(byte[] imageBytes, int targetWidth, int targetHeight)
    {
        try
        {
            using var mat = Mat.FromImageData(imageBytes, ImreadModes.Unchanged);
            if (mat.Empty()) return null;

            using var resized = new Mat();
            Cv2.Resize(mat, resized, new Size(targetWidth, targetHeight), 0, 0, InterpolationFlags.Cubic);

            Cv2.ImEncode(".png", resized, out byte[] output);
            return output;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "[SmartCrop] Bicubic resize failed");
            return null;
        }
    }

    /// <summary>
    /// تحجيم Bicubic بمعامل مضاعفة (2x, 4x).
    /// </summary>
    public static byte[]? UpscaleBicubic(byte[] imageBytes, int scaleFactor)
    {
        try
        {
            using var mat = Mat.FromImageData(imageBytes, ImreadModes.Unchanged);
            if (mat.Empty()) return null;

            int newW = mat.Width * scaleFactor;
            int newH = mat.Height * scaleFactor;

            using var resized = new Mat();
            Cv2.Resize(mat, resized, new Size(newW, newH), 0, 0, InterpolationFlags.Cubic);

            Cv2.ImEncode(".png", resized, out byte[] output);
            return output;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "[SmartCrop] Bicubic upscale failed");
            return null;
        }
    }

    public void Dispose()
    {
        _blazeFace.Dispose();
    }
}

#region Models

/// <summary>مواصفات صورة الهوية.</summary>
public class IdPhotoSpec
{
    public int WidthMm { get; set; }
    public int HeightMm { get; set; }
    public string Description { get; set; }
    public int Dpi { get; set; }

    public IdPhotoSpec(int widthMm, int heightMm, string description, int dpi = 300)
    {
        WidthMm = widthMm;
        HeightMm = heightMm;
        Description = description;
        Dpi = dpi;
    }
}

/// <summary>نتيجة القص الذكي.</summary>
public class SmartCropResult
{
    public bool Success { get; set; }
    public byte[]? ImageBytes { get; set; }
    public string? ErrorMessage { get; set; }
    public bool FaceDetected { get; set; }
    public float Confidence { get; set; }
    public int FinalWidth { get; set; }
    public int FinalHeight { get; set; }
    public Rect CropRect { get; set; }
}

#endregion
