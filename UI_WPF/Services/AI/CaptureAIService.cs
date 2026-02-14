using System.IO;
using OpenCvSharp;
using PhotoID.AI.Engine;
using PhotoID.AI.Engine.Preprocessing;
using PhotoID.Shared.Models;
using System.Windows.Media.Imaging;

namespace UI_WPF.Services.AI;

/// <summary>
/// صفحة الالتقاط - Pipeline:
/// Capture → Face Detect → SimpleRelighter → Save Clean Input
/// </summary>
public class CaptureAIService : IDisposable
{
    private readonly BlazeFaceService _blazeFace = new();
    private readonly ImageEnhanceService _enhancer = new();

    public CaptureAIService()
    {
    }

    public async Task InitializeAsync(string faceModelPath)
    {
        await Task.Run(() =>
        {
            // BlazeFace initializes lazily on first detect call
        });
    }

    /// <summary>
    /// معالجة صورة الالتقاط
    /// </summary>
    public async Task<CaptureResult> ProcessCaptureAsync(byte[] imageBytes, CaptureOptions options)
    {
        return await Task.Run(async () =>
        {
            var result = new CaptureResult();

            try
            {
                // 1. Decode Image
                using var mat = Cv2.ImDecode(imageBytes, ImreadModes.Color);
                if (mat.Empty())
                {
                    result.Status = CaptureStatus.Failed;
                    result.ErrorMessage = "Could not decode image.";
                    return result;
                }

                Mat processedMat = mat.Clone();

                // 2. Auto Crop (Face Detection using BlazeFace ONNX)
                if (options.AutoCrop)
                {
                    var cropped = await DetectAndCropFaceAsync(processedMat);
                    if (cropped != null)
                    {
                        processedMat.Dispose();
                        processedMat = cropped;
                        result.FaceDetected = true;
                    }
                    else
                    {
                        result.FaceDetected = false;
                        // Continue without cropping - don't fail
                    }
                }

                // 3. Auto Relight (Simple brightness/contrast normalization)
                if (options.AutoRelight)
                {
                    ApplySimpleRelight(processedMat, options.RelightMode);
                    result.RelightApplied = true;
                }

                // 4. Quality Check (Blur Detection)
                result.BlurScore = CalculateBlurScore(processedMat);
                result.IsSharp = result.BlurScore > 100; // Threshold

                // 5. Encode Result
                Cv2.ImEncode(".png", processedMat, out byte[] outputBytes);
                result.ProcessedImageBytes = outputBytes;
                result.Status = CaptureStatus.Success;

                processedMat.Dispose();
            }
            catch (Exception ex)
            {
                result.Status = CaptureStatus.Failed;
                result.ErrorMessage = ex.Message;
            }

            return result;
        });
    }

    private async Task<Mat?> DetectAndCropFaceAsync(Mat image)
    {
        try
        {
            // Encode to bytes for BlazeFace
            Cv2.ImEncode(".png", image, out byte[] imgBytes);
            var face = await _blazeFace.DetectPrimaryFaceAsync(imgBytes);

            if (face == null) return null;

            // Use face landmarks for centered crop
            var eyeCenter = face.EyeCenter;
            var mouth = face.Mouth;

            // Calculate face height from eye to mouth, then expand for ID photo
            float faceHeight = Math.Abs(mouth.Y - eyeCenter.Y);
            if (faceHeight < 10) faceHeight = face.BoxPixel.Height * 0.6f;

            // ID photo proportions: face should be ~70% of photo height
            // Head space: ~15% above eyes, chin+shoulders: ~35% below mouth
            float totalHeight = faceHeight / 0.35f;  // Face is ~35% of total
            float totalWidth = totalHeight * 0.75f;   // 3:4 aspect ratio

            float centerX = (eyeCenter.X + face.Nose.X) / 2;
            float topY = eyeCenter.Y - totalHeight * 0.3f;  // 30% above eye center

            int x = (int)Math.Max(0, centerX - totalWidth / 2);
            int y = (int)Math.Max(0, topY);
            int w = (int)Math.Min(image.Width - x, totalWidth);
            int h = (int)Math.Min(image.Height - y, totalHeight);

            if (w < 50 || h < 50) return null;

            var cropRect = new Rect(x, y, w, h);
            return new Mat(image, cropRect).Clone();
        }
        catch (Exception ex)
        {
            Serilog.Log.Warning(ex, "[Capture] BlazeFace detection failed, skipping crop");
            return null;
        }
    }

    private void ApplySimpleRelight(Mat image, RelightMode mode = RelightMode.CLAHE)
    {
        if (mode == RelightMode.CLAHE)
        {
            // Delegate to ImageEnhanceService for CLAHE
            _enhancer.ApplyClaheInPlace(image, clipLimit: 2.0, tileGridSize: 8);
        }
        else
        {
            // Simple histogram equalization
            using var lab = new Mat();
            Cv2.CvtColor(image, lab, ColorConversionCodes.BGR2Lab);
            var channels = Cv2.Split(lab);
            Cv2.EqualizeHist(channels[0], channels[0]);
            Cv2.Merge(channels, lab);
            Cv2.CvtColor(lab, image, ColorConversionCodes.Lab2BGR);
            foreach (var ch in channels) ch.Dispose();
        }
    }

    private double CalculateBlurScore(Mat image)
    {
        // Laplacian variance - higher = sharper
        using var gray = new Mat();
        using var laplacian = new Mat();

        Cv2.CvtColor(image, gray, ColorConversionCodes.BGR2GRAY);
        Cv2.Laplacian(gray, laplacian, MatType.CV_64F);

        Cv2.MeanStdDev(laplacian, out _, out Scalar stddev);
        return stddev.Val0 * stddev.Val0; // Variance
    }

    public void Dispose()
    {
        _blazeFace.Dispose();
    }
}

#region Models

public enum CaptureStatus
{
    Success,
    Failed
}

/// <summary>
/// وضع تحسين الإضاءة
/// </summary>
public enum RelightMode
{
    Histogram,  // تحسين سريع
    CLAHE       // تحسين متقدم
}

public class CaptureOptions
{
    public bool AutoCrop { get; set; } = true;       // OpenCV Haar Cascade
    public bool AutoRelight { get; set; } = true;    // SimpleRelighter
    public RelightMode RelightMode { get; set; } = RelightMode.CLAHE;
}

public class CaptureResult
{
    public CaptureStatus Status { get; set; }
    public byte[]? ProcessedImageBytes { get; set; }
    public string? ErrorMessage { get; set; }
    public bool FaceDetected { get; set; }
    public bool RelightApplied { get; set; }
    public double BlurScore { get; set; }
    public bool IsSharp { get; set; }
}

#endregion
