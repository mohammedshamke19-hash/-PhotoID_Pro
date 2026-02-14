using System;
using System.Collections.Generic;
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
/// Face detection and 6-point landmark extraction using BlazeFace (Quantized) ONNX.
/// Input:  128×128 RGB, normalized to [-1, 1].
/// Output: bounding box + 6 landmarks (right eye, left eye, nose, mouth, right ear, left ear) + confidence.
/// </summary>
public sealed class BlazeFaceService : IDisposable
{
    private InferenceSession? _session;
    private readonly object _lock = new();
    private bool _disposed;

    private const int ModelSize = 128;
    private const float ConfidenceThreshold = 0.75f;
    private const float NmsIouThreshold = 0.3f;

    #region Model Resolution

    private static string GetModelPath()
    {
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;

        var candidates = new[]
        {
            Path.Combine(baseDir, "BlazeFace", "blaze.onnx"),
            Path.Combine(baseDir, "..", "..", "..", "BlazeFace", "blaze.onnx"),
            Path.Combine(baseDir, "..", "..", "..", "..", "BlazeFace", "blaze.onnx"),
        };

        foreach (var c in candidates)
        {
            var full = Path.GetFullPath(c);
            if (File.Exists(full)) return full;
        }

        // Absolute fallback
        var hardcoded = @"c:\Users\Mohammed\Desktop\ptoh3\PhotoID_Pro\BlazeFace\blaze.onnx";
        if (File.Exists(hardcoded)) return hardcoded;

        throw new FileNotFoundException("BlazeFace model not found. Searched near: " + baseDir);
    }

    private InferenceSession EnsureSession()
    {
        if (_session != null) return _session;

        lock (_lock)
        {
            if (_session != null) return _session;

            var modelPath = GetModelPath();
            Log.Information("[BlazeFace] Loading model from {Path}", modelPath);

            var opts = new SessionOptions
            {
                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                ExecutionMode = ExecutionMode.ORT_SEQUENTIAL
            };
            opts.AppendExecutionProvider_CPU(0);

            _session = new InferenceSession(modelPath, opts);
            Log.Information("[BlazeFace] Model loaded. Inputs: {In}, Outputs: {Out}",
                string.Join(", ", _session.InputMetadata.Keys),
                string.Join(", ", _session.OutputMetadata.Keys));

            return _session;
        }
    }

    #endregion

    #region Public API

    /// <summary>
    /// Detect faces and landmarks in image bytes.
    /// Returns list of detections sorted by confidence (highest first).
    /// </summary>
    public async Task<List<FaceDetection>> DetectFacesAsync(byte[] imageBytes, CancellationToken ct = default)
    {
        return await Task.Run(() => DetectFaces(imageBytes, ct), ct);
    }

    /// <summary>
    /// Detect the primary (largest/highest confidence) face.
    /// Returns null if no face detected.
    /// </summary>
    public async Task<FaceDetection?> DetectPrimaryFaceAsync(byte[] imageBytes, CancellationToken ct = default)
    {
        var faces = await DetectFacesAsync(imageBytes, ct);
        return faces.Count > 0 ? faces[0] : null;
    }

    /// <summary>
    /// Detect faces from an OpenCV Mat (BGR format).
    /// </summary>
    public List<FaceDetection> DetectFaces(Mat bgrImage)
    {
        if (bgrImage.Empty()) return new List<FaceDetection>();

        Cv2.ImEncode(".png", bgrImage, out byte[] bytes);
        return DetectFaces(bytes, CancellationToken.None);
    }

    #endregion

    #region Inference Core

    private List<FaceDetection> DetectFaces(byte[] imageBytes, CancellationToken ct)
    {
        try
        {
            ct.ThrowIfCancellationRequested();
            var session = EnsureSession();

            // Decode image
            using var srcMat = Mat.FromImageData(imageBytes, ImreadModes.Color);
            if (srcMat.Empty()) return new List<FaceDetection>();

            int origW = srcMat.Width, origH = srcMat.Height;

            // Convert BGR → RGB
            using var rgbMat = new Mat();
            Cv2.CvtColor(srcMat, rgbMat, ColorConversionCodes.BGR2RGB);

            // Resize to 128×128
            using var resized = new Mat();
            Cv2.Resize(rgbMat, resized, new Size(ModelSize, ModelSize), interpolation: InterpolationFlags.Linear);

            ct.ThrowIfCancellationRequested();

            // Determine input shape from model metadata
            var inputMeta = session.InputMetadata.First();
            var inputName = inputMeta.Key;
            var inputDims = inputMeta.Value.Dimensions;

            DenseTensor<float> inputTensor;
            bool isNchw = inputDims.Length == 4 && inputDims[1] == 3; // [1,3,128,128]

            if (isNchw)
            {
                // NCHW: [1, 3, 128, 128]
                inputTensor = new DenseTensor<float>(new[] { 1, 3, ModelSize, ModelSize });
                FillTensorNchw(resized, inputTensor);
            }
            else
            {
                // NHWC: [1, 128, 128, 3]
                inputTensor = new DenseTensor<float>(new[] { 1, ModelSize, ModelSize, 3 });
                FillTensorNhwc(resized, inputTensor);
            }

            ct.ThrowIfCancellationRequested();

            // Run inference
            var inputs = new[] { NamedOnnxValue.CreateFromTensor(inputName, inputTensor) };
            using var results = session.Run(inputs);

            // Parse outputs
            var detections = ParseOutputs(results, origW, origH);

            // Apply NMS
            detections = ApplyNms(detections, NmsIouThreshold);

            // Sort by confidence descending
            detections.Sort((a, b) => b.Confidence.CompareTo(a.Confidence));

            Log.Debug("[BlazeFace] Detected {Count} face(s)", detections.Count);
            return detections;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            Log.Error(ex, "[BlazeFace] Face detection failed");
            return new List<FaceDetection>();
        }
    }

    private static unsafe void FillTensorNchw(Mat resized, DenseTensor<float> tensor)
    {
        byte* ptr = (byte*)resized.DataPointer;
        int stride = (int)resized.Step();

        for (int y = 0; y < ModelSize; y++)
        {
            byte* row = ptr + y * stride;
            for (int x = 0; x < ModelSize; x++)
            {
                int idx = x * 3;
                tensor[0, 0, y, x] = (row[idx + 0] / 127.5f) - 1.0f; // R
                tensor[0, 1, y, x] = (row[idx + 1] / 127.5f) - 1.0f; // G
                tensor[0, 2, y, x] = (row[idx + 2] / 127.5f) - 1.0f; // B
            }
        }
    }

    private static unsafe void FillTensorNhwc(Mat resized, DenseTensor<float> tensor)
    {
        byte* ptr = (byte*)resized.DataPointer;
        int stride = (int)resized.Step();

        for (int y = 0; y < ModelSize; y++)
        {
            byte* row = ptr + y * stride;
            for (int x = 0; x < ModelSize; x++)
            {
                int idx = x * 3;
                tensor[0, y, x, 0] = (row[idx + 0] / 127.5f) - 1.0f; // R
                tensor[0, y, x, 1] = (row[idx + 1] / 127.5f) - 1.0f; // G
                tensor[0, y, x, 2] = (row[idx + 2] / 127.5f) - 1.0f; // B
            }
        }
    }

    #endregion

    #region Output Parsing

    private List<FaceDetection> ParseOutputs(IDisposableReadOnlyCollection<DisposableNamedOnnxValue> results, int origW, int origH)
    {
        var detections = new List<FaceDetection>();
        var resultsList = results.ToList();

        if (resultsList.Count >= 2)
        {
            // Common BlazeFace output: two tensors
            // - classificators/scores: [1, N, 1] or [1, N]
            // - regressors/boxes: [1, N, 16] or [1, N, 17]
            var tensor0 = resultsList[0].AsTensor<float>();
            var tensor1 = resultsList[1].AsTensor<float>();

            // Determine which is scores and which is boxes based on last dimension
            Tensor<float> scores, boxes;
            if (GetLastDim(tensor1) > GetLastDim(tensor0))
            {
                scores = tensor0;
                boxes = tensor1;
            }
            else
            {
                scores = tensor1;
                boxes = tensor0;
            }

            int numDetections = GetDim(boxes, 1);
            int boxDim = GetLastDim(boxes);

            for (int i = 0; i < numDetections; i++)
            {
                float confidence = GetScore(scores, i);
                // Apply sigmoid to raw logit
                confidence = Sigmoid(confidence);

                if (confidence < ConfidenceThreshold) continue;

                var det = new FaceDetection { Confidence = confidence };

                if (boxDim >= 16)
                {
                    // Box: [ymin, xmin, ymax, xmax] normalized
                    float ymin = GetBoxVal(boxes, i, 0);
                    float xmin = GetBoxVal(boxes, i, 1);
                    float ymax = GetBoxVal(boxes, i, 2);
                    float xmax = GetBoxVal(boxes, i, 3);

                    det.Box = new RectF(xmin, ymin, xmax - xmin, ymax - ymin);

                    // Landmarks: 6 pairs (y, x) starting at index 4
                    det.RightEye = new PointF(GetBoxVal(boxes, i, 5) * origW, GetBoxVal(boxes, i, 4) * origH);
                    det.LeftEye = new PointF(GetBoxVal(boxes, i, 7) * origW, GetBoxVal(boxes, i, 6) * origH);
                    det.Nose = new PointF(GetBoxVal(boxes, i, 9) * origW, GetBoxVal(boxes, i, 8) * origH);
                    det.Mouth = new PointF(GetBoxVal(boxes, i, 11) * origW, GetBoxVal(boxes, i, 10) * origH);
                    det.RightEar = new PointF(GetBoxVal(boxes, i, 13) * origW, GetBoxVal(boxes, i, 12) * origH);
                    det.LeftEar = new PointF(GetBoxVal(boxes, i, 15) * origW, GetBoxVal(boxes, i, 14) * origH);

                    // Scale box to pixel coords
                    det.BoxPixel = new Rect(
                        (int)(xmin * origW), (int)(ymin * origH),
                        (int)((xmax - xmin) * origW), (int)((ymax - ymin) * origH));
                }
                else if (boxDim == 17)
                {
                    // Single tensor format: [ymin, xmin, ymax, xmax, 6×(y,x), confidence]
                    float ymin = GetBoxVal(boxes, i, 0);
                    float xmin = GetBoxVal(boxes, i, 1);
                    float ymax = GetBoxVal(boxes, i, 2);
                    float xmax = GetBoxVal(boxes, i, 3);

                    det.Box = new RectF(xmin, ymin, xmax - xmin, ymax - ymin);

                    det.RightEye = new PointF(GetBoxVal(boxes, i, 5) * origW, GetBoxVal(boxes, i, 4) * origH);
                    det.LeftEye = new PointF(GetBoxVal(boxes, i, 7) * origW, GetBoxVal(boxes, i, 6) * origH);
                    det.Nose = new PointF(GetBoxVal(boxes, i, 9) * origW, GetBoxVal(boxes, i, 8) * origH);
                    det.Mouth = new PointF(GetBoxVal(boxes, i, 11) * origW, GetBoxVal(boxes, i, 10) * origH);
                    det.RightEar = new PointF(GetBoxVal(boxes, i, 13) * origW, GetBoxVal(boxes, i, 12) * origH);
                    det.LeftEar = new PointF(GetBoxVal(boxes, i, 15) * origW, GetBoxVal(boxes, i, 14) * origH);

                    det.BoxPixel = new Rect(
                        (int)(xmin * origW), (int)(ymin * origH),
                        (int)((xmax - xmin) * origW), (int)((ymax - ymin) * origH));
                }

                detections.Add(det);
            }
        }
        else if (resultsList.Count == 1)
        {
            // Single output tensor: [N, 17] — box(4) + landmarks(12) + confidence(1)
            var tensor = resultsList[0].AsTensor<float>();
            int numDetections = tensor.Dimensions[0];

            for (int i = 0; i < numDetections; i++)
            {
                float confidence = tensor.Dimensions[1] == 17 ? tensor[i, 16] : 0.5f;
                confidence = confidence > 1 || confidence < 0 ? Sigmoid(confidence) : confidence;

                if (confidence < ConfidenceThreshold) continue;

                float ymin = tensor[i, 0];
                float xmin = tensor[i, 1];
                float ymax = tensor[i, 2];
                float xmax = tensor[i, 3];

                var det = new FaceDetection
                {
                    Confidence = confidence,
                    Box = new RectF(xmin, ymin, xmax - xmin, ymax - ymin),
                    BoxPixel = new Rect(
                        (int)(xmin * origW), (int)(ymin * origH),
                        (int)((xmax - xmin) * origW), (int)((ymax - ymin) * origH)),
                    RightEye = new PointF(tensor[i, 5] * origW, tensor[i, 4] * origH),
                    LeftEye = new PointF(tensor[i, 7] * origW, tensor[i, 6] * origH),
                    Nose = new PointF(tensor[i, 9] * origW, tensor[i, 8] * origH),
                    Mouth = new PointF(tensor[i, 11] * origW, tensor[i, 10] * origH),
                    RightEar = new PointF(tensor[i, 13] * origW, tensor[i, 12] * origH),
                    LeftEar = new PointF(tensor[i, 15] * origW, tensor[i, 14] * origH),
                };

                detections.Add(det);
            }
        }

        return detections;
    }

    private static float GetScore(Tensor<float> t, int i)
    {
        return t.Dimensions.Length switch
        {
            3 => t[0, i, 0],
            2 => t[0, i],
            1 => t[i],
            _ => 0
        };
    }

    private static float GetBoxVal(Tensor<float> t, int i, int j)
    {
        return t.Dimensions.Length switch
        {
            3 => t[0, i, j],
            2 => t[i, j],
            _ => 0
        };
    }

    private static int GetLastDim(Tensor<float> t) => t.Dimensions[t.Dimensions.Length - 1];
    private static int GetDim(Tensor<float> t, int d) => t.Dimensions[d < t.Dimensions.Length ? d : 0];

    private static float Sigmoid(float x) => 1f / (1f + MathF.Exp(-x));

    #endregion

    #region NMS

    private static List<FaceDetection> ApplyNms(List<FaceDetection> dets, float iouThreshold)
    {
        if (dets.Count <= 1) return dets;

        dets.Sort((a, b) => b.Confidence.CompareTo(a.Confidence));
        var keep = new List<FaceDetection>();

        while (dets.Count > 0)
        {
            var best = dets[0];
            keep.Add(best);
            dets.RemoveAt(0);

            dets.RemoveAll(d => IoU(best.Box, d.Box) > iouThreshold);
        }

        return keep;
    }

    private static float IoU(RectF a, RectF b)
    {
        float x1 = Math.Max(a.X, b.X);
        float y1 = Math.Max(a.Y, b.Y);
        float x2 = Math.Min(a.X + a.Width, b.X + b.Width);
        float y2 = Math.Min(a.Y + a.Height, b.Y + b.Height);

        float inter = Math.Max(0, x2 - x1) * Math.Max(0, y2 - y1);
        float union = a.Width * a.Height + b.Width * b.Height - inter;

        return union > 0 ? inter / union : 0;
    }

    #endregion

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _session?.Dispose();
        _session = null;
    }
}

#region Models

/// <summary>
/// A single face detection result with bounding box and 6 landmarks.
/// </summary>
public class FaceDetection
{
    /// <summary>Confidence score (0-1).</summary>
    public float Confidence { get; set; }

    /// <summary>Normalized bounding box (0-1).</summary>
    public RectF Box { get; set; }

    /// <summary>Bounding box in pixel coordinates.</summary>
    public Rect BoxPixel { get; set; }

    // --- 6 Landmarks (pixel coordinates) ---
    public PointF RightEye { get; set; }
    public PointF LeftEye { get; set; }
    public PointF Nose { get; set; }
    public PointF Mouth { get; set; }
    public PointF RightEar { get; set; }
    public PointF LeftEar { get; set; }

    /// <summary>Eye center point (midpoint between both eyes).</summary>
    public PointF EyeCenter => new((RightEye.X + LeftEye.X) / 2, (RightEye.Y + LeftEye.Y) / 2);

    /// <summary>Face center point (midpoint between eye center and mouth).</summary>
    public PointF FaceCenter
    {
        get
        {
            var ec = EyeCenter;
            return new PointF((ec.X + Nose.X) / 2, (ec.Y + Nose.Y) / 2);
        }
    }

    /// <summary>Estimated face tilt angle in degrees (from eye line).</summary>
    public double TiltAngle
    {
        get
        {
            double dx = RightEye.X - LeftEye.X;
            double dy = RightEye.Y - LeftEye.Y;
            return Math.Atan2(dy, dx) * (180.0 / Math.PI);
        }
    }
}

/// <summary>Normalized rectangle (0-1 range).</summary>
public struct RectF
{
    public float X, Y, Width, Height;
    public RectF(float x, float y, float w, float h) { X = x; Y = y; Width = w; Height = h; }
}

/// <summary>Point with float coordinates.</summary>
public struct PointF
{
    public float X, Y;
    public PointF(float x, float y) { X = x; Y = y; }
}

#endregion
