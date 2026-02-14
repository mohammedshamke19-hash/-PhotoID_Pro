using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OpenCvSharp;
using OpenCvSharp.WpfExtensions;

namespace UI_WPF.Services;

/// <summary>
/// Real-time image adjustments for preview and export.
/// All outputs are frozen BitmapSource instances for thread-safe UI binding.
/// </summary>
public sealed class ImageProcessorService
{
    /// <summary>
    /// Applies global tone/color controls plus optional advanced effects.
    /// </summary>
    public BitmapSource Apply(
        BitmapSource source,
        double brightness = 0,
        double contrast = 0,
        double saturation = 100,
        double temperature = 0,
        double tint = 0,
        double sharpness = 0,
        double exposure = 0,
        double shadowLift = 0,
        double skinSmoothing = 0,
        double faceStrength = 0,
        bool alignmentEnabled = true,
        double alignmentRotation = 0,
        bool healingEnabled = false,
        double healingBrushSize = 32)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));

        // Normalize to BGRA32 for predictable memory layout.
        var converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        converted.Freeze();

        int width = converted.PixelWidth;
        int height = converted.PixelHeight;
        int stride = width * 4;
        byte[] pixels = new byte[stride * height];
        converted.CopyPixels(pixels, stride, 0);

        bool applyExposure = Math.Abs(exposure) > 0.001;
        bool applyBrightness = Math.Abs(brightness) > 0.001;
        bool applyContrast = Math.Abs(contrast) > 0.001;
        bool applySaturation = Math.Abs(saturation - 100.0) > 0.001;
        bool applyTemperature = Math.Abs(temperature) > 0.001;
        bool applyTint = Math.Abs(tint) > 0.001;
        bool applyShadowLift = shadowLift > 0.001;

        // Exposure: EV-like multiplier (exposure +/-50 => x0.25 .. x4.0)
        double exposureFactor = Math.Pow(2.0, exposure / 25.0);

        // Brightness offset mapped to byte range.
        double brightnessOffset = brightness * 2.55;

        // Contrast factor.
        double contrastFactor = (259.0 * (contrast + 255.0)) / (255.0 * (259.0 - contrast));

        // Saturation factor.
        double satFactor = saturation / 100.0;

        // Temperature (warm = more red, less blue).
        double tempR = temperature * 2.0;
        double tempB = -temperature * 2.0;

        // Tint (green <-> magenta).
        double tintG = -tint * 2.0;

        // Shadow lift scaling.
        double shadowLiftAmount = Math.Clamp(shadowLift, 0, 100) * 1.35;

        // Byte clamp lookup table. Input index range: -255..+511.
        byte[] clampLut = new byte[768];
        for (int i = 0; i < clampLut.Length; i++)
        {
            int value = i - 255;
            clampLut[i] = (byte)(value < 0 ? 0 : value > 255 ? 255 : value);
        }

        // Main global correction pass.
        for (int i = 0; i < pixels.Length; i += 4)
        {
            double b = pixels[i];
            double g = pixels[i + 1];
            double r = pixels[i + 2];

            if (applyExposure)
            {
                r *= exposureFactor;
                g *= exposureFactor;
                b *= exposureFactor;
            }

            if (applyBrightness)
            {
                r += brightnessOffset;
                g += brightnessOffset;
                b += brightnessOffset;
            }

            if (applyContrast)
            {
                r = contrastFactor * (r - 128) + 128;
                g = contrastFactor * (g - 128) + 128;
                b = contrastFactor * (b - 128) + 128;
            }

            if (applyShadowLift)
            {
                // Lift darker areas more aggressively than highlights.
                double luma = 0.2126 * r + 0.7152 * g + 0.0722 * b;
                double shadowWeight = 1.0 - Math.Clamp(luma / 255.0, 0.0, 1.0);
                double lift = shadowLiftAmount * shadowWeight;
                r += lift;
                g += lift;
                b += lift;
            }

            if (applySaturation)
            {
                double luma = 0.2126 * r + 0.7152 * g + 0.0722 * b;
                r = luma + satFactor * (r - luma);
                g = luma + satFactor * (g - luma);
                b = luma + satFactor * (b - luma);
            }

            if (applyTemperature)
            {
                r += tempR;
                b += tempB;
            }

            if (applyTint)
            {
                g += tintG;
            }

            int ri = (int)r + 255;
            int gi = (int)g + 255;
            int bi = (int)b + 255;

            if (ri < 0) ri = 0;
            else if (ri > 767) ri = 767;

            if (gi < 0) gi = 0;
            else if (gi > 767) gi = 767;

            if (bi < 0) bi = 0;
            else if (bi > 767) bi = 767;

            pixels[i] = clampLut[bi];
            pixels[i + 1] = clampLut[gi];
            pixels[i + 2] = clampLut[ri];
        }

        if (sharpness > 0.05)
        {
            ApplySimpleSharpness(pixels, width, height, stride, sharpness);
        }

        var intermediate = BitmapSource.Create(
            width,
            height,
            source.DpiX,
            source.DpiY,
            PixelFormats.Bgra32,
            null,
            pixels,
            stride);

        bool needsAdvancedEffects =
            skinSmoothing > 0.05 ||
            faceStrength > 0.05 ||
            healingEnabled ||
            (alignmentEnabled && Math.Abs(alignmentRotation) > 0.05);

        if (!needsAdvancedEffects)
        {
            intermediate.Freeze();
            return intermediate;
        }

        return ApplyAdvancedEffects(
            intermediate,
            skinSmoothing,
            faceStrength,
            alignmentEnabled,
            alignmentRotation,
            healingEnabled,
            healingBrushSize);
    }

    private static BitmapSource ApplyAdvancedEffects(
        BitmapSource source,
        double skinSmoothing,
        double faceStrength,
        bool alignmentEnabled,
        double alignmentRotation,
        bool healingEnabled,
        double healingBrushSize)
    {
        try
        {
            using var sourceMat = BitmapSourceConverter.ToMat(source);
            if (sourceMat.Empty())
            {
                source.Freeze();
                return source;
            }

            using var bgr = EnsureBgr(sourceMat);

            if (skinSmoothing > 0.05)
            {
                ApplySkinSmoothing(bgr, skinSmoothing);
            }

            if (healingEnabled)
            {
                ApplyHealingBlend(bgr, healingBrushSize);
            }

            if (faceStrength > 0.05)
            {
                ApplyFaceDetailBoost(bgr, faceStrength);
            }

            if (alignmentEnabled && Math.Abs(alignmentRotation) > 0.05)
            {
                using var rotated = RotateKeepFrame(bgr, alignmentRotation);
                rotated.CopyTo(bgr);
            }

            using var bgra = new Mat();
            Cv2.CvtColor(bgr, bgra, ColorConversionCodes.BGR2BGRA);

            var result = BitmapSourceConverter.ToBitmapSource(bgra);
            result.Freeze();
            return result;
        }
        catch
        {
            // Keep editor responsive even if advanced effects fail.
            source.Freeze();
            return source;
        }
    }

    private static Mat EnsureBgr(Mat source)
    {
        if (source.Channels() == 3)
        {
            return source.Clone();
        }

        var bgr = new Mat();
        if (source.Channels() == 4)
        {
            Cv2.CvtColor(source, bgr, ColorConversionCodes.BGRA2BGR);
        }
        else if (source.Channels() == 1)
        {
            Cv2.CvtColor(source, bgr, ColorConversionCodes.GRAY2BGR);
        }
        else
        {
            source.CopyTo(bgr);
        }

        return bgr;
    }

    private static void ApplySkinSmoothing(Mat bgr, double smoothingPercent)
    {
        double amount = Math.Clamp(smoothingPercent / 100.0, 0.0, 1.0);
        int diameter = amount switch
        {
            < 0.34 => 5,
            < 0.68 => 7,
            _ => 9
        };

        double sigma = 20 + amount * 50;
        using var smoothed = new Mat();
        Cv2.BilateralFilter(bgr, smoothed, diameter, sigma, sigma);

        double blend = 0.12 + amount * 0.68;
        Cv2.AddWeighted(bgr, 1.0 - blend, smoothed, blend, 0, bgr);
    }

    private static void ApplyFaceDetailBoost(Mat bgr, double faceStrength)
    {
        double amount = Math.Clamp(faceStrength / 100.0, 0.0, 1.0);

        using var lab = new Mat();
        Cv2.CvtColor(bgr, lab, ColorConversionCodes.BGR2Lab);

        Mat[] channels = Cv2.Split(lab);
        try
        {
            using var clahe = Cv2.CreateCLAHE(1.8 + amount * 2.2, new OpenCvSharp.Size(8, 8));
            using var lEnhanced = new Mat();
            clahe.Apply(channels[0], lEnhanced);

            double lumaBlend = 0.2 + amount * 0.6;
            Cv2.AddWeighted(channels[0], 1.0 - lumaBlend, lEnhanced, lumaBlend, 0, channels[0]);

            Cv2.Merge(channels, lab);

            using var enhancedBgr = new Mat();
            Cv2.CvtColor(lab, enhancedBgr, ColorConversionCodes.Lab2BGR);

            double blend = 0.15 + amount * 0.65;
            Cv2.AddWeighted(bgr, 1.0 - blend, enhancedBgr, blend, 0, bgr);
        }
        finally
        {
            foreach (var channel in channels)
            {
                channel.Dispose();
            }
        }
    }

    private static void ApplyHealingBlend(Mat bgr, double brushSize)
    {
        int kernel = NormalizeKernelSize(brushSize);
        using var median = new Mat();
        Cv2.MedianBlur(bgr, median, kernel);

        double normalizedKernel = (kernel - 3) / 8.0;
        double blend = 0.12 + normalizedKernel * 0.28;
        Cv2.AddWeighted(bgr, 1.0 - blend, median, blend, 0, bgr);
    }

    private static int NormalizeKernelSize(double brushSize)
    {
        double normalized = (Math.Clamp(brushSize, 5, 120) - 5) / 115.0;
        int kernel = 3 + (int)Math.Round(normalized * 8.0);
        if ((kernel & 1) == 0)
        {
            kernel++;
        }

        return Math.Clamp(kernel, 3, 11);
    }

    private static Mat RotateKeepFrame(Mat source, double angle)
    {
        var center = new Point2f((source.Width - 1) / 2f, (source.Height - 1) / 2f);
        using var transform = Cv2.GetRotationMatrix2D(center, angle, 1.0);

        var rotated = new Mat(source.Size(), source.Type());
        Cv2.WarpAffine(
            source,
            rotated,
            transform,
            source.Size(),
            InterpolationFlags.Linear,
            BorderTypes.Reflect101);

        return rotated;
    }

    /// <summary>
    /// Simple 3x3 unsharp-mask style sharpening.
    /// </summary>
    private static void ApplySimpleSharpness(byte[] pixels, int width, int height, int stride, double amount)
    {
        double strength = amount / 4.0; // 0..5 => 0..1.25
        byte[] original = new byte[pixels.Length];
        Buffer.BlockCopy(pixels, 0, original, 0, pixels.Length);

        for (int y = 1; y < height - 1; y++)
        {
            for (int x = 1; x < width - 1; x++)
            {
                int idx = y * stride + x * 4;

                for (int c = 0; c < 3; c++)
                {
                    int sum =
                        original[idx - stride - 4 + c] + original[idx - stride + c] + original[idx - stride + 4 + c] +
                        original[idx - 4 + c] + original[idx + c] + original[idx + 4 + c] +
                        original[idx + stride - 4 + c] + original[idx + stride + c] + original[idx + stride + 4 + c];

                    double blur = sum / 9.0;
                    double sharp = original[idx + c] + strength * (original[idx + c] - blur);
                    pixels[idx + c] = (byte)(sharp < 0 ? 0 : sharp > 255 ? 255 : (int)sharp);
                }
            }
        }
    }

    /// <summary>
    /// Creates a low-resolution preview for responsive slider updates.
    /// </summary>
    public BitmapSource CreatePreview(BitmapSource source, int maxEdge)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));

        int width = source.PixelWidth;
        int height = source.PixelHeight;
        double scale = Math.Min(1.0, maxEdge / (double)Math.Max(width, height));
        if (scale >= 0.999)
        {
            var clone = source.Clone();
            clone.Freeze();
            return clone;
        }

        var transform = new ScaleTransform(scale, scale);
        var preview = new TransformedBitmap(source, transform);
        preview.Freeze();
        return preview;
    }

    /// <summary>
    /// Crops the image to the specified rectangle.
    /// </summary>
    public BitmapSource Crop(BitmapSource source, System.Windows.Rect rect)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));
        
        // Ensure rect is within bounds
        int x = (int)Math.Max(0, rect.X);
        int y = (int)Math.Max(0, rect.Y);
        int w = (int)Math.Min(source.PixelWidth - x, rect.Width);
        int h = (int)Math.Min(source.PixelHeight - y, rect.Height);

        if (w <= 0 || h <= 0) return source;

        var cropped = new CroppedBitmap(source, new System.Windows.Int32Rect(x, y, w, h));
        cropped.Freeze();
        return cropped;
    }

    /// <summary>
    /// Rotates the image by 90 degrees clockwise or counter-clockwise.
    /// </summary>
    public BitmapSource Rotate(BitmapSource source, double angle)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));

        var transform = new RotateTransform(angle);
        var rotated = new TransformedBitmap(source, transform);
        rotated.Freeze();
        return rotated;
    }
}
