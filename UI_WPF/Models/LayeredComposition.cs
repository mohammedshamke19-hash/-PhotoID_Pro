using System;
using System.Collections.Generic;
using System.Linq;
using Serilog;

namespace UI_WPF.Models;

/// <summary>
/// فئة تمثل مشروع التكوين المعقد مع عدة طبقات
/// تدير دورة حياة جميع الطبقات وتحرر موارديها
/// </summary>
public class LayeredComposition : IDisposable
{
    /// <summary>
    /// قائمة الطبقات في المشروع
    /// </summary>
    private readonly List<PhotoLayer> _layers;

    /// <summary>
    /// يشير إلى ما إذا تم تحرير الموارد
    /// </summary>
    private bool _disposed = false;

    /// <summary>
    /// معرف فريد للمشروع
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// اسم المشروع
    /// </summary>
    public string ProjectName { get; set; }

    /// <summary>
    /// تاريخ إنشاء المشروع
    /// </summary>
    public DateTime CreatedDate { get; set; }

    /// <summary>
    /// تاريخ آخر تعديل
    /// </summary>
    public DateTime LastModifiedDate { get; set; }

    /// <summary>
    /// قائمة الطبقات (للقراءة فقط)
    /// </summary>
    public IReadOnlyList<PhotoLayer> Layers => _layers.AsReadOnly();

    /// <summary>
    /// عدد الطبقات في المشروع
    /// </summary>
    public int LayerCount => _layers.Count;

    /// <summary>
    /// منشئ الفئة
    /// </summary>
    /// <param name="projectName">اسم المشروع</param>
    public LayeredComposition(string projectName = "Untitled Project")
    {
        Id = Guid.NewGuid().ToString();
        ProjectName = projectName;
        CreatedDate = DateTime.Now;
        LastModifiedDate = DateTime.Now;
        _layers = new List<PhotoLayer>();

        Log.Information("تم إنشاء مشروع تكوين جديد: {ProjectId} ({ProjectName})", Id, projectName);
    }

    /// <summary>
    /// إضافة طبقة جديدة إلى المشروع
    /// </summary>
    /// <param name="layer">الطبقة المراد إضافتها</param>
    public void AddLayer(PhotoLayer layer)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(LayeredComposition));

        if (layer == null)
            throw new ArgumentNullException(nameof(layer));

        _layers.Add(layer);
        LastModifiedDate = DateTime.Now;

        Log.Information("تمت إضافة طبقة إلى المشروع: {LayerId} ({LayerName})", layer.Id, layer.Name);
    }

    /// <summary>
    /// إزالة طبقة من المشروع وتحرير موارديها
    /// </summary>
    /// <param name="layer">الطبقة المراد إزالتها</param>
    /// <returns>true إذا تمت الإزالة بنجاح, false خلاف ذلك</returns>
    public bool RemoveLayer(PhotoLayer layer)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(LayeredComposition));

        if (layer == null)
            return false;

        int index = _layers.IndexOf(layer);
        if (index >= 0)
        {
            _layers.RemoveAt(index);
            layer.Dispose();
            LastModifiedDate = DateTime.Now;

            Log.Information("تمت إزالة طبقة من المشروع: {LayerId}", layer.Id);
            return true;
        }

        return false;
    }

    /// <summary>
    /// إزالة طبقة حسب الفهرس
    /// </summary>
    /// <param name="index">فهرس الطبقة</param>
    public void RemoveLayerAt(int index)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(LayeredComposition));

        if (index < 0 || index >= _layers.Count)
            throw new IndexOutOfRangeException(nameof(index));

        var layer = _layers[index];
        _layers.RemoveAt(index);
        layer.Dispose();
        LastModifiedDate = DateTime.Now;

        Log.Information("تمت إزالة طبقة في الفهرس {Index}: {LayerId}", index, layer.Id);
    }

    /// <summary>
    /// الحصول على طبقة حسب الفهرس
    /// </summary>
    /// <param name="index">فهرس الطبقة</param>
    /// <returns>الطبقة في الفهرس المحدد</returns>
    public PhotoLayer GetLayer(int index)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(LayeredComposition));

        if (index < 0 || index >= _layers.Count)
            throw new IndexOutOfRangeException(nameof(index));

        return _layers[index];
    }

    /// <summary>
    /// البحث عن طبقة حسب الاسم
    /// </summary>
    /// <param name="name">اسم الطبقة</param>
    /// <returns>الطبقة المطلوبة أو null إذا لم تُعثر عليها</returns>
    public PhotoLayer? FindLayerByName(string name)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(LayeredComposition));

        return _layers.FirstOrDefault(l => l.Name == name);
    }

    /// <summary>
    /// البحث عن طبقة حسب المعرف
    /// </summary>
    /// <param name="id">معرف الطبقة</param>
    /// <returns>الطبقة المطلوبة أو null</returns>
    public PhotoLayer? FindLayerById(Guid id)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(LayeredComposition));

        return _layers.FirstOrDefault(l => l.Id == id);
    }

    /// <summary>
    /// رفع طبقة للأعلى في الترتيب
    /// </summary>
    /// <param name="index">فهرس الطبقة</param>
    public void MoveLayerUp(int index)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(LayeredComposition));

        if (index <= 0 || index >= _layers.Count)
            return;

        var temp = _layers[index];
        _layers[index] = _layers[index - 1];
        _layers[index - 1] = temp;
        LastModifiedDate = DateTime.Now;

        Log.Debug("تمت رفع الطبقة في الفهرس {Index} للأعلى", index);
    }

    /// <summary>
    /// خفض طبقة للأسفل في الترتيب
    /// </summary>
    /// <param name="index">فهرس الطبقة</param>
    public void MoveLayerDown(int index)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(LayeredComposition));

        if (index < 0 || index >= _layers.Count - 1)
            return;

        var temp = _layers[index];
        _layers[index] = _layers[index + 1];
        _layers[index + 1] = temp;
        LastModifiedDate = DateTime.Now;

        Log.Debug("تمت خفض الطبقة في الفهرس {Index} للأسفل", index);
    }

    /// <summary>
    /// تحرير صور جميع الطبقات من الذاكرة لتوفير الموارد
    /// الصور يمكن إعادة تحميلها من الملفات
    /// </summary>
    public void UnloadAllImages()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(LayeredComposition));

        foreach (var layer in _layers)
        {
            layer.UnloadImage();
        }

        Log.Information("تم تحرير جميع صور الطبقات من الذاكرة");
    }

    /// <summary>
    /// حساب حجم الذاكرة المستخدمة تقريبياً
    /// </summary>
    /// <returns>الحجم بالميجابايت</returns>
    public double GetMemoryUsage()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(LayeredComposition));

        double totalBytes = 0;

        foreach (var layer in _layers)
        {
            var image = layer.GetImage();
            if (image != null)
            {
                // حساب تقريبي: عرض × ارتفاع × 4 بايت (RGBA)
                totalBytes += (long)image.Width * image.Height * 4;
            }
        }

        return totalBytes / (1024.0 * 1024.0); // تحويل إلى ميجابايت
    }

    /// <summary>
    /// الحصول على قائمة الطبقات المرئية فقط
    /// </summary>
    /// <returns>قائمة الطبقات المرئية</returns>
    public IEnumerable<PhotoLayer> GetVisibleLayers()
    {
        return _layers.Where(l => l.IsVisible);
    }

    /// <summary>
    /// تحرير جميع موارد المشروع والطبقات
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        foreach (var layer in _layers)
        {
            layer?.Dispose();
        }

        _layers.Clear();

        _disposed = true;
        GC.SuppressFinalize(this);

        Log.Information("تم تحرير موارد مشروع التكوين: {ProjectId}", Id);
    }

    /// <summary>
    /// مُحلل نهائي للتأكد من تحرير الموارد
    /// </summary>
    ~LayeredComposition()
    {
        Dispose();
    }
}
