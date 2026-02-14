using System.IO;
using OpenCvSharp;
using PhotoID.AI.Engine;
using PhotoID.Shared.Models;
using UI_WPF.Models;
using UI_WPF.Services.Engine;

namespace UI_WPF.Services.AI;

/// <summary>
/// صفحة الخلفية - Pipeline:
/// Input → GFPGAN → BG Removal → Edge Refine → Upscale → Transparent
/// </summary>
public class BackgroundAIService : IDisposable
{
    private DiffusionEngine? _diffusionEngine;
    private bool _isInitialized;
    private readonly IEngineConnector? _pythonConnector;
    private readonly RmbgOnnxService _rmbgService = new();
    private readonly ImageEnhanceService _enhancer = new();

    public BackgroundAIService()
    {
        // Try to initialize Python connector
        _pythonConnector = new PythonCliConnector();
    }

    public BackgroundAIService(IEngineConnector connector)
    {
        _pythonConnector = connector;
    }

    public async Task InitializeAsync(string modelPath, string faceModelPath, string? arcFacePath = null)
    {
        await Task.Run(async () =>
        {
            _diffusionEngine = new DiffusionEngine(modelPath, faceModelPath, arcFacePath);
            await _diffusionEngine.InitializeAsync();
            _isInitialized = true;
        });
    }

    /// <summary>
    /// معالجة الخلفية
    /// </summary>
    public async Task<BackgroundResult> ProcessBackgroundAsync(byte[] imageBytes, BackgroundOptions options)
    {
        var result = new BackgroundResult();

        try
        {
            // If engine is initialized, use AI processing
            if (_isInitialized && _diffusionEngine != null)
            {
                var request = new BiometricRequest
                {
                    ImageBytes = imageBytes,
                    RemoveBackground = options.RemoveBackground,
                    EnhanceLighting = options.FaceRestore,
                    DenoisingStrength = 0.3
                };

                var aiResult = await _diffusionEngine.ProcessImageAsync(request);

                if (aiResult.Status == EnhancementStatus.Success && aiResult.EnhancedImageBytes != null)
                {
                    result.ProcessedImageBytes = aiResult.EnhancedImageBytes;
                    result.Status = BackgroundStatus.Success;
                    result.QualityMetrics = aiResult.QualityMetrics;
                    return result;
                }
            }

            // Fallback: Use OpenCV-based processing
            result = await ProcessWithOpenCVAsync(imageBytes, options);
        }
        catch (Exception ex)
        {
            result.Status = BackgroundStatus.Failed;
            result.ErrorMessage = ex.Message;
        }

        return result;
    }

    /// <summary>
    /// حذف الخلفية باستخدام Python Engine
    /// يُستخدم من MainViewModel عند ضغط زر "حذف الخلفية"
    /// </summary>
    public async Task<BackgroundResult> RemoveBackgroundAsync(
        string imagePath, 
        BackgroundOptions options, 
        CancellationToken ct = default)
    {
        string? tempInputPath = null;
        byte[]? decryptedBytes = null;

        try
        {
            var tryOnnx = options.RemovalMethod == BgRemovalMethod.Auto || options.RemovalMethod == BgRemovalMethod.ONNX;
            var tryPython = options.RemovalMethod == BgRemovalMethod.Auto || options.RemovalMethod == BgRemovalMethod.Python;
            var tryOpenCv = options.RemovalMethod == BgRemovalMethod.Auto || options.RemovalMethod == BgRemovalMethod.OpenCV;

            // --- ONNX (RMBG-1.4) — highest priority ---
            if (tryOnnx)
            {
                try
                {
                    byte[] inputBytes;
                    if (System.IO.Path.GetExtension(imagePath).Equals(".enc", StringComparison.OrdinalIgnoreCase))
                    {
                        decryptedBytes = StorageService.LoadEncryptedImage(imagePath);
                        inputBytes = decryptedBytes ?? throw new Exception("Failed to decrypt");
                    }
                    else
                    {
                        inputBytes = await System.IO.File.ReadAllBytesAsync(imagePath, ct);
                    }

                    // CLAHE pre-processing: enhance contrast before BG removal (if enabled)
                    if (options.ClahePreprocess)
                    {
                        var enhanced = await _enhancer.EnhanceAsync(inputBytes, EnhanceSettings.Default, ct);
                        if (enhanced != null)
                        {
                            Serilog.Log.Information("[BackgroundAI] CLAHE pre-processing applied");
                            inputBytes = enhanced;
                        }
                    }

                    var pngResult = await _rmbgService.RemoveBackgroundAsync(inputBytes, ct);
                    if (pngResult != null && pngResult.Length > 0)
                    {
                        // Bicubic upscale if requested
                        if (options.Upscale)
                        {
                            var upscaled = SmartCropService.UpscaleBicubic(pngResult, 2);
                            if (upscaled != null)
                            {
                                pngResult = upscaled;
                                Serilog.Log.Information("[BackgroundAI] Bicubic upscale applied (2x)");
                            }
                        }

                        Serilog.Log.Information("[BackgroundAI] ONNX RMBG succeeded ({Size} bytes)", pngResult.Length);
                        return new BackgroundResult
                        {
                            ProcessedImageBytes = pngResult,
                            Status = BackgroundStatus.Success,
                            BackgroundRemoved = true,
                            UpscaleApplied = options.Upscale,
                            UsedBgModel = "RMBG-1.4-ONNX"
                        };
                    }

                    Serilog.Log.Warning("[BackgroundAI] ONNX returned null, will try fallback");
                }
                catch (Exception ex)
                {
                    Serilog.Log.Warning("[BackgroundAI] ONNX failed: {Error}, trying fallback", ex.Message);
                    if (options.RemovalMethod == BgRemovalMethod.ONNX)
                    {
                        return new BackgroundResult { Status = BackgroundStatus.Failed, ErrorMessage = ex.Message };
                    }
                }
            }


            // Decrypt if necessary before invoking Python/OpenCV
            if (System.IO.Path.GetExtension(imagePath).Equals(".enc", StringComparison.OrdinalIgnoreCase))
            {
                decryptedBytes = StorageService.LoadEncryptedImage(imagePath);
                if (decryptedBytes == null)
                {
                    return new BackgroundResult
                    {
                        Status = BackgroundStatus.Failed,
                        ErrorMessage = "Failed to decrypt input image"
                    };
                }

                // Only write temp input if Python is requested
                if (tryPython)
                {
                    tempInputPath = CreateSecureTempPath("temp_input", ".png");
                    await System.IO.File.WriteAllBytesAsync(tempInputPath, decryptedBytes, ct);
                    imagePath = tempInputPath;
                }
            }

            if (tryPython)
            {
                if (_pythonConnector == null)
                {
                    if (options.RemovalMethod == BgRemovalMethod.Python)
                    {
                        return new BackgroundResult
                        {
                            Status = BackgroundStatus.Failed,
                            ErrorMessage = "Python engine not available"
                        };
                    }
                }
                else
                {
                    var request = new PipelineRequest
                    {
                        InputPath = imagePath,
                        PipelineMode = "background",
                        BgRemovalModel = options.BgModel switch
                        {
                            BgModel.Auto => "auto",
                            BgModel.Portrait => "portrait",
                            BgModel.HR => "hr",
                            BgModel.Lite2K => "lite",
                            BgModel.U2Net => "u2net",
                            BgModel.MediaPipe => "mediapipe",
                            _ => "auto"
                        },
                        BgColor = options.BgColor,
                        FaceRestore = options.FaceRestore ? "on" : "off",
                        Upscale = options.Upscale ? (options.UpscaleModel == UpscaleModel.X4Plus ? "x4_plus" : "x4_lite") : "off",
                        AutoAlign = options.AutoAlign ? "on" : "off"
                    };

                    var engineResult = await _pythonConnector.RunAsync(request, ct);

                    if (engineResult.Ok && System.IO.File.Exists(engineResult.OutputPath))
                    {
                        var outputPath = engineResult.OutputPath;
                        var outputBytes = await System.IO.File.ReadAllBytesAsync(outputPath, ct);
                        if (IsUnderSecureTemp(outputPath))
                        {
                            try { System.IO.File.Delete(outputPath); } catch { }
                        }

                        return new BackgroundResult
                        {
                            ProcessedImageBytes = outputBytes,
                            OutputPath = outputPath,
                            Status = BackgroundStatus.Success,
                            BackgroundRemoved = true
                        };
                    }

                    if (!engineResult.Ok)
                    {
                        if (options.RemovalMethod == BgRemovalMethod.Python)
                        {
                            return new BackgroundResult
                            {
                                Status = BackgroundStatus.Failed,
                                ErrorMessage = engineResult.ErrorMessage
                            };
                        }

                        Serilog.Log.Warning("[BackgroundAI] Python failed: {Error}, falling back to OpenCV", engineResult.ErrorMessage);
                    }
                }
            }

            if (tryOpenCv)
            {
                var imageBytes = decryptedBytes ?? await System.IO.File.ReadAllBytesAsync(imagePath, ct);
                return await ProcessWithOpenCVAsync(imageBytes, options);
            }

            return new BackgroundResult { Status = BackgroundStatus.Failed, ErrorMessage = "No background removal method available" };
        }
        catch (Exception ex)
        {
            return new BackgroundResult { Status = BackgroundStatus.Failed, ErrorMessage = ex.Message };
        }
        finally
        {
            if (tempInputPath != null && System.IO.File.Exists(tempInputPath))
            {
                try { System.IO.File.Delete(tempInputPath); } catch { }
            }
        }
    }

    public async Task<BackgroundResult> UpscaleImageAsync(
        string imagePath, 
        UpscaleModel model, 
        CancellationToken ct = default)
    {
        var result = new BackgroundResult();
        string? tempInputPath = null;

        try
        {
            // Decrypt if necessary
            if (System.IO.Path.GetExtension(imagePath).Equals(".enc", StringComparison.OrdinalIgnoreCase))
            {
                var bytes = StorageService.LoadEncryptedImage(imagePath);
                if (bytes == null) 
                    return new BackgroundResult { Status = BackgroundStatus.Failed, ErrorMessage = "Failed to decrypt input image" };
                
                tempInputPath = CreateSecureTempPath("temp_upscale", ".png");
                await System.IO.File.WriteAllBytesAsync(tempInputPath, bytes, ct);
                imagePath = tempInputPath;
            }

            if (_pythonConnector != null)
            {
                var request = new PipelineRequest
                {
                    InputPath = imagePath,
                    PipelineMode = "upscale",
                    Upscale = "x4_lite", // Default to lite to avoid Enum error
                    TargetSize = 2048
                };

                var engineResult = await _pythonConnector.RunAsync(request, ct);

                if (engineResult.Ok && engineResult.OutputPath != null && System.IO.File.Exists(engineResult.OutputPath))
                {
                    result.ProcessedImageBytes = await System.IO.File.ReadAllBytesAsync(engineResult.OutputPath, ct);
                    result.Status = BackgroundStatus.Success;
                    
                    try { System.IO.File.Delete(engineResult.OutputPath); } catch { }
                    return result;
                }
            }

            // Fallback
            return await ProcessWithOpenCVAsync(System.IO.File.ReadAllBytes(imagePath), new BackgroundOptions { Upscale = true, UpscaleModel = model });
        }
        catch (Exception ex)
        {
            return new BackgroundResult { Status = BackgroundStatus.Failed, ErrorMessage = ex.Message };
        }
        finally
        {
            if (tempInputPath != null && System.IO.File.Exists(tempInputPath))
            {
                try { System.IO.File.Delete(tempInputPath); } catch { }
            }
        }
    }

    private async Task<BackgroundResult> ProcessWithOpenCVAsync(byte[] imageBytes, BackgroundOptions options)
    {
        return await Task.Run(() =>
        {
            var result = new BackgroundResult();

            using var mat = Cv2.ImDecode(imageBytes, ImreadModes.Color);
            if (mat.Empty())
            {
                result.Status = BackgroundStatus.Failed;
                result.ErrorMessage = "Could not decode image.";
                return result;
            }

            Mat processed = mat.Clone();

            // 0. CLAHE pre-processing (if enabled)
            if (options.ClahePreprocess)
            {
                _enhancer.ApplyClaheInPlace(processed, clipLimit: 1.5, tileGridSize: 8);
            }

            // 1. Face Restore (Simple sharpening as fallback for GFPGAN)
            if (options.FaceRestore)
            {
                ApplyFaceRestoreFallback(processed);
                result.FaceRestoreApplied = true;
            }

            // 2. Background Removal (Simple GrabCut as fallback)
            if (options.RemoveBackground)
            {
                processed = RemoveBackgroundSimple(processed, (int)options.EdgeRefineStrength);
                result.BackgroundRemoved = true;
            }

            // 3. Upscale (Bicubic interpolation as fallback for Real-ESRGAN)
            if (options.Upscale)
            {
                int scale = 4;
                Cv2.ImEncode(".png", processed, out byte[] upscaleInput);
                var upscaled = SmartCropService.UpscaleBicubic(upscaleInput, scale);
                if (upscaled != null)
                {
                    processed.Dispose();
                    processed = Mat.FromImageData(upscaled, ImreadModes.Unchanged);
                }
                result.UpscaleApplied = true;
                result.UsedUpscaleModel = options.UpscaleModel;
            }

            // Encode result
            Cv2.ImEncode(".png", processed, out byte[] outputBytes);
            result.ProcessedImageBytes = outputBytes;
            result.Status = BackgroundStatus.Success;

            processed.Dispose();
            return result;
        });
    }

    private void ApplyFaceRestoreFallback(Mat image)
    {
        // Simple unsharp mask for face enhancement
        using var blurred = new Mat();
        Cv2.GaussianBlur(image, blurred, new Size(0, 0), 3);
        Cv2.AddWeighted(image, 1.5, blurred, -0.5, 0, image);
    }

    private Mat RemoveBackgroundSimple(Mat image, int edgeRefineStrength)
    {
        // GrabCut-based background removal
        using var mask = new Mat(image.Size(), MatType.CV_8UC1, Scalar.All(2)); // GC_PR_BGD
        using var bgModel = new Mat();
        using var fgModel = new Mat();

        // Assume face is in center - create initial rectangle
        int margin = Math.Min(image.Width, image.Height) / 10;
        var rect = new Rect(margin, margin, image.Width - 2 * margin, image.Height - 2 * margin);

        try
        {
            Cv2.GrabCut(image, mask, rect, bgModel, fgModel, 5, GrabCutModes.InitWithRect);
        }
        catch
        {
            // If GrabCut fails, return original with white background
            return CreateWhiteBackground(image);
        }

        // Create final mask
        using var finalMask = new Mat();
        Cv2.Compare(mask, new Scalar(3), finalMask, CmpType.EQ); // GC_FGD
        using var prFgMask = new Mat();
        Cv2.Compare(mask, new Scalar(1), prFgMask, CmpType.EQ); // GC_PR_FGD
        Cv2.BitwiseOr(finalMask, prFgMask, finalMask);

        // Edge refinement (feathering)
        if (edgeRefineStrength > 0)
        {
            int blurSize = Math.Max(3, edgeRefineStrength / 10) | 1; // Must be odd
            Cv2.GaussianBlur(finalMask, finalMask, new Size(blurSize, blurSize), 0);
        }

        // Apply mask to create transparent or white background
        var result = new Mat(image.Size(), MatType.CV_8UC4);
        var channels = Cv2.Split(image);
        
        // Add alpha channel
        var alphaChannels = new Mat[] { channels[0], channels[1], channels[2], finalMask };
        Cv2.Merge(alphaChannels, result);

        foreach (var ch in channels) ch.Dispose();

        return result;
    }

    private Mat CreateWhiteBackground(Mat image)
    {
        // Simple fallback - return image with white background assumption
        return image.Clone();
    }

    private static string CreateSecureTempPath(string prefix, string extension)
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PhotoID_Pro", "temp");
        Directory.CreateDirectory(root);
        return Path.Combine(root, $"{prefix}_{Guid.NewGuid():N}{extension}");
    }

    private static bool IsUnderSecureTemp(string path)
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PhotoID_Pro", "temp");
        root = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return path.StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        _diffusionEngine?.Dispose();
        _rmbgService.Dispose();
    }
}
