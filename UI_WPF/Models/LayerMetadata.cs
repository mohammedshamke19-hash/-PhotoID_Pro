using System;
using SkiaSharp;

namespace UI_WPF.Models;

/// <summary>
/// فئة بيانات خفيفة الوزن لتخزين معلومات الطبقة الأساسية
/// تحتوي على البيانات الضرورية لتعريف الطبقة دون تحميل الصورة الكاملة
/// </summary>
public class LayerMetadata : IDisposable
{
    /// <summary>
    /// اسم الطبقة الفريد
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// هل الطبقة مرئية أم مخفية
    /// </summary>
    public bool IsVisible { get; set; } = true;

    /// <summary>
    /// عتامة الطبقة من 0 إلى 1 (0 = شفافة تماماً، 1 = معتمة تماماً)
    /// </summary>
    public float Opacity { get; set; } = 1.0f;

    /// <summary>
    /// عرض الطبقة بالبكسل
    /// </summary>
    public int Width { get; set; }

    /// <summary>
    /// ارتفاع الطبقة بالبكسل
    /// </summary>
    public int Height { get; set; }

    /// <summary>
    /// مسار ملف الصورة الأصلي
    /// </summary>
    public string SourcePath { get; set; } = string.Empty;

    /// <summary>
    /// صورة مصغرة للطبقة لعرضها في الواجهة مباشرة (50x50 أو أقل)
    /// </summary>
    public SKImage? Thumbnail { get; private set; }

    /// <summary>
    /// منشئ فئة LayerMetadata
    /// </summary>
    public LayerMetadata()
    {
    }

    /// <summary>
    /// منشئ مع معاملات أساسية
    /// </summary>
    public LayerMetadata(string name, int width, int height)
    {
        Name = name;
        Width = width;
        Height = height;
    }

    /// <summary>
    /// إنشاء نسخة عميقة من البيانات الوصفية
    /// </summary>
    /// <returns>نسخة جديدة من LayerMetadata</returns>
    public LayerMetadata Clone()
    {
        return new LayerMetadata
        {
            Name = this.Name,
            IsVisible = this.IsVisible,
            Opacity = this.Opacity,
            Width = this.Width,
            Height = this.Height,
            SourcePath = this.SourcePath,
            Thumbnail = this.Thumbnail // لا ننسخ SKImage، نشارك المرجع فقط
        };
    }

    /// <summary>
    /// تعيين الصورة المصغرة للطبقة
    /// </summary>
    /// <param name="thumbnail">الصورة المصغرة بصيغة SKImage</param>
    public void SetThumbnail(SKImage? thumbnail)
    {
        Thumbnail?.Dispose();
        Thumbnail = thumbnail;
    }

    /// <summary>
    /// التحقق من صحة وسلامة البيانات الوصفية
    /// </summary>
    /// <returns>true إذا كانت جميع البيانات صحيحة وصالحة</returns>
    public bool IsValid()
    {
        return !string.IsNullOrWhiteSpace(Name) &&
               Width > 0 &&
               Height > 0 &&
               Opacity >= 0f &&
               Opacity <= 1f;
    }

    /// <summary>
    /// تحرير جميع موارد هذه الفئة
    /// </summary>
    public void Dispose()
    {
        Thumbnail?.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// مُحلل نهائي للتأكد من تحرير الموارد
    /// </summary>
    ~LayerMetadata()
    {
        Dispose();
    }
}
