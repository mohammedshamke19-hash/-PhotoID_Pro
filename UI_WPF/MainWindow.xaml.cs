using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using System.Threading;
using System.IO;
using UI_WPF.Services;
using UI_WPF.Data;
using UI_WPF.ViewModels;
using Wpf.Ui.Controls;
using System.Windows.Documents;

namespace UI_WPF;

public partial class MainWindow : FluentWindow
{
    private PhotoTemplate _activeTemplate = new PhotoTemplate { Country = "USA", WidthMM = 51, HeightMM = 51 }; // Default Template 
    private MainViewModel? _viewModel;

    /// <summary>
    /// Shows a user-friendly error dialog with helpful suggestions
    /// </summary>
    private void ShowErrorDialog(string title, string message, string? suggestion = null)
    {
        var fullMessage = message;
        if (!string.IsNullOrEmpty(suggestion))
        {
            fullMessage += $"\n\n💡 الحل الموصى به:\n{suggestion}";
        }
        
        System.Windows.MessageBox.Show(
            fullMessage,
            title,
            System.Windows.MessageBoxButton.OK,
            System.Windows.MessageBoxImage.Warning
        );
    }

    public MainWindow()
    {
        InitializeComponent();
        
        this.Loaded += MainWindow_Loaded;
    }

    private string GetString(string key)
    {
        if (Application.Current.Resources.Contains(key) && Application.Current.Resources[key] is string s)
        {
            return s;
        }
        return key;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            // Load saved settings
            LoadApplicationSettings();

            LoadTemplates();

            _viewModel = DataContext as MainViewModel;

            if (_viewModel != null)
            {
                _viewModel.StatusText = GetString("Status_CameraOff");
                _viewModel.PropertyChanged += ViewModel_PropertyChanged;
            }

            // Basic crash recovery signal
            var recovery = Services.RecoveryService.TryLoad();
            if (recovery != null && !string.IsNullOrEmpty(recovery.LastSavedPath))
            {
                if (_viewModel != null)
                {
                    _viewModel.StatusText = $"Recovered last save: {System.IO.Path.GetFileName(recovery.LastSavedPath)}";
                }
            }

            // Register keyboard shortcuts
            this.KeyDown += MainWindow_KeyDown;
            
            // Register window closing event
            this.Closing += MainWindow_Closing;
        }
        catch (Exception)
        {
            ShowErrorDialog(
                "خطأ في تحميل النافذة",
                "حدث خطأ أثناء تحميل البرنامج. يرجى المحاولة مجدداً.",
                "تأكد من أن جميع ملفات البرنامج موجودة وأن لديك صلاحيات الوصول المناسبة."
            );
        }
    }

    private void LoadApplicationSettings()
    {
        try
        {
            var settings = Services.AppSettingsService.Load();
            
            // Restore window size
            if (settings.WindowWidth > 0 && settings.WindowHeight > 0)
            {
                this.Width = settings.WindowWidth;
                this.Height = settings.WindowHeight;
            }
            
            // Note: Compact mode would be restored here if the UI element is available
        }
        catch
        {
            // Silently fail if settings can't be loaded
        }
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        try
        {
            var settings = new Services.AppSettings
            {
                WindowWidth = this.Width,
                WindowHeight = this.Height,
                LastBackgroundColor = "#FFFFFF",
                LastZoomLevel = _zoomLevel > 0 ? (int)_zoomLevel : 100,
                CompactModeEnabled = false,
                LastSavedTime = DateTime.Now
            };
            
            // Save settings
            Services.AppSettingsService.Save(settings);
        }
        catch
        {
            // Silently fail if settings can't be saved
        }
    }

    private void MainWindow_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var ctrlPressed = (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) == System.Windows.Input.ModifierKeys.Control;

        if (ctrlPressed)
        {
            switch (e.Key)
            {
                case System.Windows.Input.Key.Z: // Ctrl+Z - Undo
                    if (_viewModel?.UndoCommand.CanExecute(null) == true)
                    {
                        _viewModel.UndoCommand.Execute(null);
                        e.Handled = true;
                    }
                    break;

                case System.Windows.Input.Key.Y: // Ctrl+Y - Redo
                    if (_viewModel?.RedoCommand.CanExecute(null) == true)
                    {
                        _viewModel.RedoCommand.Execute(null);
                        e.Handled = true;
                    }
                    break;

                case System.Windows.Input.Key.O: // Ctrl+O - Open/Import
                    if (_viewModel?.ImportPhotoCommand.CanExecute(null) == true)
                    {
                        _viewModel.ImportPhotoCommand.Execute(null);
                        e.Handled = true;
                    }
                    break;

                case System.Windows.Input.Key.S: // Ctrl+S - Save (Export)
                    if (_viewModel?.EnhanceExportCommand.CanExecute(null) == true)
                    {
                        _viewModel.EnhanceExportCommand.Execute(null);
                        e.Handled = true;
                    }
                    break;
            }
        }
    }

    private void LoadTemplates()
    {
        try
        {
            // Placeholder: Logic to load templates into UI if needed
            // Previously used CmbTemplates which is now replaced by a richer UI
        }
        catch (Exception)
        {
            ShowErrorDialog(
                "خطأ في تحميل القوالب",
                "فشل تحميل قوالب الصور. تحقق من اتصالك بالشبكة وحاول مجدداً.",
                "إذا استمرت المشكلة، قد تحتاج إلى إعادة تثبيت البرنامج."
            );
        }
    }

    private void BtnProcess_Click(object sender, RoutedEventArgs e)
    {
        ShowErrorDialog(
            "ميزة غير متاحة",
            "ميزات الذكاء الاصطناعي غير مفعّلة حالياً في هذا الإصدار.",
            "يرجى التحديث إلى أحدث إصدار من البرنامج للوصول إلى جميع الميزات."
        );
    }


    // --- Enhance View Logic ---
    // All slider logic migrated to MainViewModel (ScheduleEnhanceApply + ImageProcessorService)

    private UI_WPF.Controls.CropAdorner? _cropAdorner;

    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsCropping))
        {
            UpdateCropAdornerState();
        }
    }

    private void UpdateCropAdornerState()
    {
        if (_viewModel == null || ImageEditorDisplay == null) return;

        var layer = AdornerLayer.GetAdornerLayer(ImageEditorDisplay);
        if (layer == null) return;

        if (_viewModel.IsCropping)
        {
            if (_cropAdorner == null)
            {
                _cropAdorner = new UI_WPF.Controls.CropAdorner(ImageEditorDisplay);
                _cropAdorner.CropChanged += CropAdorner_CropChanged;
            }
            layer.Add(_cropAdorner);
            
            // Initial sync
            if (_cropAdorner != null)
                UpdateViewModelCropRect(_cropAdorner.CurrentRect);
        }
        else
        {
            if (_cropAdorner != null)
            {
                layer.Remove(_cropAdorner);
                _cropAdorner.CropChanged -= CropAdorner_CropChanged;
                _cropAdorner = null;
            }
        }
    }

    private void CropAdorner_CropChanged(object? sender, Rect visualRect)
    {
        UpdateViewModelCropRect(visualRect);
    }

    private void UpdateViewModelCropRect(Rect visualRect)
    {
        if (_viewModel == null || ImageEditorDisplay == null || ImageEditorDisplay.Source is not BitmapSource bitmap) return;
        if (ImageEditorDisplay.ActualWidth <= 0 || ImageEditorDisplay.ActualHeight <= 0) return;

        // Calculate Rendered Size (Uniform Stretch)
        double scale = 1.0;
        double renderWidth = ImageEditorDisplay.ActualWidth;
        double renderHeight = ImageEditorDisplay.ActualHeight;

        if (bitmap.PixelWidth > 0 && bitmap.PixelHeight > 0)
        {
            double scaleX = ImageEditorDisplay.ActualWidth / bitmap.PixelWidth;
            double scaleY = ImageEditorDisplay.ActualHeight / bitmap.PixelHeight;
            scale = Math.Min(scaleX, scaleY);
            
            renderWidth = bitmap.PixelWidth * scale;
            renderHeight = bitmap.PixelHeight * scale;
        }

        double offsetX = (ImageEditorDisplay.ActualWidth - renderWidth) / 2;
        double offsetY = (ImageEditorDisplay.ActualHeight - renderHeight) / 2;

        // Map visual coordinates to bitmap coordinates
        double x = (visualRect.X - offsetX) / scale;
        double y = (visualRect.Y - offsetY) / scale;
        double w = visualRect.Width / scale;
        double h = visualRect.Height / scale;

        // Clamp to bitmap bounds
        if (x < 0) { w += x; x = 0; }
        if (y < 0) { h += y; y = 0; }
        if (x + w > bitmap.PixelWidth) w = bitmap.PixelWidth - x;
        if (y + h > bitmap.PixelHeight) h = bitmap.PixelHeight - y;

        _viewModel.CurrentCropRect = new Rect(x, y, Math.Max(0, w), Math.Max(0, h));
    }

    // === ZOOM CONTROLS ===
    private double _zoomLevel = 100;

    private void BtnZoomIn_Click(object sender, RoutedEventArgs e)
    {
        _zoomLevel = Math.Min(_zoomLevel + 25, 400);
        UpdateZoom();
    }

    private void BtnZoomOut_Click(object sender, RoutedEventArgs e)
    {
        _zoomLevel = Math.Max(_zoomLevel - 25, 25);
        UpdateZoom();
    }

    private void BtnZoomFit_Click(object sender, RoutedEventArgs e)
    {
        _zoomLevel = 100;
        UpdateZoom();
    }

    private void UpdateZoom()
    {
        if (TxtZoomLevel != null) TxtZoomLevel.Text = $"{_zoomLevel:0}%";
        if (ImageEditorDisplay != null)
        {
            var scale = _zoomLevel / 100.0;
            ImageEditorDisplay.LayoutTransform = new System.Windows.Media.ScaleTransform(scale, scale);
        }
    }

    // Auto Enhance — now handled by AutoEnhanceCommand in MainViewModel

    private void BtnCompare_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        _viewModel ??= DataContext as MainViewModel;
        if (ImageEditorDisplay != null && _viewModel?.OriginalEnhanceImage != null)
        {
            ImageEditorDisplay.Source = _viewModel.OriginalEnhanceImage;
        }
    }

    private void BtnCompare_MouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        _viewModel ??= DataContext as MainViewModel;
        if (ImageEditorDisplay != null && _viewModel?.EnhanceDisplayImage != null)
        {
            ImageEditorDisplay.Source = _viewModel.EnhanceDisplayImage;
        }
    }







    private void BtnTemplateCheck_Click(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton rb && rb.Tag is string countryCode)
        {
            if (countryCode == "Category") return; // Ignore category clicks for now

            // Find template by country code (Robust matching)
            var templates = TemplatesManager.GetTemplates();
            // Match exact name from Tag (e.g. "Saudi Arabia")
            var matched = templates.Find(t => t.Country.Equals(countryCode, StringComparison.OrdinalIgnoreCase) || t.Country.Contains(countryCode)); 
            
            if (matched != null)
            {
                _activeTemplate = matched;
                _viewModel ??= DataContext as MainViewModel;
                if (_viewModel != null)
                {
                    _viewModel.ActiveTemplate = _activeTemplate;
                }
                
                // Update Preview Info
                // Can bind these to UI labels if they exist
                 if (TxtStatus != null) TxtStatus.Text = $"Selected: {_activeTemplate.DisplayName}";
            }
        }
    }

    private void BtnApplyTemplate_Click(object sender, RoutedEventArgs e)
    {
        _viewModel ??= DataContext as MainViewModel;
        if (_viewModel != null)
        {
            _viewModel.ActiveView = MainView.Print;
            _viewModel.StatusText = $"Applied Template: {_activeTemplate.Country}";
        }
    }


    private void BtnColorPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton rb && BgColorLayer != null)
        {
            if (rb.Background is SolidColorBrush solidBrush)
            {
                BgColorLayer.Background = solidBrush;
                if (TxtStatus != null)
                    TxtStatus.Text = "Background color updated";
            }
            else if (rb.Content is string colorName)
            {
                // Handle named colors
                switch (colorName.ToLower())
                {
                    case "white":
                        BgColorLayer.Background = Brushes.White;
                        break;
                    case "light blue":
                        BgColorLayer.Background = new SolidColorBrush(Color.FromRgb(209, 232, 255));
                        break;
                    case "light gray":
                        BgColorLayer.Background = new SolidColorBrush(Color.FromRgb(229, 231, 235));
                        break;
                }
            }
        }
    }

    private void BtnBgGallery_Click(object sender, RoutedEventArgs e)
    {
        // Handle background gallery selection (office, studio, etc.)
        if (sender is RadioButton rb && rb.Tag is string tag)
        {
            switch (tag.ToLower())
            {
                case "office":
                    // Office background effect
                    BgColorLayer.Background = new SolidColorBrush(Color.FromRgb(240, 248, 255));
                    break;
                case "studio":
                    // Studio background effect
                    BgColorLayer.Background = new SolidColorBrush(Color.FromRgb(250, 250, 250));
                    break;
            }

            if (TxtStatus != null)
                TxtStatus.Text = $"{tag} background applied";
        }
    }


    // --- Background View Logic ---

    private async void BtnRemoveBg_Click(object sender, RoutedEventArgs e)
    {
        await Task.CompletedTask;
        System.Windows.MessageBox.Show("AI features are disabled in this project.");
    }

    private void ImageEditorDisplay_MouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (e.Delta > 0)
            BtnZoomIn_Click(sender, e);
        else
            BtnZoomOut_Click(sender, e);
        e.Handled = true;
    }

    private void ImageEditorDisplay_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        // Placeholder for Pan start
    }

    private void ImageEditorDisplay_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        // Placeholder for Pan end
    }

    private void ImageEditorDisplay_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        // Placeholder for Pan move
    }

    private void Window_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed)
        {
            this.DragMove();
        }
    }
}

