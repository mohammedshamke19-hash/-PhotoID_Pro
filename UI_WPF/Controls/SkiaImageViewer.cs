using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;
using SkiaSharp.Views.Desktop;
using SkiaSharp.Views.WPF;

namespace UI_WPF.Controls;

/// <summary>
/// محرك عرض صور عالي الأداء بـ SkiaSharp.
/// يدعم Zoom (عجلة الماوس) + Pan (سحب) + Double-click (إعادة ضبط).
/// يمكن ربطه بـ BitmapSource من ViewModel.
/// </summary>
public class SkiaImageViewer : SKElement
{
    #region Dependency Properties

    public static readonly DependencyProperty ImageSourceProperty =
        DependencyProperty.Register(
            nameof(ImageSource),
            typeof(BitmapSource),
            typeof(SkiaImageViewer),
            new PropertyMetadata(null, OnImageSourceChanged));

    /// <summary>مصدر الصورة (BitmapSource) — قابل للربط من XAML.</summary>
    public BitmapSource? ImageSource
    {
        get => (BitmapSource?)GetValue(ImageSourceProperty);
        set => SetValue(ImageSourceProperty, value);
    }

    public static readonly DependencyProperty StretchModeProperty =
        DependencyProperty.Register(
            nameof(StretchMode),
            typeof(Stretch),
            typeof(SkiaImageViewer),
            new PropertyMetadata(Stretch.Uniform, OnPropertyInvalidate));

    /// <summary>وضع التمدد: Uniform أو Fill أو None.</summary>
    public Stretch StretchMode
    {
        get => (Stretch)GetValue(StretchModeProperty);
        set => SetValue(StretchModeProperty, value);
    }

    public static readonly DependencyProperty CheckerBackgroundProperty =
        DependencyProperty.Register(
            nameof(CheckerBackground),
            typeof(bool),
            typeof(SkiaImageViewer),
            new PropertyMetadata(true, OnPropertyInvalidate));

    /// <summary>عرض خلفية شطرنج (شفافية).</summary>
    public bool CheckerBackground
    {
        get => (bool)GetValue(CheckerBackgroundProperty);
        set => SetValue(CheckerBackgroundProperty, value);
    }

    public static readonly DependencyProperty LowQualityRenderingProperty =
        DependencyProperty.Register(
            nameof(LowQualityRendering),
            typeof(bool),
            typeof(SkiaImageViewer),
            new PropertyMetadata(false, OnPropertyInvalidate));

    /// <summary>يفضّل السرعة على الجودة أثناء الضغط.</summary>
    public bool LowQualityRendering
    {
        get => (bool)GetValue(LowQualityRenderingProperty);
        set => SetValue(LowQualityRenderingProperty, value);
    }

    public static readonly DependencyProperty ShowGuideLinesProperty =
        DependencyProperty.Register(
            nameof(ShowGuideLines),
            typeof(bool),
            typeof(SkiaImageViewer),
            new PropertyMetadata(false, OnPropertyInvalidate));

    /// <summary>إظهار/إخفاء خطوط الأدلة على الطبقات.</summary>
    public bool ShowGuideLines
    {
        get => (bool)GetValue(ShowGuideLinesProperty);
        set => SetValue(ShowGuideLinesProperty, value);
    }

    public static readonly DependencyProperty GuideLineColorProperty =
        DependencyProperty.Register(
            nameof(GuideLineColor),
            typeof(Color),
            typeof(SkiaImageViewer),
            new PropertyMetadata(Colors.Red, OnPropertyInvalidate));

    /// <summary>لون خطوط الأدلة (افتراضي: أحمر).</summary>
    public Color GuideLineColor
    {
        get => (Color)GetValue(GuideLineColorProperty);
        set => SetValue(GuideLineColorProperty, value);
    }

    #endregion

    #region State

    private SKBitmap? _bitmap;
    private float _zoom = 1f;
    private float _panX, _panY;
    private Point _lastMouse;
    private bool _isPanning;

    private const float MinZoom = 0.1f;
    private const float MaxZoom = 10f;
    private const float ZoomStep = 1.15f;

    #endregion

    private DateTime _lastClickTime = DateTime.MinValue;

    public SkiaImageViewer()
    {
        ClipToBounds = true;
        Focusable = true;

        MouseWheel += OnMouseWheel;
        MouseLeftButtonDown += OnMouseDown;
        MouseLeftButtonUp += OnMouseUp;
        MouseMove += OnMouseMove;
    }

    #region Property Changed Handlers

    private static void OnImageSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SkiaImageViewer viewer)
        {
            viewer.UpdateBitmap(e.NewValue as BitmapSource);
            viewer.ResetView();
            viewer.InvalidateVisual();
        }
    }

    private static void OnPropertyInvalidate(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        (d as SkiaImageViewer)?.InvalidateVisual();
    }

    #endregion

    #region Bitmap Conversion

    private void UpdateBitmap(BitmapSource? source)
    {
        _bitmap?.Dispose();
        _bitmap = null;

        if (source == null) return;

        _bitmap = ConvertToSkBitmap(source);
    }

    /// <summary>تحويل WPF BitmapSource → SKBitmap (نسخ بايتات مباشرة).</summary>
    public static SKBitmap? ConvertToSkBitmap(BitmapSource source)
    {
        if (source == null) return null;

        // Ensure Bgra32 format
        BitmapSource converted;
        if (source.Format != PixelFormats.Bgra32)
        {
            var conv = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            conv.Freeze();
            converted = conv;
        }
        else
        {
            converted = source;
        }

        int w = converted.PixelWidth;
        int h = converted.PixelHeight;
        int stride = w * 4;
        byte[] pixels = new byte[stride * h];
        converted.CopyPixels(pixels, stride, 0);

        var info = new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        var bitmap = new SKBitmap(info);

        unsafe
        {
            fixed (byte* ptr = pixels)
            {
                bitmap.InstallPixels(info, (IntPtr)ptr, stride);
                // InstallPixels doesn't copy, so we must copy manually
            }
        }

        // Safe copy approach
        var safeBitmap = new SKBitmap(info);
        var pixelSpan = safeBitmap.GetPixelSpan();
        pixels.AsSpan().CopyTo(System.Runtime.InteropServices.MemoryMarshal.AsBytes(
            System.Runtime.InteropServices.MemoryMarshal.Cast<byte, byte>(pixelSpan)));

        bitmap.Dispose();
        return safeBitmap;
    }

    /// <summary>تحويل OpenCV Mat → SKBitmap (عبر مصفوفة البايتات).</summary>
    public static SKBitmap? ConvertFromMat(OpenCvSharp.Mat mat)
    {
        if (mat == null || mat.Empty()) return null;

        // Ensure BGR or BGRA
        var src = mat;
        bool dispose = false;

        if (mat.Channels() == 1)
        {
            src = new OpenCvSharp.Mat();
            OpenCvSharp.Cv2.CvtColor(mat, src, OpenCvSharp.ColorConversionCodes.GRAY2BGRA);
            dispose = true;
        }
        else if (mat.Channels() == 3)
        {
            src = new OpenCvSharp.Mat();
            OpenCvSharp.Cv2.CvtColor(mat, src, OpenCvSharp.ColorConversionCodes.BGR2BGRA);
            dispose = true;
        }

        int w = src.Width, h = src.Height;
        var info = new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        var bitmap = new SKBitmap(info);

        // Copy pixel data
        src.GetArray(out byte[] data);
        var destSpan = bitmap.GetPixelSpan();
        data.AsSpan().CopyTo(System.Runtime.InteropServices.MemoryMarshal.AsBytes(
            System.Runtime.InteropServices.MemoryMarshal.Cast<byte, byte>(destSpan)));

        if (dispose) src.Dispose();
        return bitmap;
    }

    #endregion

    #region Rendering

    protected override void OnPaintSurface(SKPaintSurfaceEventArgs e)
    {
        var canvas = e.Surface.Canvas;
        var canvasW = e.Info.Width;
        var canvasH = e.Info.Height;

        canvas.Clear(SKColors.Transparent);

        if (_bitmap == null)
        {
            // Draw placeholder
            using var paint = new SKPaint
            {
                Color = new SKColor(40, 50, 68),
                IsAntialias = true
            };
            canvas.DrawRect(0, 0, canvasW, canvasH, paint);
            return;
        }

        // Checker background for transparency
        if (CheckerBackground)
        {
            if (LowQualityRendering)
            {
                using var bg = new SKPaint { Color = new SKColor(35, 45, 60) };
                canvas.DrawRect(0, 0, canvasW, canvasH, bg);
            }
            else
            {
                DrawCheckerboard(canvas, canvasW, canvasH);
            }
        }

        // Calculate fit scale
        float fitScale = Math.Min(
            (float)canvasW / _bitmap.Width,
            (float)canvasH / _bitmap.Height);

        // Apply zoom and pan
        float totalScale = fitScale * _zoom;
        float imgW = _bitmap.Width * totalScale;
        float imgH = _bitmap.Height * totalScale;

        float offsetX = (canvasW - imgW) / 2f + _panX * totalScale;
        float offsetY = (canvasH - imgH) / 2f + _panY * totalScale;

        canvas.Save();
        canvas.Translate(offsetX, offsetY);
        canvas.Scale(totalScale);

#pragma warning disable CS0618
        using var imgPaint = new SKPaint
        {
            FilterQuality = LowQualityRendering
                ? SKFilterQuality.Low
                : (_zoom > 2f ? SKFilterQuality.None : SKFilterQuality.Medium),
            IsAntialias = !LowQualityRendering
        };
#pragma warning restore CS0618

        canvas.DrawBitmap(_bitmap, 0, 0, imgPaint);
        canvas.Restore();
    }

    private static void DrawCheckerboard(SKCanvas canvas, int w, int h)
    {
        const int size = 12;
        using var light = new SKPaint { Color = new SKColor(45, 55, 72) };
        using var dark = new SKPaint { Color = new SKColor(35, 45, 60) };

        for (int y = 0; y < h; y += size)
        {
            for (int x = 0; x < w; x += size)
            {
                bool isLight = ((x / size) + (y / size)) % 2 == 0;
                canvas.DrawRect(x, y, size, size, isLight ? light : dark);
            }
        }
    }

    #endregion

    #region Zoom & Pan

    private void OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        float factor = e.Delta > 0 ? ZoomStep : 1f / ZoomStep;
        float newZoom = _zoom * factor;
        newZoom = Math.Clamp(newZoom, MinZoom, MaxZoom);

        // Zoom toward cursor position
        var pos = e.GetPosition(this);
        float canvasW = (float)ActualWidth;
        float canvasH = (float)ActualHeight;

        // Adjust pan so zoom centers on mouse
        float cx = (float)pos.X - canvasW / 2f;
        float cy = (float)pos.Y - canvasH / 2f;
        float ratio = 1f - newZoom / _zoom;

        _panX += cx * ratio / newZoom;
        _panY += cy * ratio / newZoom;

        _zoom = newZoom;
        InvalidateVisual();
        e.Handled = true;
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            // Double-click detection
            var now = DateTime.UtcNow;
            if ((now - _lastClickTime).TotalMilliseconds < 400)
            {
                ResetView();
                InvalidateVisual();
                _lastClickTime = DateTime.MinValue;
                e.Handled = true;
                return;
            }
            _lastClickTime = now;

            _isPanning = true;
            _lastMouse = e.GetPosition(this);
            CaptureMouse();
            e.Handled = true;
        }
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_isPanning)
        {
            _isPanning = false;
            ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isPanning) return;

        var pos = e.GetPosition(this);
        float dx = (float)(pos.X - _lastMouse.X);
        float dy = (float)(pos.Y - _lastMouse.Y);

        if (_bitmap != null)
        {
            float fitScale = Math.Min(
                (float)ActualWidth / _bitmap.Width,
                (float)ActualHeight / _bitmap.Height);
            float totalScale = fitScale * _zoom;

            _panX += dx / totalScale;
            _panY += dy / totalScale;
        }

        _lastMouse = pos;
        InvalidateVisual();
    }

    /// <summary>إعادة الضبط: zoom=1, pan=0.</summary>
    public void ResetView()
    {
        _zoom = 1f;
        _panX = 0f;
        _panY = 0f;
    }

    /// <summary>نسبة الزووم الحالية.</summary>
    public float CurrentZoom => _zoom;

    #endregion
}
