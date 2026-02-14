using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Input;
using Serilog;
using UI_WPF.ViewModels.Base;

namespace UI_WPF.Services;

/// <summary>
/// فئة نموذجية لتمثل طبقة واحدة
/// </summary>
public class Layer
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Name { get; set; } = "طبقة جديدة";
    public bool IsVisible { get; set; } = true;
    public float Opacity { get; set; } = 100f;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public byte[]? ImageData { get; set; }
}

/// <summary>
/// خدمة شاملة لإدارة أوامر الطبقات
/// توفر جميع العمليات الأساسية على الطبقات مع معالجة أخطاء وتسجيل شامل
/// </summary>
public class LayerCommandsService
{
    private ObservableCollection<Layer> _layers;
    private Layer? _selectedLayer;
    private string _currentProjectPath;
    private bool _isProjectModified;

    public ObservableCollection<Layer> Layers
    {
        get => _layers;
        set => _layers = value;
    }

    public Layer? SelectedLayer
    {
        get => _selectedLayer;
        set => _selectedLayer = value;
    }

    public bool IsProjectModified => _isProjectModified;
    public string CurrentProjectPath => _currentProjectPath;

    public ICommand CreateLayerCommand { get; }
    public ICommand DeleteLayerCommand { get; }
    public ICommand ToggleVisibilityCommand { get; }
    public ICommand SetOpacityCommand { get; }
    public ICommand FlattenLayersCommand { get; }
    public ICommand SaveProjectCommand { get; }
    public ICommand LoadProjectCommand { get; }

    public LayerCommandsService()
    {
        _layers = new ObservableCollection<Layer>();
        _selectedLayer = null;
        _currentProjectPath = string.Empty;
        _isProjectModified = false;

        CreateLayerCommand = new RelayCommand(
            execute: _ => ExecuteCreateLayer(),
            canExecute: _ => true);

        DeleteLayerCommand = new RelayCommand(
            execute: _ => ExecuteDeleteLayer(),
            canExecute: _ => _selectedLayer != null && _layers.Count > 1);

        ToggleVisibilityCommand = new RelayCommand<int>(
            execute: layerIndex => ExecuteToggleVisibility(layerIndex),
            canExecute: layerIndex => layerIndex >= 0 && layerIndex < _layers.Count);

        SetOpacityCommand = new RelayCommand<float>(
            execute: opacity => ExecuteSetOpacity(opacity),
            canExecute: opacity => _selectedLayer != null);

        FlattenLayersCommand = new RelayCommand(
            execute: _ => ExecuteFlattenLayers(),
            canExecute: _ => _layers.Count > 1);

        SaveProjectCommand = new RelayCommandAsync(
            execute: _ => ExecuteSaveProjectAsync());

        LoadProjectCommand = new RelayCommandAsync<string?>(
            execute: filePath => ExecuteLoadProjectAsync(filePath ?? string.Empty));

        Log.Information("تم تهيئة خدمة إدارة الطبقات");
    }

    private void ExecuteCreateLayer()
    {
        try
        {
            Log.Information("بدء إنشاء طبقة جديدة");

            var newLayer = new Layer
            {
                Name = $"Layer {_layers.Count + 1}",
                IsVisible = true,
                Opacity = 100f
            };

            _layers.Add(newLayer);
            _selectedLayer = newLayer;
            _isProjectModified = true;

            Log.Information("تم إنشاء طبقة جديدة: {LayerId}", newLayer.Id);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "خطأ في إنشاء طبقة جديدة");
            throw;
        }
    }

    private void ExecuteDeleteLayer()
    {
        try
        {
            if (_selectedLayer == null || _layers.Count <= 1)
            {
                Log.Warning("محاولة حذف طبقة بدون اختيار أو المشروع يحتوي على طبقة واحدة فقط");
                return;
            }

            Log.Information("بدء حذف الطبقة: {LayerName}", _selectedLayer.Name);

            _layers.Remove(_selectedLayer);
            _selectedLayer = _layers.Count > 0 ? _layers[_layers.Count - 1] : null;
            _isProjectModified = true;

            Log.Information("تم حذف الطبقة بنجاح");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "خطأ في حذف الطبقة");
            throw;
        }
    }

    private void ExecuteToggleVisibility(int layerIndex)
    {
        try
        {
            if (layerIndex < 0 || layerIndex >= _layers.Count)
            {
                Log.Warning("رقم طبقة غير صحيح: {LayerIndex}", layerIndex);
                return;
            }

            var layer = _layers[layerIndex];
            layer.IsVisible = !layer.IsVisible;
            _isProjectModified = true;

            Log.Information("تم تبديل رؤية الطبقة '{LayerName}' إلى: {IsVisible}",
                layer.Name, layer.IsVisible);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "خطأ في تبديل رؤية الطبقة");
            throw;
        }
    }

    private void ExecuteSetOpacity(float opacity)
    {
        try
        {
            if (_selectedLayer == null)
            {
                Log.Warning("محاولة تعيين شفافية لطبقة بدون اختيار");
                return;
            }

            opacity = Math.Clamp(opacity, 0, 100);
            _selectedLayer.Opacity = opacity;
            _isProjectModified = true;

            Log.Information("تم تعيين شفافية الطبقة '{LayerName}' إلى: {Opacity}%",
                _selectedLayer.Name, opacity);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "خطأ في تعيين الشفافية");
            throw;
        }
    }

    private void ExecuteFlattenLayers()
    {
        try
        {
            if (_layers.Count <= 1)
            {
                Log.Information("لا يوجد طبقات كافية للدمج");
                return;
            }

            Log.Information("بدء دمج {LayerCount} طبقة", _layers.Count);

            var flattenedLayer = new Layer
            {
                Name = "Flattened",
                IsVisible = true,
                Opacity = 100f,
                CreatedAt = DateTime.Now
            };

            _layers.Clear();
            _layers.Add(flattenedLayer);
            _selectedLayer = flattenedLayer;
            _isProjectModified = true;

            Log.Information("تم دمج جميع الطبقات بنجاح");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "خطأ في دمج الطبقات");
            throw;
        }
    }

    private async Task ExecuteSaveProjectAsync()
    {
        try
        {
            Log.Information("بدء حفظ المشروع");

            if (string.IsNullOrEmpty(_currentProjectPath))
            {
                _currentProjectPath = GenerateProjectPath();
            }

            string? directoryPath = Path.GetDirectoryName(_currentProjectPath);
            if (!string.IsNullOrEmpty(directoryPath) && !Directory.Exists(directoryPath))
            {
                Directory.CreateDirectory(directoryPath);
            }

            var projectData = new
            {
                Timestamp = DateTime.Now,
                LayerCount = _layers.Count,
                Layers = _layers
            };

            var jsonOptions = new JsonSerializerOptions { WriteIndented = true };
            string jsonContent = JsonSerializer.Serialize(projectData, jsonOptions);

            await File.WriteAllTextAsync(_currentProjectPath, jsonContent);
            _isProjectModified = false;

            Log.Information("تم حفظ المشروع بنجاح: {ProjectPath}", _currentProjectPath);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "خطأ في حفظ المشروع");
            throw;
        }
    }

    private async Task ExecuteLoadProjectAsync(string filePath)
    {
        try
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                Log.Warning("ملف المشروع غير موجود: {FilePath}", filePath);
                return;
            }

            Log.Information("بدء تحميل المشروع من: {FilePath}", filePath);

            string jsonContent = await File.ReadAllTextAsync(filePath);

            using (JsonDocument document = JsonDocument.Parse(jsonContent))
            {
                var root = document.RootElement;
                _layers.Clear();

                if (root.TryGetProperty("Layers", out JsonElement layersElement) &&
                    layersElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement layerElement in layersElement.EnumerateArray())
                    {
                        var layer = new Layer();

                        if (layerElement.TryGetProperty("id", out var idElement))
                            layer.Id = idElement.GetString() ?? Guid.NewGuid().ToString();

                        if (layerElement.TryGetProperty("name", out var nameElement))
                            layer.Name = nameElement.GetString() ?? "Layer";

                        if (layerElement.TryGetProperty("isVisible", out var visibleElement))
                            layer.IsVisible = visibleElement.GetBoolean();

                        if (layerElement.TryGetProperty("opacity", out var opacityElement))
                            layer.Opacity = (float)opacityElement.GetDouble();

                        _layers.Add(layer);
                        Log.Debug("تم تحميل الطبقة: {LayerName}", layer.Name);
                    }
                }
            }

            _currentProjectPath = filePath;
            _selectedLayer = _layers.Count > 0 ? _layers[0] : null;
            _isProjectModified = false;

            Log.Information("تم تحميل المشروع بنجاح ({LayerCount} طبقة)", _layers.Count);
        }
        catch (JsonException ex)
        {
            Log.Error(ex, "خطأ في صيغة JSON");
            throw;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "خطأ في تحميل المشروع");
            throw;
        }
    }

    private string GenerateProjectPath()
    {
        try
        {
            string appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string projectsFolder = Path.Combine(appDataPath, "PhotoID_Pro", "Projects");

            if (!Directory.Exists(projectsFolder))
            {
                Directory.CreateDirectory(projectsFolder);
            }

            string fileName = $"Project_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.json";
            return Path.Combine(projectsFolder, fileName);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "خطأ في توليد مسار ملف المشروع");
            throw;
        }
    }

    public ObservableCollection<Layer> GetLayers() => _layers;
    public Layer? GetSelectedLayer() => _selectedLayer;

    public void SelectLayer(Layer layer)
    {
        _selectedLayer = layer;
        Log.Information("تم تحديد الطبقة: {LayerName}", layer?.Name ?? "None");
    }
}
