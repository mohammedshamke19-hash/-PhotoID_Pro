using System;
using System.Collections.Generic;
using System.Linq;
using Serilog;
using UI_WPF.Models;

namespace UI_WPF.Services;

/// <summary>
/// فئة إدارة تجميع الطبقات على مستوى المشروع
/// توفر عمليات إدارة كاملة للطبقات: الإضافة، الحذف، البحث، إعادة الترتيب
/// </summary>
public class LayeredComposition : IDisposable
{
    /// <summary>
    /// قائمة الطبقات في المشروع
    /// </summary>
    private readonly List<PhotoLayer> _layers = new();

    /// <summary>
    /// معرف فريد للمشروع
    /// </summary>
    public string Id { get; } = Guid.NewGuid().ToString();

    /// <summary>
    /// اسم المشروع
    /// </summary>
    public string ProjectName { get; set; } = "Untitled Project";

    /// <summary>
    /// تاريخ الإنشاء
    /// </summary>
    public DateTime CreatedDate { get; } = DateTime.Now;

    /// <summary>
    /// تاريخ آخر تعديل
    /// </summary>
    public DateTime LastModifiedDate { get; set; } = DateTime.Now;

    /// <summary>
    /// الحصول على قائمة الطبقات (قراءة فقط)
    /// </summary>
    public IReadOnlyList<PhotoLayer> Layers => _layers.AsReadOnly();

    /// <summary>
    /// عدد الطبقات الحالية
    /// </summary>
    public int LayerCount => _layers.Count;

    /// <summary>
    /// منشئ الفئة
    /// </summary>
    public LayeredComposition()
    {
        Log.Debug("تم إنشاء مشروع تجميع طبقات جديد: {ProjectId}", Id);
    }

    /// <summary>
    /// إضافة طبقة جديدة إلى المشروع
    /// </summary>
    public void AddLayer(PhotoLayer layer)
    {
        if (layer == null)
            throw new ArgumentNullException(nameof(layer));

        _layers.Add(layer);
        LastModifiedDate = DateTime.Now;
        Log.Information("تم إضافة طبقة: {LayerId} ({LayerName})", layer.Id, layer.Name);
    }

    /// <summary>
    /// إزالة طبقة من المشروع
    /// </summary>
    public bool RemoveLayer(PhotoLayer layer)
    {
        if (layer == null)
            return false;

        bool removed = _layers.Remove(layer);
        if (removed)
        {
            LastModifiedDate = DateTime.Now;
            Log.Information("تم إزالة طبقة: {LayerId} ({LayerName})", layer.Id, layer.Name);
        }
        return removed;
    }

    /// <summary>
    /// الحصول على طبقة برقمها الفهرسي
    /// </summary>
    public PhotoLayer? GetLayer(int index)
    {
        if (index < 0 || index >= _layers.Count)
            return null;
        return _layers[index];
    }

    /// <summary>
    /// البحث عن طبقة باسمها
    /// </summary>
    public PhotoLayer? FindLayerByName(string name)
    {
        return _layers.FirstOrDefault(l => l.Name == name);
    }

    /// <summary>
    /// البحث عن طبقة برقمها (ID)
    /// </summary>
    public PhotoLayer? FindLayerById(Guid id)
    {
        return _layers.FirstOrDefault(l => l.Id == id);
    }

    /// <summary>
    /// تحريك طبقة لأعلى في الترتيب
    /// </summary>
    public bool MoveLayerUp(int index)
    {
        if (index <= 0 || index >= _layers.Count)
            return false;

        var temp = _layers[index];
        _layers[index] = _layers[index - 1];
        _layers[index - 1] = temp;
        LastModifiedDate = DateTime.Now;
        Log.Debug("تم تحريك طبقة للأعلى: {Index}", index);
        return true;
    }

    /// <summary>
    /// تحريك طبقة لأسفل في الترتيب
    /// </summary>
    public bool MoveLayerDown(int index)
    {
        if (index < 0 || index >= _layers.Count - 1)
            return false;

        var temp = _layers[index];
        _layers[index] = _layers[index + 1];
        _layers[index + 1] = temp;
        LastModifiedDate = DateTime.Now;
        Log.Debug("تم تحريك طبقة للأسفل: {Index}", index);
        return true;
    }

    /// <summary>
    /// تحرير موارد جميع الطبقات
    /// </summary>
    public void UnloadAllImages()
    {
        foreach (var layer in _layers)
        {
            layer?.UnloadImage();
        }
        Log.Information("تم تحرير صور جميع الطبقات من الذاكرة");
    }

    /// <summary>
    /// الحصول على إجمالي استخدام الذاكرة بالميجابايت
    /// </summary>
    public long GetMemoryUsage()
    {
        long totalBytes = 0;
        foreach (var layer in _layers)
        {
            var image = layer.GetImage();
            if (image != null)
            {
                totalBytes += (long)image.Width * image.Height * 4; // RGBA = 4 bytes per pixel
            }
        }
        return totalBytes / (1024 * 1024); // Convert to MB
    }

    /// <summary>
    /// تحرير الموارد
    /// </summary>
    public void Dispose()
    {
        foreach (var layer in _layers)
        {
            layer?.Dispose();
        }
        _layers.Clear();
        Log.Debug("تم تحرير مشروع التجميع: {ProjectId}", Id);
    }
}
