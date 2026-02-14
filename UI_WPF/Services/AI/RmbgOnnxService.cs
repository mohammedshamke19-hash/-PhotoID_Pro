using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using OpenCvSharp;
using Serilog;

namespace UI_WPF.Services.AI;

/// <summary>
/// Background removal using RMBG-1.4 (Quantized) via ONNX Runtime.
/// Input:  any size image → resized to 1024×1024, RGB float, normalized.
/// Output: alpha mask → resized back to original → applied as transparency.
/// </summary>
public sealed class RmbgOnnxService : IDisposable
{
    private InferenceSession? _session;
    private readonly object _lock = new();
    private bool _disposed;

    private const int ModelSize = 1024;

    /// <summary>
    /// Resolve model path relative to the application base directory.
    /// </summary>
    private static string GetModelPath()
    {
        // Try relative to exe first, then fallback to project layout
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;

        var candidates = new[]
        {
            Path.Combine(baseDir, "RMBG-1.4(Quantized)", "model_quantized.onnx"),
            Path.Combine(baseDir, "..", "..", "..", "RMBG-1.4(Quantized)", "model_quantized.onnx"),
            // Direct project path
            Path.Combine(baseDir, "..", "..", "..", "..", "RMBG-1.4(Quantized)", "model_quantized.onnx"),
        };

        foreach (var c in candidates)
        {
            var full = Path.GetFullPath(c);
            if (File.Exists(full)) return full;
        }

        // Absolute fallback
        var hardcoded = @"c:\Users\Mohammed\Desktop\ptoh3\PhotoID_Pro\RMBG-1.4(Quantized)\model_quantized.onnx";
        if (File.Exists(hardcoded)) return hardcoded;

        throw new FileNotFoundException("RMBG-1.4 model not found. Searched near: " + baseDir);
    }

    /// <summary>
    /// Ensure the ONNX session is loaded (lazy, thread-safe).
    /// </summary>
    private InferenceSession EnsureSession()
    {
        if (_session != null) return _session;

        lock (_lock)
        {
            if (_session != null) return _session;

            var modelPath = GetModelPath();
            Log.Information("[RMBG] Loading model from {Path}", modelPath);

            var opts = new SessionOptions
            {
                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                ExecutionMode = ExecutionMode.ORT_SEQUENTIAL
            };
            opts.AppendExecutionProvider_CPU(0);

            _session = new InferenceSession(modelPath, opts);
            Log.Information("[RMBG] Model loaded. Inputs: {In}, Outputs: {Out}",
                string.Join(", ", _session.InputMetadata.Keys),
                string.Join(", ", _session.OutputMetadata.Keys));

            return _session;
        }
    }

    /// <summary>
    /// Remove background from image bytes. Returns PNG bytes with transparency.
    /// </summary>
    public async Task<byte[]?> RemoveBackgroundAsync(byte[] imageBytes, CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            try
            {
                ct.ThrowIfCancellationRequested();

                var session = EnsureSession();

                // Decode image
                using var srcMat = Mat.FromImageData(imageBytes, ImreadModes.Color);
                if (srcMat.Empty()) return null;

                int origW = srcMat.Width, origH = srcMat.Height;

                // Convert BGR → RGB
                using var rgbMat = new Mat();
                Cv2.CvtColor(srcMat, rgbMat, ColorConversionCodes.BGR2RGB);

                // Resize to 1024×1024
                using var resized = new Mat();
                Cv2.Resize(rgbMat, resized, new Size(ModelSize, ModelSize), interpolation: InterpolationFlags.Linear);

                ct.ThrowIfCancellationRequested();

                // Build input tensor: [1, 3, 1024, 1024] float32
                // Normalize: pixel / 255.0, then (x - 0.5) / 1.0 = x - 0.5
                var inputTensor = new DenseTensor<float>(new[] { 1, 3, ModelSize, ModelSize });
                
                unsafe
                {
                    byte* ptr = (byte*)resized.DataPointer;
                    int stride = (int)resized.Step();
                    
                    for (int y = 0; y < ModelSize; y++)
                    {
                        byte* row = ptr + y * stride;
                        for (int x = 0; x < ModelSize; x++)
                        {
                            int idx = x * 3;
                            float r = (row[idx + 0] / 255f) - 0.5f;
                            float g = (row[idx + 1] / 255f) - 0.5f;
                            float b = (row[idx + 2] / 255f) - 0.5f;

                            inputTensor[0, 0, y, x] = r;
                            inputTensor[0, 1, y, x] = g;
                            inputTensor[0, 2, y, x] = b;
                        }
                    }
                }

                ct.ThrowIfCancellationRequested();

                // Run inference
                var inputName = session.InputMetadata.Keys.First();
                var inputs = new[] { NamedOnnxValue.CreateFromTensor(inputName, inputTensor) };

                using var results = session.Run(inputs);
                var outputTensor = results.First().AsTensor<float>();

                ct.ThrowIfCancellationRequested();

                // Extract mask from output tensor
                // Output shape can be [1, 1, H, W] or [1, H, W]
                var dims = outputTensor.Dimensions;
                int maskH, maskW;
                Func<int, int, float> getMask;

                if (dims.Length == 4)
                {
                    maskH = dims[2]; maskW = dims[3];
                    getMask = (y, x) => outputTensor[0, 0, y, x];
                }
                else if (dims.Length == 3)
                {
                    maskH = dims[1]; maskW = dims[2];
                    getMask = (y, x) => outputTensor[0, y, x];
                }
                else
                {
                    Log.Warning("[RMBG] Unexpected output shape: {Dims}", string.Join(",", dims.ToArray()));
                    return null;
                }

                // Create mask Mat at model size
                using var maskMat = new Mat(maskH, maskW, MatType.CV_8UC1);
                unsafe
                {
                    byte* maskPtr = (byte*)maskMat.DataPointer;
                    int maskStride = (int)maskMat.Step();

                    for (int y = 0; y < maskH; y++)
                    {
                        byte* row = maskPtr + y * maskStride;
                        for (int x = 0; x < maskW; x++)
                        {
                            float val = getMask(y, x);
                            // Sigmoid if needed (values might already be 0-1)
                            if (val < 0 || val > 1) val = 1f / (1f + MathF.Exp(-val));
                            row[x] = (byte)(Math.Clamp(val, 0f, 1f) * 255f);
                        }
                    }
                }

                // Resize mask back to original dimensions
                using var fullMask = new Mat();
                Cv2.Resize(maskMat, fullMask, new Size(origW, origH), interpolation: InterpolationFlags.Linear);

                ct.ThrowIfCancellationRequested();

                // Apply mask as alpha channel → BGRA output
                using var bgraMat = new Mat();
                Cv2.CvtColor(srcMat, bgraMat, ColorConversionCodes.BGR2BGRA);

                // Split channels, replace alpha, merge
                var channels = Cv2.Split(bgraMat);
                try
                {
                    channels[3] = fullMask; // alpha = mask
                    using var result = new Mat();
                    Cv2.Merge(channels, result);

                    // Encode as PNG with alpha
                    Cv2.ImEncode(".png", result, out var pngBytes);
                    return pngBytes;
                }
                finally
                {
                    foreach (var ch in channels) ch?.Dispose();
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                Log.Error(ex, "[RMBG] Background removal failed");
                return null;
            }
        }, ct);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _session?.Dispose();
        _session = null;
    }
}
