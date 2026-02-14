using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using SkiaSharp;
using Serilog;
using UI_WPF.Models;

namespace UI_WPF.Services;

/// <summary>
/// فئة مساعدة لتعريف هيكل الطبقة في الملف المحفوظ
/// </summary>
public class SerializableLayer
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("isVisible")]
    public bool IsVisible { get; set; } = true;

    [JsonPropertyName("opacity")]
    public float Opacity { get; set; } = 1.0f;

    [JsonPropertyName("width")]
    public int Width { get; set; }

    [JsonPropertyName("height")]
    public int Height { get; set; }

    [JsonPropertyName("sourcePath")]
    public string? SourcePath { get; set; }

    [JsonPropertyName("thumbnailBase64")]
    public string? ThumbnailBase64 { get; set; }
}

/// <summary>
/// فئة مساعدة لتعريف هيكل المشروع في الملف المحفوظ
/// </summary>
public class SerializableProject
{
    [JsonPropertyName("projectId")]
    public string ProjectId { get; set; } = string.Empty;

    [JsonPropertyName("projectName")]
    public string ProjectName { get; set; } = string.Empty;

    [JsonPropertyName("createdDate")]
    public DateTime CreatedDate { get; set; } = DateTime.Now;

    [JsonPropertyName("lastModifiedDate")]
    public DateTime LastModifiedDate { get; set; } = DateTime.Now;

    [JsonPropertyName("layers")]
    public List<SerializableLayer> Layers { get; set; } = [];
}

/// <summary>
/// خدمة حفظ وتحميل مشاريع الطبقات
/// تتعامل مع تسلسل واستعادة تركيبة الصور ذات الطبقات إلى/من ملفات JSON
/// </summary>
public static class LayerProjectService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>
    /// حفظ مشروع الطبقات إلى ملف JSON
    /// </summary>
    public static async Task<bool> SaveProjectAsync(LayeredComposition composition, string filePath)
    {
        try
        {
            if (composition == null)
            {
                Log.Warning("محاولة حفظ مشروع null");
                return false;
            }

            if (string.IsNullOrWhiteSpace(filePath))
            {
                Log.Warning("مسار الملف غير صحيح للحفظ");
                return false;
            }

            string directory = Path.GetDirectoryName(filePath) ?? string.Empty;
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var serializableProject = new SerializableProject
            {
                ProjectId = composition.Id,
                ProjectName = composition.ProjectName,
                CreatedDate = composition.CreatedDate,
                LastModifiedDate = composition.LastModifiedDate,
                Layers = []
            };

            foreach (var layer in composition.Layers)
            {
                var serializableLayer = new SerializableLayer
                {
                    Id = layer.Id.ToString(),
                    Name = layer.Name,
                    IsVisible = layer.IsVisible,
                    Opacity = layer.Opacity,
                    Width = layer.Width,
                    Height = layer.Height,
                    SourcePath = layer.SourcePath,
                    ThumbnailBase64 = ConvertImageToBase64(layer.Thumbnail)
                };

                serializableProject.Layers.Add(serializableLayer);
            }

            string json = JsonSerializer.Serialize(serializableProject, JsonOptions);
            await File.WriteAllTextAsync(filePath, json);

            Log.Information("تم حفظ المشروع بنجاح: {FilePath}", filePath);
            return true;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "خطأ أثناء حفظ مشروع الطبقات: {FilePath}", filePath);
            return false;
        }
    }

    /// <summary>
    /// تحميل مشروع الطبقات من ملف JSON
    /// </summary>
    public static async Task<SerializableProject?> LoadProjectAsync(string filePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                Log.Warning("مسار الملف غير صحيح للتحميل");
                return null;
            }

            if (!File.Exists(filePath))
            {
                Log.Warning("الملف غير موجود: {FilePath}", filePath);
                return null;
            }

            string json = await File.ReadAllTextAsync(filePath);
            var serializableProject = JsonSerializer.Deserialize<SerializableProject>(json, JsonOptions);

            if (serializableProject == null)
            {
                Log.Warning("فشل فك تسلسل المشروع من: {FilePath}", filePath);
                return null;
            }

            Log.Information("تم تحميل المشروع بنجاح: {FilePath} ({LayerCount} طبقة)", 
                filePath, serializableProject.Layers.Count);
            return serializableProject;
        }
        catch (JsonException ex)
        {
            Log.Error(ex, "خطأ في تنسيق JSON: {FilePath}", filePath);
            return null;
        }
        catch (IOException ex)
        {
            Log.Error(ex, "خطأ في قراءة الملف: {FilePath}", filePath);
            return null;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "خطأ أثناء تحميل مشروع الطبقات: {FilePath}", filePath);
            return null;
        }
    }

    /// <summary>
    /// تحويل SKImage إلى نص Base64
    /// </summary>
    public static string? ConvertImageToBase64(SKImage? image)
    {
        try
        {
            if (image == null)
                return null;

            using (var data = image.Encode(SKEncodedImageFormat.Png, 80))
            {
                string base64String = Convert.ToBase64String(data.ToArray());
                return base64String;
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "خطأ أثناء تحويل Image إلى Base64");
            return null;
        }
    }

    /// <summary>
    /// تحويل نص Base64 إلى SKImage
    /// </summary>
    public static SKImage? ConvertBase64ToImage(string? base64)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(base64))
                return null;

            byte[] imageBytes = Convert.FromBase64String(base64);
            var image = SKImage.FromEncodedData(imageBytes);
            return image;
        }
        catch (FormatException ex)
        {
            Log.Error(ex, "خطأ في تنسيق Base64");
            return null;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "خطأ أثناء تحويل Base64 إلى Image");
            return null;
        }
    }

    /// <summary>
    /// حذف ملف المشروع من القرص
    /// </summary>
    public static bool DeleteProject(string filePath)
    {
        try
        {
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
                Log.Information("تم حذف المشروع: {FilePath}", filePath);
                return true;
            }
            return false;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "خطأ أثناء حذف المشروع: {FilePath}", filePath);
            return false;
        }
    }

    /// <summary>
    /// التحقق من وجود ملف المشروع
    /// </summary>
    public static bool ProjectExists(string filePath)
    {
        return !string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath);
    }
}
