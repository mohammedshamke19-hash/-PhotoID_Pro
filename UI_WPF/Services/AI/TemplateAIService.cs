using OpenCvSharp;
using PhotoID.Shared.Models;
using Serilog;

namespace UI_WPF.Services.AI;

/// <summary>
/// صفحة القوالب - Pipeline:
/// Transparent Person → Template Background → Clothes Change → Alignment → Quality Check → Export
/// </summary>
public class TemplateAIService : IDisposable
{
    private readonly BlazeFaceService _blazeFace = new();

    public TemplateAIService()
    {
    }

    public async Task InitializeAsync(string? vtonModelPath = null)
    {
        await Task.Run(() =>
        {
            // Initialize VTON model if path provided
        });
    }

    /// <summary>
    /// تطبيق القالب
    /// </summary>
    public async Task<TemplateResult> ApplyTemplateAsync(byte[] imageBytes, TemplateOptions options)
    {
        return await Task.Run(async () =>
        {
            var result = new TemplateResult();

            try
            {
                // 1. Decode Image
                using var mat = Cv2.ImDecode(imageBytes, ImreadModes.Unchanged);
                if (mat.Empty())
                {
                    result.Status = TemplateStatus.Failed;
                    result.ErrorMessage = "Could not decode image.";
                    return result;
                }

                Mat processed = mat.Clone();

                // 2. Auto Alignment (BlazeFace landmark-based centering)
                if (options.AutoAlign)
                {
                    var aligned = await AlignToTemplateAsync(processed, options.Type);
                    if (aligned != null)
                    {
                        processed.Dispose();
                        processed = aligned;
                    }
                    result.AlignmentApplied = true;
                }

                // 3. Apply Template Background
                processed = ApplyBackground(processed, options.BgColor);

                // 4. Clothes Change (Placeholder - requires VTON model)
                if (options.ChangeClothes)
                {
                    // For now, just mark as attempted
                    result.ClothesChangeApplied = false;
                    result.ClothesChangeMessage = "VTON model not loaded. Skipped clothes change.";
                }

                // 5. Quality Check
                var qualityResult = PerformQualityCheck(processed);
                result.QualityChecks = qualityResult;
                result.PassedQuality = qualityResult.All(q => q.Value);

                // 6. Resize to template dimensions
                processed = ResizeToTemplate(processed, options.Type);

                // Encode result
                Cv2.ImEncode(".png", processed, out byte[] outputBytes);
                result.ProcessedImageBytes = outputBytes;
                result.Status = TemplateStatus.Success;

                processed.Dispose();
            }
            catch (Exception ex)
            {
                result.Status = TemplateStatus.Failed;
                result.ErrorMessage = ex.Message;
            }

            return result;
        });
    }

    private async Task<Mat?> AlignToTemplateAsync(Mat image, TemplateType type)
    {
        try
        {
            int targetWidth = GetTemplateWidth(type);
            int targetHeight = GetTemplateHeight(type);
            float targetAspect = (float)targetWidth / targetHeight;

            // Detect face with BlazeFace
            var bgrImage = image.Channels() == 4
                ? image.CvtColor(ColorConversionCodes.BGRA2BGR)
                : image;

            var faces = _blazeFace.DetectFaces(bgrImage);
            if (bgrImage != image) bgrImage.Dispose();

            if (faces.Count > 0)
            {
                var face = faces[0];
                var eyeCenter = face.EyeCenter;

                // Standard ID photo rule: eyes at ~40% from top
                float eyeTargetRatio = 0.40f;

                // Calculate crop dimensions
                int cropH = image.Height;
                int cropW = (int)(cropH * targetAspect);
                if (cropW > image.Width)
                {
                    cropW = image.Width;
                    cropH = (int)(cropW / targetAspect);
                }

                // Center horizontally on face
                int cx = (int)eyeCenter.X;
                int cropX = Math.Max(0, cx - cropW / 2);
                if (cropX + cropW > image.Width) cropX = image.Width - cropW;

                // Position eyes at 40% from top
                int eyeRow = (int)eyeCenter.Y;
                int cropY = (int)Math.Max(0, eyeRow - cropH * eyeTargetRatio);
                if (cropY + cropH > image.Height) cropY = image.Height - cropH;

                var cropRect = new Rect(cropX, cropY, cropW, cropH);
                Log.Debug("[Template] BlazeFace aligned: eyes=({Ex},{Ey}), crop={Rect}",
                    eyeCenter.X, eyeCenter.Y, cropRect);

                return new Mat(image, cropRect).Clone();
            }

            // Fallback: simple center-crop (no face detected)
            Log.Debug("[Template] No face found, falling back to center-crop");
            return CenterCrop(image, targetAspect);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "[Template] BlazeFace alignment failed, using center-crop");
            float aspect = (float)GetTemplateWidth(type) / GetTemplateHeight(type);
            return CenterCrop(image, aspect);
        }
    }

    private static Mat CenterCrop(Mat image, float targetAspect)
    {
        float imageAspect = (float)image.Width / image.Height;

        if (imageAspect > targetAspect)
        {
            int newWidth = (int)(image.Height * targetAspect);
            int x = (image.Width - newWidth) / 2;
            return new Mat(image, new Rect(x, 0, newWidth, image.Height)).Clone();
        }
        else
        {
            int newHeight = (int)(image.Width / targetAspect);
            int y = (image.Height - newHeight) / 2;
            return new Mat(image, new Rect(0, y, image.Width, newHeight)).Clone();
        }
    }

    private Mat ApplyBackground(Mat image, BackgroundColor bgColor)
    {
        // If image has alpha channel, composite over background color
        if (image.Channels() == 4)
        {
            var background = new Mat(image.Size(), MatType.CV_8UC3, GetBgColorScalar(bgColor));
            var result = new Mat();

            // Split channels
            var channels = Cv2.Split(image);
            var alpha = channels[3];
            
            // Create BGR from first 3 channels
            var bgr = new Mat();
            Cv2.Merge(new[] { channels[0], channels[1], channels[2] }, bgr);

            // Alpha blend
            using var alphaF = new Mat();
            alpha.ConvertTo(alphaF, MatType.CV_32F, 1.0 / 255.0);
            
            using var bgF = new Mat();
            using var fgF = new Mat();
            background.ConvertTo(bgF, MatType.CV_32FC3);
            bgr.ConvertTo(fgF, MatType.CV_32FC3);

            // Blend: result = fg * alpha + bg * (1 - alpha)
            var alpha3 = new Mat();
            Cv2.Merge(new[] { alphaF, alphaF, alphaF }, alpha3);
            
            using var fgPart = new Mat();
            using var bgPart = new Mat();
            Cv2.Multiply(fgF, alpha3, fgPart);
            
            using var invAlpha = new Mat();
            Cv2.Subtract(new Scalar(1, 1, 1), alpha3, invAlpha);
            Cv2.Multiply(bgF, invAlpha, bgPart);
            
            Cv2.Add(fgPart, bgPart, result);
            result.ConvertTo(result, MatType.CV_8UC3);

            foreach (var ch in channels) ch.Dispose();
            alpha3.Dispose();
            bgr.Dispose();
            background.Dispose();

            return result;
        }

        return image.Clone();
    }

    private Mat ResizeToTemplate(Mat image, TemplateType type)
    {
        int w = GetTemplateWidth(type);
        int h = GetTemplateHeight(type);

        // Convert mm to pixels at 300 DPI
        int dpi = 300;
        int pixelW = (int)(w * dpi / 25.4);
        int pixelH = (int)(h * dpi / 25.4);

        var result = new Mat();
        Cv2.Resize(image, result, new Size(pixelW, pixelH), 0, 0, InterpolationFlags.Lanczos4);
        return result;
    }

    private Dictionary<string, bool> PerformQualityCheck(Mat image)
    {
        var checks = new Dictionary<string, bool>();

        // 1. Blur Check (Laplacian variance)
        using var gray = new Mat();
        using var laplacian = new Mat();
        Cv2.CvtColor(image, gray, ColorConversionCodes.BGR2GRAY);
        Cv2.Laplacian(gray, laplacian, MatType.CV_64F);
        Cv2.MeanStdDev(laplacian, out _, out Scalar stddev);
        double blurScore = stddev.Val0 * stddev.Val0;
        checks["Sharpness"] = blurScore > 100;

        // 2. Face Size Ratio (should be 70-80% of image height)
        // Simplified: just check image is not too small
        checks["Resolution"] = image.Width >= 300 && image.Height >= 400;

        // 3. Lighting Check (histogram spread)
        Cv2.MinMaxLoc(gray, out double minVal, out double maxVal);
        checks["Lighting"] = (maxVal - minVal) > 100; // Good contrast

        return checks;
    }

    private Scalar GetBgColorScalar(BackgroundColor color)
    {
        return color switch
        {
            BackgroundColor.White => new Scalar(255, 255, 255),
            BackgroundColor.Blue => new Scalar(200, 150, 100),  // Light blue in BGR
            BackgroundColor.Gray => new Scalar(200, 200, 200),
            _ => new Scalar(255, 255, 255)
        };
    }

    private int GetTemplateWidth(TemplateType type)
    {
        return type switch
        {
            TemplateType.ID => 35,      // mm
            TemplateType.Passport => 51,
            TemplateType.Suit => 40,
            TemplateType.Employee => 35,
            _ => 35
        };
    }

    private int GetTemplateHeight(TemplateType type)
    {
        return type switch
        {
            TemplateType.ID => 45,      // mm
            TemplateType.Passport => 51,
            TemplateType.Suit => 60,
            TemplateType.Employee => 45,
            _ => 45
        };
    }

    public void Dispose()
    {
        _blazeFace.Dispose();
    }
}

#region Models

public enum TemplateStatus
{
    Success,
    Failed,
    PartialSuccess
}

public enum TemplateType
{
    ID,
    Passport,
    Suit,
    Employee
}

public enum BackgroundColor
{
    White,
    Blue,
    Gray,
    Custom
}

public enum ClothesMode
{
    Auto,       // Light processing
    Realistic   // Heavy VTON
}

public class TemplateOptions
{
    public TemplateType Type { get; set; } = TemplateType.ID;
    public bool ChangeClothes { get; set; } = false;
    public ClothesMode ClothesMode { get; set; } = ClothesMode.Auto;
    public bool AutoAlign { get; set; } = true;
    public BackgroundColor BgColor { get; set; } = BackgroundColor.White;
}

public class TemplateResult
{
    public TemplateStatus Status { get; set; }
    public byte[]? ProcessedImageBytes { get; set; }
    public string? ErrorMessage { get; set; }
    public bool AlignmentApplied { get; set; }
    public bool ClothesChangeApplied { get; set; }
    public string? ClothesChangeMessage { get; set; }
    public bool PassedQuality { get; set; }
    public Dictionary<string, bool> QualityChecks { get; set; } = new();
}

#endregion
