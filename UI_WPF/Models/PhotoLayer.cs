using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using SkiaSharp;
using Serilog;

namespace UI_WPF.Models;

/// <summary>
/// فئة الطبقة الفوتوغرافية مع نظام التحميل الكسول (Lazy Loading)
/// تحمل الصورة من القرص فقط عند الحاجة وتحررها عند عدم الاستخدام
/// </summary>
public class PhotoLayer : IDisposable, INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    /// <summary>
    /// حقل خاص يخزن الصورة في الذاكرة (تحميل كسول)
    /// </summary>
    private SKBitmap? _image;

    /// <summary>
    /// بيانات الطبقة الأساسية والخفيفة
    /// </summary>
    private readonly LayerMetadata _metadata;

    /// <summary>
    /// يشير إلى ما إذا تم تحرير الموارد بالفعل
    /// </summary>
    private bool _disposed = false;

    /// <summary>
    /// معرف فريد للطبقة
    /// </summary>
    public Guid Id { get; }

    /// <summary>
    /// وضع الدمج للطبقة (Blend Mode)
    /// </summary>
    public BlendMode BlendMode { get; set; } = BlendMode.Normal;

    /// <summary>
    /// قناع الطبقة (Layer Mask)
    /// </summary>
    public LayerMask? Mask { get; set; }

    /// <summary>
    /// اسم الطبقة
    /// </summary>
    public string Name
    {
        get => _metadata.Name;
        set
        {
            if (string.Equals(_metadata.Name, value, StringComparison.Ordinal))
            {
                return;
            }

            _metadata.Name = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// حالة ظهور الطبقة
    /// </summary>
    public bool IsVisible
    {
        get => _metadata.IsVisible;
        set
        {
            if (_metadata.IsVisible == value)
            {
                return;
            }

            _metadata.IsVisible = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// مستوى شفافية الطبقة (0-1)
    /// </summary>
    public float Opacity
    {
        get => _metadata.Opacity;
        set
        {
            var normalized = Math.Clamp(value, 0f, 1f);
            if (Math.Abs(_metadata.Opacity - normalized) <= 0.0001f)
            {
                return;
            }

            _metadata.Opacity = normalized;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// الحصول على بيانات الصورة (خاصية معاونة)
    /// </summary>
    public SKBitmap? ImageData => GetImage();

    /// <summary>
    /// عرض الطبقة بالبكسل
    /// </summary>
    public int Width => _metadata.Width;

    /// <summary>
    /// ارتفاع الطبقة بالبكسل
    /// </summary>
    public int Height => _metadata.Height;

    /// <summary>
    /// مسار ملف الصورة الأصلي
    /// </summary>
    public string? SourcePath => _metadata.SourcePath;

    /// <summary>
    /// صورة معاينة صغيرة للطبقة (50x50 تقريباً)
    /// </summary>
    public SKImage? Thumbnail => _metadata.Thumbnail;

    /// <summary>
    /// منشئ الفئة - ينشئ طبقة جديدة
    /// </summary>
    /// <param name="name">اسم الطبقة</param>
    /// <param name="image">الصورة الأولية (اختيارية)</param>
    /// <param name="isVisible">حالة الظهور الأولية</param>
    public PhotoLayer(string name, SKBitmap? image = null, bool isVisible = true)
    {
        Id = Guid.NewGuid();
        _metadata = new LayerMetadata(name, image?.Width ?? 1, image?.Height ?? 1);
        _image = image;
        _metadata.IsVisible = isVisible;

        Log.Debug("تم إنشاء طبقة جديدة: {LayerId} ({LayerName})", Id, name);
    }

    /// <summary>
    /// منشئ الفئة - ينشئ طبقة من بيانات موجودة
    /// </summary>
    /// <param name="metadata">بيانات الطبقة</param>
    /// <param name="image">الصورة الأولية (اختيارية)</param>
    public PhotoLayer(LayerMetadata metadata, SKBitmap? image = null)
    {
        Id = Guid.NewGuid();
        _metadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
        _image = image;

        Log.Debug("تم إنشاء طبقة من بيانات موجودة: {LayerId}", Id);
    }

    /// <summary>
    /// الحصول على الصورة مع التحميل الكسول
    /// يتم التحميل مرة واحدة فقط ويتم تخزينها مؤقتاً
    /// </summary>
    /// <returns>الصورة المحملة أو null إذا لم يتمكن من التحميل</returns>
    public SKBitmap? GetImage()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(PhotoLayer));

        // إذا كانت الصورة محملة بالفعل، أرجعها
        if (_image != null)
            return _image;

        // إذا كان هناك مسار ملف، حاول تحميل الصورة
        if (!string.IsNullOrEmpty(_metadata.SourcePath) && System.IO.File.Exists(_metadata.SourcePath))
        {
            try
            {
                _image = SKBitmap.Decode(_metadata.SourcePath);
                Log.Information("تم تحميل الصورة من {SourcePath}", _metadata.SourcePath);
                return _image;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "خطأ في تحميل الصورة من {SourcePath}", _metadata.SourcePath);
                return null;
            }
        }

        return null;
    }

    /// <summary>
    /// تحرير الصورة من الذاكرة لتوفير موارد النظام
    /// الصورة يمكن إعادة تحميلها لاحقاً من الملف إن وجد
    /// </summary>
    public void UnloadImage()
    {
        if (_image != null)
        {
            _image.Dispose();
            _image = null;
            OnPropertyChanged(nameof(ImageData));
            Log.Debug("تم تحرير صورة الطبقة من الذاكرة: {LayerId}", Id);
        }
    }

    /// <summary>
    /// تعيين مسار ملف الصورة الأصلي
    /// </summary>
    /// <param name="sourcePath">المسار الجديد</param>
    public void SetSourcePath(string sourcePath)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(PhotoLayer));

        UnloadImage();
        _metadata.SourcePath = sourcePath;
        OnPropertyChanged(nameof(SourcePath));

        Log.Debug("تم تعيين مسار ملف الطبقة: {SourcePath}", sourcePath);
    }

    /// <summary>
    /// تحديث صورة الطبقة مباشرة
    /// </summary>
    /// <param name="image">الصورة الجديدة</param>
    public void SetImage(SKBitmap? image)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(PhotoLayer));

        UnloadImage();
        _image = image;
        OnPropertyChanged(nameof(ImageData));

        if (image != null)
        {
            _metadata.Width = image.Width;
            _metadata.Height = image.Height;
            OnPropertyChanged(nameof(Width));
            OnPropertyChanged(nameof(Height));
            Log.Debug("تم تعيين صورة جديدة للطبقة: {LayerId} ({Width}x{Height})", Id, image.Width, image.Height);
        }
    }

    /// <summary>
    /// إنشاء صورة معاينة صغيرة من الصورة الحالية
    /// </summary>
    /// <param name="maxWidth">الحد الأقصى لعرض المعاينة</param>
    /// <param name="maxHeight">الحد الأقصى لارتفاع المعاينة</param>
    public void CreateThumbnail(int maxWidth = 50, int maxHeight = 50)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(PhotoLayer));

        var image = GetImage();
        if (image == null)
            return;

        try
        {
            float scale = Math.Min((float)maxWidth / image.Width, (float)maxHeight / image.Height);
            int newWidth = Math.Max(1, (int)(image.Width * scale));
            int newHeight = Math.Max(1, (int)(image.Height * scale));

            // استخدم طريقة مختلفة لتغيير حجم الصورة
            using (var surface = SKSurface.Create(new SKImageInfo(newWidth, newHeight)))
            {
                surface.Canvas.DrawBitmap(image, new SKRect(0, 0, newWidth, newHeight));
                var thumbnail = surface.Snapshot();
                _metadata.SetThumbnail(thumbnail);
                OnPropertyChanged(nameof(Thumbnail));
            }

            Log.Debug("تم إنشاء صورة معاينة للطبقة: {LayerId} ({Width}x{Height})", Id, newWidth, newHeight);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "خطأ في إنشاء صورة معاينة للطبقة {LayerId}", Id);
        }
    }

    /// <summary>
    /// تحرير جميع موارد الطبقة
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        UnloadImage();
        _metadata?.Dispose();

        _disposed = true;
        GC.SuppressFinalize(this);

        Log.Debug("تم تحرير موارد الطبقة: {LayerId}", Id);
    }

    /// <summary>
    /// نسخ الطبقة
    /// Clone Layer
    /// </summary>
    public PhotoLayer Clone()
    {
        var cloned = new PhotoLayer(Name, GetImage()?.Copy(), IsVisible)
        {
            BlendMode = BlendMode
        };
        if (Mask != null)
            cloned.Mask = Mask.Clone();
        return cloned;
    }

    /// <summary>
    /// مُحلل نهائي للتأكد من تحرير الموارد
    /// </summary>
    ~PhotoLayer()
    {
        Dispose();
    }
}
