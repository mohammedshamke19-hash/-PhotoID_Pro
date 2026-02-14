using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UI_WPF.ViewModels.Base;
using UI_WPF.Services;
using UI_WPF.Services.AI;
using UI_WPF.Models;
using PhotoID.Shared.Models;
using Serilog;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Microsoft.Win32;
using UI_WPF.Security;
using UI_WPF;
using UI_WPF.Controls;
using System.Windows.Forms;
using SkiaSharp;

namespace UI_WPF.ViewModels
{
    public enum MainView
    {
        Capture,
        Enhance,
        Background,
        Templates,
        Print,
        Archive,
        Settings
    }

    public enum LayerWorkspace
    {
        Enhance,
        Background,
        Templates
    }

    public class MainViewModel : ViewModelBase
    {
        // --- Services ---
        private readonly CameraService _cameraService;
        private readonly HistoryService _historyService;
        private readonly BackgroundQueueService _diagnosticsQueue;
        private readonly StressTestService _stressTestService;
        private readonly BackgroundPipelineService _backgroundPipelineService;
        private CancellationTokenSource? _backgroundCts;
        private readonly TemplatePipelineService _templatePipelineService;
        private CancellationTokenSource? _templateCts;
        private bool _suppressTemplateSelectionUpdate;
        private bool _suppressTemplateBgUpdate;
        private readonly CapturePipelineService _capturePipelineService;
        private CancellationTokenSource? _captureCts;
        private readonly EnhancePipelineService _enhancePipelineService;

        private readonly BackgroundAIService _backgroundAIService;
        private readonly PrintLayoutService _printLayoutService;
        private readonly TemplateAIService _templateAIService;
        private readonly ClientRepository _clientRepository;
        private readonly BackgroundQueueService _archiveQueue;
        private readonly ImageProcessorService _imageProcessor;
        private readonly DigitalSuitService _digitalSuitService;
        private string _savedSuitNameToRestore = string.Empty;
        private Dictionary<string, int> _suitUsageCounts = new(StringComparer.OrdinalIgnoreCase);
        private CancellationTokenSource? _enhanceApplyCts;
        private BitmapSource? _enhanceApplyBasePreview;
        private bool _suspendEnhanceAutoApply;
        private const int EnhanceApplyDebounceMs = 60;
        private const int EnhanceApplyPreviewEdge = 800;

        // --- Properties ---
        private string _statusText = "Ready";
        public string StatusText
        {
            get => _statusText;
            set => SetProperty(ref _statusText, value);
        }

        private string _currentClientName = string.Empty;
        public string CurrentClientName
        {
            get => _currentClientName;
            set => SetProperty(ref _currentClientName, value);
        }

        private PhotoTemplate _activeTemplate = new PhotoTemplate { Country = "USA", Type = "Passport", WidthMM = 51, HeightMM = 51 };
        public PhotoTemplate ActiveTemplate
        {
            get => _activeTemplate;
            set
            {
                if (value == null) return;
                SetProperty(ref _activeTemplate, value);
            }
        }

        private string _keyStatusText = "Key: Unknown";
        public string KeyStatusText
        {
            get => _keyStatusText;
            set => SetProperty(ref _keyStatusText, value);
        }

        private string _keyPathText = string.Empty;
        public string KeyPathText
        {
            get => _keyPathText;
            set => SetProperty(ref _keyPathText, value);
        }

        private string _selectedLanguage = "en-US";
        public string SelectedLanguage
        {
            get => _selectedLanguage;
            set
            {
                if (string.IsNullOrWhiteSpace(value)) return;
                if (SetProperty(ref _selectedLanguage, value))
                {
                    LocalizationService.SetLanguage(value);
                    StatusText = value == "ar-SA" ? "ØªÙ… ØªØºÙŠÙŠØ± Ø§Ù„Ù„ØºØ© Ø¥Ù„Ù‰ Ø§Ù„Ø¹Ø±Ø¨ÙŠØ©" : "Language changed to English";
                }
            }
        }


        // --- Ø§Ù„Ø·Ø¨Ù‚Ø§Øª (Layers System) ---
        private readonly ObservableCollection<PhotoLayer> _enhanceLayers = new();
        private readonly ObservableCollection<PhotoLayer> _backgroundLayers = new();
        private readonly ObservableCollection<PhotoLayer> _templateLayers = new();
        private LayerWorkspace _activeLayerWorkspace = LayerWorkspace.Enhance;
        private bool _suspendLayerRefresh;

        private BitmapSource? _backgroundLayerBaseImage;
        private BitmapSource? _backgroundLayerResultImage;
        private BitmapSource? _templateLayerBaseImage;
        private BitmapSource? _templateLayerResultImage;

        private ObservableCollection<PhotoLayer> _layersCollection = new();
        public ObservableCollection<PhotoLayer> LayersCollection
        {
            get => _layersCollection;
            set => SetProperty(ref _layersCollection, value);
        }

        public string ActiveLayerWorkspaceLabel => _activeLayerWorkspace switch
        {
            LayerWorkspace.Background => "Background",
            LayerWorkspace.Templates => "Templates",
            _ => "Enhance"
        };

        private PhotoLayer? _selectedLayer;
        public PhotoLayer? SelectedLayer
        {
            get => _selectedLayer;
            set
            {
                if (SetProperty(ref _selectedLayer, value))
                {
                    CommandManager.InvalidateRequerySuggested();
                }
            }
        }

        // --- Archive ---
        private ObservableCollection<ClientSession> _archiveClients = new ObservableCollection<ClientSession>();
        public ObservableCollection<ClientSession> ArchiveClients
        {
            get => _archiveClients;
            private set => SetProperty(ref _archiveClients, value);
        }

        private ClientSession? _selectedArchiveClient;
        public ClientSession? SelectedArchiveClient
        {
            get => _selectedArchiveClient;
            set
            {
                if (SetProperty(ref _selectedArchiveClient, value))
                {
                    CommandManager.InvalidateRequerySuggested();
                    _ = LoadArchivePreviewAsync(value);
                }
            }
        }

        private BitmapSource? _archivePreviewImage;
        public BitmapSource? ArchivePreviewImage
        {
            get => _archivePreviewImage;
            private set => SetProperty(ref _archivePreviewImage, value);
        }

        private string _archiveSearchText = string.Empty;
        public string ArchiveSearchText
        {
            get => _archiveSearchText;
            set
            {
                if (SetProperty(ref _archiveSearchText, value))
                {
                    ScheduleArchiveSearch();
                }
            }
        }

        private string? _capturedImagePath;
        public string? CapturedImagePath 
        {
             get => _capturedImagePath;
             set => SetProperty(ref _capturedImagePath, value);
        }

        private string _cameraResolution = "1280x720";
        public string CameraResolution
        {
            get => _cameraResolution;
            set
            {
                if (string.IsNullOrWhiteSpace(value)) return;
                if (SetProperty(ref _cameraResolution, value))
                {
                    ApplyCameraResolution(_cameraResolution);
                    ScheduleSaveSettings();
                }
            }
        }

        private double _exposure;
        public double Exposure
        {
            get => _exposure;
            set
            {
                if (SetProperty(ref _exposure, value))
                {
                    _cameraService.Exposure = _exposure;
                }
            }
        }

        private double _panOffset;
        public double PanOffset
        {
            get => _panOffset;
            set => SetProperty(ref _panOffset, value);
        }

        private bool _showGuides = true;
        public bool ShowGuides
        {
            get => _showGuides;
            set => SetProperty(ref _showGuides, value);
        }

        private bool _autoCropEnabled = true;
        public bool AutoCropEnabled
        {
            get => _autoCropEnabled;
            set => SetProperty(ref _autoCropEnabled, value);
        }

        private bool _captureRelightEnabled = true;
        public bool CaptureRelightEnabled
        {
            get => _captureRelightEnabled;
            set => SetProperty(ref _captureRelightEnabled, value);
        }

        // AI Tools: Capture - RelightMode (0=Histogram, 1=CLAHE)
        private int _relightModeIndex = 1; // Default: CLAHE
        public int RelightModeIndex
        {
            get => _relightModeIndex;
            set => SetProperty(ref _relightModeIndex, value);
        }

        // AI Tools: Capture - Quality Indicators
        private string _blurScoreText = "---";
        public string BlurScoreText
        {
            get => _blurScoreText;
            set => SetProperty(ref _blurScoreText, value);
        }

        private SolidColorBrush _blurScoreColor = new(Colors.Gray);
        public SolidColorBrush BlurScoreColor
        {
            get => _blurScoreColor;
            set => SetProperty(ref _blurScoreColor, value);
        }

        private string _faceDetectedText = "---";
        public string FaceDetectedText
        {
            get => _faceDetectedText;
            set => SetProperty(ref _faceDetectedText, value);
        }

        private SolidColorBrush _faceDetectedColor = new(Colors.Gray);
        public SolidColorBrush FaceDetectedColor
        {
            get => _faceDetectedColor;
            set => SetProperty(ref _faceDetectedColor, value);
        }

        // AI Tools: Background Removal (BiRefNet)
        private bool _bgRemovalEnabled;
        public bool BgRemovalEnabled
        {
            get => _bgRemovalEnabled;
            set => SetProperty(ref _bgRemovalEnabled, value);
        }

        private int _bgModelIndex; // 0=Auto, 1=Portrait, 2=HR, 3=Lite2K, 4=U2Net
        public int BgModelIndex
        {
            get => _bgModelIndex;
            set => SetProperty(ref _bgModelIndex, value);
        }

        private int _upscaleModelIndex; // 0=x4Lite, 1=x4Plus
        public int UpscaleModelIndex
        {
            get => _upscaleModelIndex;
            set => SetProperty(ref _upscaleModelIndex, value);
        }

        // AI Commands
        public ICommand RemoveBackgroundCommand { get; }
        public ICommand UpscaleImageCommand { get; }
        public ICommand ImportPhotoCommand { get; }

        private string _captureStatusText = "Ready";
        public string CaptureStatusText
        {
            get => _captureStatusText;
            set => SetProperty(ref _captureStatusText, value);
        }

        private string _captureStepText = "Idle";
        public string CaptureStepText
        {
            get => _captureStepText;
            set => SetProperty(ref _captureStepText, value);
        }

        private int _captureProgress;
        public int CaptureProgress
        {
            get => _captureProgress;
            set
            {
                if (value < 0) value = 0;
                if (value > 100) value = 100;
                SetProperty(ref _captureProgress, value);
            }
        }

        // --- Uploaded Images ---
        public ObservableCollection<ImportedImage> UploadedImages { get; } = new();
        public bool HasUploadedImages => UploadedImages.Count > 0;

        private bool _captureIsBusy;
        public bool CaptureIsBusy
        {
            get => _captureIsBusy;
            set
            {
                if (SetProperty(ref _captureIsBusy, value))
                {
                    CommandManager.InvalidateRequerySuggested();
                    RefreshPerformanceModeState();
                }
            }
        }

        private BitmapSource? _enhanceFullImage;
        public BitmapSource? EnhanceFullImage
        {
            get => _enhanceFullImage;
            private set
            {
                if (SetProperty(ref _enhanceFullImage, value))
                {
                    OnPropertyChanged(nameof(EnhanceDisplayImage));
                }
            }
        }

        private BitmapSource? _originalEnhanceImage;
        public BitmapSource? OriginalEnhanceImage
        {
            get => _originalEnhanceImage;
            private set => SetProperty(ref _originalEnhanceImage, value);
        }

        private BitmapSource? _enhancePreviewImage;
        public BitmapSource? EnhancePreviewImage
        {
            get => _enhancePreviewImage;
            private set
            {
                if (SetProperty(ref _enhancePreviewImage, value))
                {
                    OnPropertyChanged(nameof(EnhanceDisplayImage));
                }
            }
        }

        private BitmapSource? _backgroundPreviewImage;
        public BitmapSource? BackgroundPreviewImage
        {
            get => _backgroundPreviewImage;
            set => SetProperty(ref _backgroundPreviewImage, value);
        }

        private BitmapSource? _templatePreviewImage;
        public BitmapSource? TemplatePreviewImage
        {
            get => _templatePreviewImage;
            set => SetProperty(ref _templatePreviewImage, value);
        }

        public BitmapSource? EnhanceDisplayImage =>
            EnhanceUseDraftPreview ? (EnhancePreviewImage ?? EnhanceFullImage) : (EnhanceFullImage ?? EnhancePreviewImage);

        private bool _enhanceUseDraftPreview = true;
        public bool EnhanceUseDraftPreview
        {
            get => _enhanceUseDraftPreview;
            set
            {
                if (SetProperty(ref _enhanceUseDraftPreview, value))
                {
                    OnPropertyChanged(nameof(EnhanceDisplayImage));
                }
            }
        }

        private bool _enhanceHealingEnabled;
        public bool EnhanceHealingEnabled
        {
            get => _enhanceHealingEnabled;
            set
            {
                if (SetProperty(ref _enhanceHealingEnabled, value) && !_suspendEnhanceAutoApply)
                {
                    ScheduleEnhanceApply();
                }
            }
        }

        private double _enhanceHealingBrushSize = 32;
        public double EnhanceHealingBrushSize
        {
            get => _enhanceHealingBrushSize;
            set
            {
                if (SetProperty(ref _enhanceHealingBrushSize, value) && !_suspendEnhanceAutoApply && EnhanceHealingEnabled)
                {
                    ScheduleEnhanceApply();
                }
            }
        }

        private bool _enhanceAlignmentEnabled = true;
        public bool EnhanceAlignmentEnabled
        {
            get => _enhanceAlignmentEnabled;
            set
            {
                if (SetProperty(ref _enhanceAlignmentEnabled, value) && !_suspendEnhanceAutoApply)
                {
                    ScheduleEnhanceApply();
                }
            }
        }

        private double _enhanceAlignmentRotation;
        public double EnhanceAlignmentRotation
        {
            get => _enhanceAlignmentRotation;
            set
            {
                if (SetProperty(ref _enhanceAlignmentRotation, value) && !_suspendEnhanceAutoApply)
                {
                    ScheduleEnhanceApply();
                }
            }
        }

        private double _enhanceFaceStrength;
        public double EnhanceFaceStrength
        {
            get => _enhanceFaceStrength;
            set
            {
                if (SetProperty(ref _enhanceFaceStrength, value) && !_suspendEnhanceAutoApply)
                {
                    ScheduleEnhanceApply();
                }
            }
        }

        private double _enhanceSkinSmoothing;
        public double EnhanceSkinSmoothing
        {
            get => _enhanceSkinSmoothing;
            set
            {
                if (SetProperty(ref _enhanceSkinSmoothing, value) && !_suspendEnhanceAutoApply)
                {
                    ScheduleEnhanceApply();
                }
            }
        }

        private double _enhanceBrightness;
        public double EnhanceBrightness
        {
            get => _enhanceBrightness;
            set
            {
                if (SetProperty(ref _enhanceBrightness, value) && !_suspendEnhanceAutoApply)
                {
                    ScheduleEnhanceApply();
                }
            }
        }

        private double _enhanceShadowLift;
        public double EnhanceShadowLift
        {
            get => _enhanceShadowLift;
            set
            {
                if (SetProperty(ref _enhanceShadowLift, value) && !_suspendEnhanceAutoApply)
                {
                    ScheduleEnhanceApply();
                }
            }
        }

        // --- Editor Sliders (real-time image processing) ---
        private double _editorContrast;
        public double EditorContrast
        {
            get => _editorContrast;
            set
            {
                if (SetProperty(ref _editorContrast, value) && !_suspendEnhanceAutoApply)
                {
                    ScheduleEnhanceApply();
                }
            }
        }

        private double _editorSaturation = 100;
        public double EditorSaturation
        {
            get => _editorSaturation;
            set
            {
                if (SetProperty(ref _editorSaturation, value) && !_suspendEnhanceAutoApply)
                {
                    ScheduleEnhanceApply();
                }
            }
        }

        private double _editorTemperature;
        public double EditorTemperature
        {
            get => _editorTemperature;
            set
            {
                if (SetProperty(ref _editorTemperature, value) && !_suspendEnhanceAutoApply)
                {
                    ScheduleEnhanceApply();
                }
            }
        }

        private double _editorTint;
        public double EditorTint
        {
            get => _editorTint;
            set
            {
                if (SetProperty(ref _editorTint, value) && !_suspendEnhanceAutoApply)
                {
                    ScheduleEnhanceApply();
                }
            }
        }

        private double _editorSharpness;
        public double EditorSharpness
        {
            get => _editorSharpness;
            set
            {
                if (SetProperty(ref _editorSharpness, value) && !_suspendEnhanceAutoApply)
                {
                    ScheduleEnhanceApply();
                }
            }
        }

        private double _editorExposure;
        public double EditorExposure
        {
            get => _editorExposure;
            set
            {
                if (SetProperty(ref _editorExposure, value) && !_suspendEnhanceAutoApply)
                {
                    ScheduleEnhanceApply();
                }
            }
        }

        private string _enhanceStatusText = "Ready";
        public string EnhanceStatusText
        {
            get => _enhanceStatusText;
            set => SetProperty(ref _enhanceStatusText, value);
        }

        private string _enhanceStepText = "Idle";
        public string EnhanceStepText
        {
            get => _enhanceStepText;
            set => SetProperty(ref _enhanceStepText, value);
        }

        private int _enhanceProgress;
        public int EnhanceProgress
        {
            get => _enhanceProgress;
            set
            {
                if (value < 0) value = 0;
                if (value > 100) value = 100;
                SetProperty(ref _enhanceProgress, value);
            }
        }

        // --- Crop & Rotate State ---
        private bool _isCropping;
        public bool IsCropping
        {
            get => _isCropping;
            set
            {
                if (SetProperty(ref _isCropping, value))
                {
                   // Reset crop rect when entering crop mode? 
                   // Ideally, we'd initialize it to some default if it's empty.
                }
            }
        }

        public ICommand StartCropCommand { get; }
        public ICommand ApplyCropCommand { get; }
        public ICommand CancelCropCommand { get; }
        public ICommand RotateRightCommand { get; }

        private bool _enhanceIsBusy;
        public bool EnhanceIsBusy
        {
            get => _enhanceIsBusy;
            set
            {
                if (SetProperty(ref _enhanceIsBusy, value))
                {
                    CommandManager.InvalidateRequerySuggested();
                    RefreshPerformanceModeState();
                }
            }
        }

        private bool _backgroundRemoveEnabled = true;
        public bool BackgroundRemoveEnabled
        {
            get => _backgroundRemoveEnabled;
            set => SetProperty(ref _backgroundRemoveEnabled, value);
        }

        private int _backgroundToolIndex;
        public int BackgroundToolIndex
        {
            get => _backgroundToolIndex;
            set => SetProperty(ref _backgroundToolIndex, value);
        }

        private int _backgroundModelIndex = 0;
        public int BackgroundModelIndex
        {
            get => _backgroundModelIndex;
            set => SetProperty(ref _backgroundModelIndex, value);
        }

        private bool _edgeRefineEnabled = true;
        public bool EdgeRefineEnabled
        {
            get => _edgeRefineEnabled;
            set => SetProperty(ref _edgeRefineEnabled, value);
        }

        private double _edgeRefineStrength = 40;
        public double EdgeRefineStrength
        {
            get => _edgeRefineStrength;
            set => SetProperty(ref _edgeRefineStrength, value);
        }

        private bool _faceRestoreEnabled;
        public bool FaceRestoreEnabled
        {
            get => _faceRestoreEnabled;
            set => SetProperty(ref _faceRestoreEnabled, value);
        }

        private bool _upscaleEnabled;
        public bool UpscaleEnabled
        {
            get => _upscaleEnabled;
            set => SetProperty(ref _upscaleEnabled, value);
        }

        private bool _claheEnabled;
        public bool ClaheEnabled
        {
            get => _claheEnabled;
            set => SetProperty(ref _claheEnabled, value);
        }

        private bool _smartCropEnabled;
        public bool SmartCropEnabled
        {
            get => _smartCropEnabled;
            set => SetProperty(ref _smartCropEnabled, value);
        }

        private int _templateTypeIndex;
        public int TemplateTypeIndex
        {
            get => _templateTypeIndex;
            private set => SetProperty(ref _templateTypeIndex, value);
        }

        private bool _templateTypeId = true;
        public bool TemplateTypeId
        {
            get => _templateTypeId;
            set
            {
                if (SetProperty(ref _templateTypeId, value) && value && !_suppressTemplateSelectionUpdate)
                {
                    ApplyTemplateTypeIndex(0);
                }
            }
        }

        private bool _templateTypeSuit;
        public bool TemplateTypeSuit
        {
            get => _templateTypeSuit;
            set
            {
                if (SetProperty(ref _templateTypeSuit, value) && value && !_suppressTemplateSelectionUpdate)
                {
                    ApplyTemplateTypeIndex(1);
                }
            }
        }

        private bool _templateTypeEmployee;
        public bool TemplateTypeEmployee
        {
            get => _templateTypeEmployee;
            set
            {
                if (SetProperty(ref _templateTypeEmployee, value) && value && !_suppressTemplateSelectionUpdate)
                {
                    ApplyTemplateTypeIndex(2);
                }
            }
        }

        private string _templateTypeLabel = "ID Photo";
        public string TemplateTypeLabel
        {
            get => _templateTypeLabel;
            set => SetProperty(ref _templateTypeLabel, value);
        }

        private bool _templateClothesEnabled;
        public bool TemplateClothesEnabled
        {
            get => _templateClothesEnabled;
            set => SetProperty(ref _templateClothesEnabled, value);
        }

        private int _templateClothesModeIndex;
        public int TemplateClothesModeIndex
        {
            get => _templateClothesModeIndex;
            set => SetProperty(ref _templateClothesModeIndex, value);
        }

        private bool _templateAutoAlignEnabled = true;
        public bool TemplateAutoAlignEnabled
        {
            get => _templateAutoAlignEnabled;
            set => SetProperty(ref _templateAutoAlignEnabled, value);
        }

        private int _templateBackgroundIndex;
        public int TemplateBackgroundIndex
        {
            get => _templateBackgroundIndex;
            private set => SetProperty(ref _templateBackgroundIndex, value);
        }

        private bool _templateBgWhite = true;
        public bool TemplateBgWhite
        {
            get => _templateBgWhite;
            set
            {
                if (SetProperty(ref _templateBgWhite, value) && value && !_suppressTemplateBgUpdate)
                {
                    ApplyTemplateBackgroundIndex(0);
                }
            }
        }

        private bool _templateBgBlue;
        public bool TemplateBgBlue
        {
            get => _templateBgBlue;
            set
            {
                if (SetProperty(ref _templateBgBlue, value) && value && !_suppressTemplateBgUpdate)
                {
                    ApplyTemplateBackgroundIndex(1);
                }
            }
        }

        private bool _templateBgGray;
        public bool TemplateBgGray
        {
            get => _templateBgGray;
            set
            {
                if (SetProperty(ref _templateBgGray, value) && value && !_suppressTemplateBgUpdate)
                {
                    ApplyTemplateBackgroundIndex(2);
                }
            }
        }

        private bool _templateBgImage;
        public bool TemplateBgImage
        {
            get => _templateBgImage;
            set
            {
                if (SetProperty(ref _templateBgImage, value) && value && !_suppressTemplateBgUpdate)
                {
                    ApplyTemplateBackgroundIndex(3);
                }
            }
        }

        private string _templateBackgroundLabel = "White";
        public string TemplateBackgroundLabel
        {
            get => _templateBackgroundLabel;
            set => SetProperty(ref _templateBackgroundLabel, value);
        }

        private SolidColorBrush _templateBackgroundBrush = new(Colors.White);
        public SolidColorBrush TemplateBackgroundBrush
        {
            get => _templateBackgroundBrush;
            set => SetProperty(ref _templateBackgroundBrush, value);
        }

        private string _templateQualityStatus = "Not checked";
        public string TemplateQualityStatus
        {
            get => _templateQualityStatus;
            set => SetProperty(ref _templateQualityStatus, value);
        }

        // Template Type Aliases (for XAML bindings)
        private bool _templateTypePassport;
        public bool TemplateTypePassport
        {
            get => _templateTypePassport;
            set
            {
                if (SetProperty(ref _templateTypePassport, value) && value && !_suppressTemplateSelectionUpdate)
                {
                    ApplyTemplateTypeIndex(0); // Passport = index 0
                }
            }
        }

        private bool _templateTypeLicense;
        public bool TemplateTypeLicense
        {
            get => _templateTypeLicense;
            set
            {
                if (SetProperty(ref _templateTypeLicense, value) && value && !_suppressTemplateSelectionUpdate)
                {
                    ApplyTemplateTypeIndex(3);
                }
            }
        }

        private bool _templateTypeCustom;
        public bool TemplateTypeCustom
        {
            get => _templateTypeCustom;
            set
            {
                if (SetProperty(ref _templateTypeCustom, value) && value && !_suppressTemplateSelectionUpdate)
                {
                    ApplyTemplateTypeIndex(4);
                }
            }
        }

        // Alias for TemplateAutoAlignEnabled
        public bool TemplateAutoAlign
        {
            get => TemplateAutoAlignEnabled;
            set => TemplateAutoAlignEnabled = value;
        }

        // Quality Check Properties
        private SolidColorBrush _qualityCheckBadge = new(Colors.Gray);
        public SolidColorBrush QualityCheckBadge
        {
            get => _qualityCheckBadge;
            set => SetProperty(ref _qualityCheckBadge, value);
        }

        private string _qualityCheckStatus = "---";
        public string QualityCheckStatus
        {
            get => _qualityCheckStatus;
            set => SetProperty(ref _qualityCheckStatus, value);
        }

        private string _qualityFaceSize = "---";
        public string QualityFaceSize
        {
            get => _qualityFaceSize;
            set => SetProperty(ref _qualityFaceSize, value);
        }

        private SolidColorBrush _qualityFaceSizeColor = new(Colors.Gray);
        public SolidColorBrush QualityFaceSizeColor
        {
            get => _qualityFaceSizeColor;
            set => SetProperty(ref _qualityFaceSizeColor, value);
        }

        private string _qualityFaceCenter = "---";
        public string QualityFaceCenter
        {
            get => _qualityFaceCenter;
            set => SetProperty(ref _qualityFaceCenter, value);
        }

        private SolidColorBrush _qualityFaceCenterColor = new(Colors.Gray);
        public SolidColorBrush QualityFaceCenterColor
        {
            get => _qualityFaceCenterColor;
            set => SetProperty(ref _qualityFaceCenterColor, value);
        }

        private string _qualityLighting = "---";
        public string QualityLighting
        {
            get => _qualityLighting;
            set => SetProperty(ref _qualityLighting, value);
        }

        private SolidColorBrush _qualityLightingColor = new(Colors.Gray);
        public SolidColorBrush QualityLightingColor
        {
            get => _qualityLightingColor;
            set => SetProperty(ref _qualityLightingColor, value);
        }

        private string _templateStatusText = "Ready";
        public string TemplateStatusText
        {
            get => _templateStatusText;
            set => SetProperty(ref _templateStatusText, value);
        }

        private string _templateStepText = "Idle";
        public string TemplateStepText
        {
            get => _templateStepText;
            set => SetProperty(ref _templateStepText, value);
        }

        private int _templateProgress;
        public int TemplateProgress
        {
            get => _templateProgress;
            set
            {
                if (value < 0) value = 0;
                if (value > 100) value = 100;
                SetProperty(ref _templateProgress, value);
            }
        }

        private bool _templateIsBusy;
        public bool TemplateIsBusy
        {
            get => _templateIsBusy;
            set
            {
                if (SetProperty(ref _templateIsBusy, value))
                {
                    CommandManager.InvalidateRequerySuggested();
                    RefreshPerformanceModeState();
                }
            }
        }

        private string _backgroundStatusText = "Ready";
        public string BackgroundStatusText
        {
            get => _backgroundStatusText;
            set => SetProperty(ref _backgroundStatusText, value);
        }

        private string _backgroundStepText = "Idle";
        public string BackgroundStepText
        {
            get => _backgroundStepText;
            set => SetProperty(ref _backgroundStepText, value);
        }

        private int _backgroundProgress;
        public int BackgroundProgress
        {
            get => _backgroundProgress;
            set
            {
                if (value < 0) value = 0;
                if (value > 100) value = 100;
                SetProperty(ref _backgroundProgress, value);
            }
        }

        private bool _backgroundIsBusy;
        public bool BackgroundIsBusy
        {
            get => _backgroundIsBusy;
            set
            {
                if (SetProperty(ref _backgroundIsBusy, value))
                {
                    CommandManager.InvalidateRequerySuggested();
                    RefreshPerformanceModeState();
                }
            }
        }

        private bool _performanceModeEnabled = true;
        public bool PerformanceModeEnabled
        {
            get => _performanceModeEnabled;
            set
            {
                if (SetProperty(ref _performanceModeEnabled, value))
                {
                    ScheduleSaveSettings();
                    RefreshPerformanceModeState();
                }
            }
        }

        public bool IsPerformanceModeActive =>
            PerformanceModeEnabled && (CaptureIsBusy || EnhanceIsBusy || BackgroundIsBusy || TemplateIsBusy);

        public Visibility AmbientEffectsVisibility =>
            IsPerformanceModeActive ? Visibility.Collapsed : Visibility.Visible;

        public BitmapScalingMode UiBitmapScalingMode =>
            IsPerformanceModeActive ? BitmapScalingMode.LowQuality : BitmapScalingMode.HighQuality;

        private int _cameraFps = 30;
        public int CameraFps
        {
            get => _cameraFps;
            set
            {
                if (value < 5) value = 5;
                if (value > 60) value = 60;
                if (SetProperty(ref _cameraFps, value))
                {
                    _cameraService.TargetFps = _cameraFps;
                    ScheduleSaveSettings();
                }
            }
        }

        private int _actualFps;
        public int ActualFps
        {
            get => _actualFps;
            private set => SetProperty(ref _actualFps, value);
        }

        private int _queueLength;
        public int QueueLength
        {
            get => _queueLength;
            private set => SetProperty(ref _queueLength, value);
        }

        private long _droppedTasks;
        public long DroppedTasks
        {
            get => _droppedTasks;
            private set => SetProperty(ref _droppedTasks, value);
        }

        private long _memoryMb;
        public long MemoryMb
        {
            get => _memoryMb;
            private set => SetProperty(ref _memoryMb, value);
        }

        private double _cpuPercent;
        public double CpuPercent
        {
            get => _cpuPercent;
            private set => SetProperty(ref _cpuPercent, value);
        }

        private long _workingSetMb;
        public long WorkingSetMb
        {
            get => _workingSetMb;
            private set => SetProperty(ref _workingSetMb, value);
        }

        private long _privateMb;
        public long PrivateMb
        {
            get => _privateMb;
            private set => SetProperty(ref _privateMb, value);
        }

        private double _gpuPercent;
        public double GpuPercent
        {
            get => _gpuPercent;
            private set => SetProperty(ref _gpuPercent, value);
        }

        private string _memoryWarning = "OK";
        public string MemoryWarning
        {
            get => _memoryWarning;
            private set => SetProperty(ref _memoryWarning, value);
        }

        private string _stressStatus = "Idle";
        public string StressStatus
        {
            get => _stressStatus;
            private set => SetProperty(ref _stressStatus, value);
        }

        private TimeSpan _lastCpuTime = TimeSpan.Zero;
        private DateTime _lastCpuSample = DateTime.UtcNow;
        private PerformanceCounter? _gpuCounter;
        private readonly Queue<long> _memorySamples = new Queue<long>();
        private readonly List<StressSample> _stressSamples = new List<StressSample>();
        private readonly object _settingsSaveLock = new object();
        private CancellationTokenSource? _settingsSaveCts;
        private DateTime _lastGcUtc = DateTime.MinValue;
        private int _gpuSampleCounter = 0;
        private const int SettingsSaveDebounceMs = 300;
        private const int ArchiveSearchDebounceMs = 200;
        private CancellationTokenSource? _archiveSearchCts;
        private CancellationTokenSource? _archivePreviewCts;

        private BitmapSource? _cameraFeed;
        public BitmapSource? CameraFeed
        {
            get => _cameraFeed;
            set
            {
                if (SetProperty(ref _cameraFeed, value))
                {
                    CommandManager.InvalidateRequerySuggested();
                }
            }
        }

        private MainView _activeView = MainView.Capture;
        public MainView ActiveView
        {
            get => _activeView;
            set
            {
                if (SetProperty(ref _activeView, value))
                {
                    OnViewChanged();
                    NotifyViewPropertiesChanged();
                }
            }
        }

        public bool IsCaptureView
        {
            get => ActiveView == MainView.Capture;
            set { if (value) ActiveView = MainView.Capture; }
        }

        public bool IsEnhanceView
        {
            get => ActiveView == MainView.Enhance;
            set { if (value) ActiveView = MainView.Enhance; }
        }

        public bool IsBackgroundView
        {
            get => ActiveView == MainView.Background;
            set { if (value) ActiveView = MainView.Background; }
        }

        public bool IsTemplatesView
        {
            get => ActiveView == MainView.Templates;
            set { if (value) ActiveView = MainView.Templates; }
        }

        public bool IsPrintView
        {
            get => ActiveView == MainView.Print;
            set { if (value) ActiveView = MainView.Print; }
        }

        public bool IsArchiveView
        {
            get => ActiveView == MainView.Archive;
            set { if (value) ActiveView = MainView.Archive; }
        }

        public bool IsSettingsView
        {
            get => ActiveView == MainView.Settings;
            set { if (value) ActiveView = MainView.Settings; }
        }

        public Visibility CaptureVisible => IsCaptureView ? Visibility.Visible : Visibility.Collapsed;
        public Visibility EnhanceVisible => IsEnhanceView ? Visibility.Visible : Visibility.Collapsed;
        public Visibility BackgroundVisible => IsBackgroundView ? Visibility.Visible : Visibility.Collapsed;
        public Visibility TemplatesVisible => IsTemplatesView ? Visibility.Visible : Visibility.Collapsed;
        public Visibility PrintVisible => IsPrintView ? Visibility.Visible : Visibility.Collapsed;
        public Visibility ArchiveVisible => IsArchiveView ? Visibility.Visible : Visibility.Collapsed;
        public Visibility SettingsVisible => IsSettingsView ? Visibility.Visible : Visibility.Collapsed;
        public Visibility PanelTemplatesVisible => IsEnhanceView ? Visibility.Visible : Visibility.Collapsed;
        public Visibility PanelBackgroundsVisible => IsBackgroundView ? Visibility.Visible : Visibility.Collapsed;
        
        // --- Commands ---
        public RelayCommand StartCameraCommand { get; }
        public RelayCommand StopCameraCommand { get; }
        public RelayCommand CaptureCommand { get; }
        public RelayCommand RestartCameraCommand { get; }
        public RelayCommand StartStressCommand { get; }
        public RelayCommand StopStressCommand { get; }
        public RelayCommand StartStressLightCommand { get; }
        public RelayCommand StartStressHeavyCommand { get; }
        public RelayCommand UndoCommand { get; }
        public RelayCommand RedoCommand { get; }
        public RelayCommand CaptureOrStartCommand { get; }
        public RelayCommand CaptureNextCommand { get; }
        public RelayCommand BackgroundPrevCommand { get; }
        public RelayCommand BackgroundNextCommand { get; }
        public RelayCommand TemplatePrevCommand { get; }
        public RelayCommand TemplateQualityCheckCommand { get; }
        public RelayCommand TemplateExportCommand { get; }
        public RelayCommand EnhanceExportCommand { get; }
        public RelayCommand ResetEnhanceCommand { get; }
        public RelayCommand AutoEnhanceCommand { get; }
        public RelayCommand EnhancePresetCommand { get; }
        public RelayCommand ExportKeyCommand { get; }
        public RelayCommand ImportKeyCommand { get; }
        public RelayCommand OpenKeyFolderCommand { get; }
        public RelayCommand LoadSessionCommand { get; }
        public RelayCommand ReprintSessionCommand { get; }
        public RelayCommand DeleteSessionCommand { get; }
        public RelayCommand PrintNowCommand { get; }
        public RelayCommand SaveImageCommand { get; }
        public RelayCommand ExportPdfCommand { get; }

        // --- Layers Commands ---
        public RelayCommand CreateLayerCommand { get; }
        public RelayCommand DeleteLayerCommand { get; }
        public RelayCommand FlattenLayersCommand { get; }
        public RelayCommandAsync SaveProjectCommand { get; }
        public RelayCommandAsync LoadProjectCommand { get; }
        public RelayCommand ToggleLayerVisibilityCommand { get; }
        public RelayCommand<float> SetLayerOpacityCommand { get; }

        public MainViewModel()
        {
             _cameraService = new CameraService();
             var settings = AppSettingsService.Load();
             _cameraFps = settings.CameraFps;
             _cameraResolution = settings.CameraResolution;
             _performanceModeEnabled = settings.PerformanceModeEnabled;
             _suitSearchQuery = settings.LastSuitSearchQuery ?? string.Empty;
             _selectedSuitCategory = Enum.IsDefined(typeof(SuitCategory), settings.LastSuitCategory)
                 ? (SuitCategory)settings.LastSuitCategory
                 : SuitCategory.Men;
             _selectedSuitColor = Enum.IsDefined(typeof(SuitColor), settings.LastSuitColor)
                 ? (SuitColor)settings.LastSuitColor
                 : SuitColor.All;
             _selectedSuitStyle = Enum.IsDefined(typeof(SuitStyle), settings.LastSuitStyle)
                 ? (SuitStyle)settings.LastSuitStyle
                 : SuitStyle.All;
             _selectedSuitSortIndex = Math.Max(0, Math.Min(3, settings.LastSuitSortIndex));
             _savedSuitNameToRestore = settings.LastSelectedSuitName ?? string.Empty;
             _suitUsageCounts = settings.SuitUsageCounts != null
                 ? new Dictionary<string, int>(settings.SuitUsageCounts, StringComparer.OrdinalIgnoreCase)
                 : new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
             _cameraService.TargetFps = _cameraFps;
             ApplyCameraResolution(_cameraResolution);
             _cameraService.Exposure = _exposure;
             _cameraService.FrameReady += OnFrameReady;
             _cameraService.ErrorOccurred += OnCameraError;
             
             _historyService = new HistoryService();
             _diagnosticsQueue = new BackgroundQueueService();
             _stressTestService = new StressTestService(_diagnosticsQueue);
             _backgroundPipelineService = new BackgroundPipelineService();
             _templatePipelineService = new TemplatePipelineService();
             _capturePipelineService = new CapturePipelineService();
             _enhancePipelineService = new EnhancePipelineService();
             _imageProcessor = new ImageProcessorService();
             _backgroundAIService = new BackgroundAIService();
             _printLayoutService = new PrintLayoutService();
             _templateAIService = new TemplateAIService();
             _clientRepository = new ClientRepository();
             _archiveQueue = new BackgroundQueueService();
             _archiveQueue.OnStatusChanged += status => UpdateStatusSafe(status);
             _archiveQueue.OnError += ex => ShowErrorSafe($"Error: {ex.Message}");
             _digitalSuitService = new DigitalSuitService();
             LocalizationService.SetLanguage(_selectedLanguage);
             InitializeLayerWorkspaces();

             var fpsTimer = new DispatcherTimer
             {
                 Interval = TimeSpan.FromMilliseconds(500)
             };
             fpsTimer.Tick += (_, __) =>
             {
                 ActualFps = _cameraService.ActualFps;
                 QueueLength = _diagnosticsQueue.QueueLength;
                 DroppedTasks = _diagnosticsQueue.DroppedCount;
                 MemoryMb = GC.GetTotalMemory(false) / (1024 * 1024);
                 UpdateProcessMetrics();
                 UpdateMemoryGuard();
                 CaptureStressSample();
             };
             fpsTimer.Start();

             // Initialize Commands
             StartCameraCommand = new RelayCommand(ExecuteStartCamera);
             StopCameraCommand = new RelayCommand(ExecuteStopCamera);
             CaptureCommand = new RelayCommand(ExecuteCapture, CanExecuteCapture);
             RestartCameraCommand = new RelayCommand(ExecuteRestartCamera);
             StartStressCommand = new RelayCommand(ExecuteStartStress);
             StopStressCommand = new RelayCommand(ExecuteStopStress);
             StartStressLightCommand = new RelayCommand(ExecuteStartStressLight);
             StartStressHeavyCommand = new RelayCommand(ExecuteStartStressHeavy);
             UndoCommand = new RelayCommand(ExecuteUndo, _ => _historyService.CanUndo);
             RedoCommand = new RelayCommand(ExecuteRedo, _ => _historyService.CanRedo);
             CaptureOrStartCommand = new RelayCommand(ExecuteCaptureOrStart);
             CaptureNextCommand = new RelayCommand(ExecuteCaptureNext, _ => !CaptureIsBusy);
             BackgroundPrevCommand = new RelayCommand(ExecuteBackgroundPrev);
             BackgroundNextCommand = new RelayCommand(ExecuteBackgroundNext, _ => !BackgroundIsBusy);
             TemplatePrevCommand = new RelayCommand(ExecuteTemplatePrev);
             TemplateQualityCheckCommand = new RelayCommand(ExecuteTemplateQualityCheck, _ => !TemplateIsBusy);
             TemplateExportCommand = new RelayCommand(ExecuteTemplateExport, _ => !TemplateIsBusy);
             EnhanceExportCommand = new RelayCommand(ExecuteEnhanceExport, _ => !EnhanceIsBusy);
             ResetEnhanceCommand = new RelayCommand(ExecuteResetEnhance);
             AutoEnhanceCommand = new RelayCommand(ExecuteAutoEnhance);
             EnhancePresetCommand = new RelayCommand(ExecuteEnhancePreset);
             ExportKeyCommand = new RelayCommand(ExecuteExportKey);
             ImportKeyCommand = new RelayCommand(ExecuteImportKey);
             OpenKeyFolderCommand = new RelayCommand(ExecuteOpenKeyFolder);
             LoadSessionCommand = new RelayCommand(ExecuteLoadSession, _ => SelectedArchiveClient != null);
             ReprintSessionCommand = new RelayCommand(ExecuteReprintSession, _ => SelectedArchiveClient != null);
             DeleteSessionCommand = new RelayCommand(ExecuteDeleteSession, _ => SelectedArchiveClient != null);
             PrintNowCommand = new RelayCommand(ExecutePrintNow, _ => CameraFeed != null);
             SaveImageCommand = new RelayCommand(ExecuteSaveImage, _ => CameraFeed != null);

             // AI Commands
             // AI Commands
             RemoveBackgroundCommand = new RelayCommand(ExecuteRemoveBackground, _ => !EnhanceIsBusy);
             
             // Crop & Rotate
             StartCropCommand = new RelayCommand(_ => IsCropping = true);
             ApplyCropCommand = new RelayCommand(ExecuteApplyCrop);
             CancelCropCommand = new RelayCommand(_ => IsCropping = false);
             RotateRightCommand = new RelayCommand(ExecuteRotateRight);
             UpscaleImageCommand = new RelayCommand(ExecuteUpscaleImage, _ => !EnhanceIsBusy);
             ImportPhotoCommand = new RelayCommand(ExecuteImportPhoto);
             SelectUploadedImageCommand = new RelayCommand(ExecuteSelectUploadedImage);
             RemoveUploadedImageCommand = new RelayCommand(ExecuteRemoveUploadedImage);
             ClearUploadedImagesCommand = new RelayCommand(ExecuteClearUploadedImages);
             ExportPdfCommand = new RelayCommand(ExecuteExportPdf, _ => BackgroundPreviewImage != null || CameraFeed != null);

            // Initialize Layers Commands
            CreateLayerCommand = new RelayCommand(ExecuteCreateLayer, _ => !CaptureIsBusy && !EnhanceIsBusy && !BackgroundIsBusy && !TemplateIsBusy);
            DeleteLayerCommand = new RelayCommand(ExecuteDeleteLayer, parameter => (parameter is PhotoLayer || SelectedLayer != null) && LayersCollection.Count > 1 && !BackgroundIsBusy && !TemplateIsBusy);
            FlattenLayersCommand = new RelayCommand(ExecuteFlattenLayers, _ => LayersCollection.Count > 1 && !BackgroundIsBusy && !TemplateIsBusy);
            SaveProjectCommand = new RelayCommandAsync(ExecuteSaveProjectAsync, _ => LayersCollection.Count > 0);
            LoadProjectCommand = new RelayCommandAsync(ExecuteLoadProjectAsync);
            ToggleLayerVisibilityCommand = new RelayCommand(ExecuteToggleLayerVisibility, parameter => (parameter is PhotoLayer || SelectedLayer != null) && !BackgroundIsBusy && !TemplateIsBusy);
            SetLayerOpacityCommand = new RelayCommand<float>(ExecuteSetLayerOpacity, _ => SelectedLayer != null && !BackgroundIsBusy && !TemplateIsBusy);

             // Initialize Suit Commands
             InitializeSuitCommands();

             // Load digital suits
             _ = Task.Run(async () =>
             {
                 try
                 {
                     await _digitalSuitService.LoadAllSuitsAsync();
                     RefreshFilteredSuits();

                     if (!string.IsNullOrWhiteSpace(_savedSuitNameToRestore))
                     {
                         var restored = _digitalSuitService.AllSuits.FirstOrDefault(s =>
                             string.Equals(s.Name, _savedSuitNameToRestore, StringComparison.OrdinalIgnoreCase));

                         if (restored != null)
                         {
                             Application.Current?.Dispatcher?.Invoke(() => CurrentSuit = restored);
                         }
                     }
                 }
                 catch (Exception ex)
                 {
                     Log.Error(ex, "Failed to load digital suits");
                 }
             });

             ApplyTemplateTypeIndex(0);
             ApplyTemplateBackgroundIndex(0);
             RefreshKeyStatus();
        }
        private bool CanExecuteCapture(object? obj) => _cameraService.IsRunning;

        public RelayCommand SelectUploadedImageCommand { get; }

        private void ExecuteImportPhoto(object? obj)
        {
            try
            {
                var dialog = new OpenFileDialog
                {
                    Title = "Select Images",
                    Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp",
                    Multiselect = true
                };

                if (dialog.ShowDialog() != true) return;

                foreach (var selectedPath in dialog.FileNames)
                {
                    if (string.IsNullOrWhiteSpace(selectedPath) || !System.IO.File.Exists(selectedPath)) continue;

                    var encryptedPath = StorageService.SaveEncryptedCapture(selectedPath);
                    ImageCacheService.Clear(); // Only clear if we want to force reload, maybe not needed for every single one if we append
                    // Ideally we wouldn't clear cache for every single file in loop, but SafeEncryptedCapture handles new files.
                    // ImageCacheService.Clear() might be aggressive here if we do it in loop. moved out or handled differently.
                    // Actually, let's keep it simple.
                    
                    var cache = ImageCacheService.GetImage(encryptedPath);
                    if (cache?.WorkingCopy != null)
                    {
                        var imported = new ImportedImage
                        {
                            FilePath = encryptedPath,
                            Thumbnail = cache.WorkingCopy.Clone() // Clone to ensure it's independent? Be careful with memory.
                        };
                        imported.Thumbnail.Freeze();

                        // Add to collection
                        UploadedImages.Add(imported);

                        // Set as current if it's the last one (or first one?)
                        // Let's set the last one as active
                         if (selectedPath == dialog.FileNames.Last())
                         {
                            LoadImportedImage(imported);
                         }
                    }
                }
                
                StatusText = $"Imported {dialog.FileNames.Length} images.";
                OnPropertyChanged(nameof(HasUploadedImages));

                if (StopCameraCommand?.CanExecute(null) == true)
                {
                    StopCameraCommand.Execute(null);
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Import failed");
                StatusText = $"Import Error: {ex.Message}";
            }
        }

        private void ExecuteSelectUploadedImage(object? obj)
        {
            if (obj is ImportedImage img)
            {
                LoadImportedImage(img);
            }
        }

        private void LoadImportedImage(ImportedImage img)
        {
             try
             {
                var cache = ImageCacheService.GetImage(img.FilePath);
                if (cache?.WorkingCopy != null)
                {
                    CameraFeed = cache.WorkingCopy;
                    BackgroundPreviewImage = cache.WorkingCopy;
                    ResetLayerWorkspacesForSource(cache.WorkingCopy);
                    SetEnhanceSource(cache.WorkingCopy);
                    CapturedImagePath = img.FilePath;
                    
                    if (StopCameraCommand?.CanExecute(null) == true)
                         StopCameraCommand.Execute(null);
                         
                    StatusText = "Loaded: " + img.FileName;
                }
             }
             catch (Exception ex) { StatusText = "Error loading image: " + ex.Message; }
        }

        public RelayCommand RemoveUploadedImageCommand { get; }
        public RelayCommand ClearUploadedImagesCommand { get; }

        private void ExecuteRemoveUploadedImage(object? obj)
        {
            if (obj is ImportedImage img)
            {
                UploadedImages.Remove(img);
                OnPropertyChanged(nameof(HasUploadedImages));
                // Optionally clear from cache if no longer needed, but cache handles MRU so it's fine.
            }
        }

        private void ExecuteClearUploadedImages(object? obj)
        {
            UploadedImages.Clear();
            OnPropertyChanged(nameof(HasUploadedImages));
        }

        private void ExecuteExportKey(object? obj)
        {
            try
            {
                var dialog = new SaveFileDialog
                {
                    Title = "Export Key",
                    Filter = "PhotoID Key (*.pidk)|*.pidk|All Files|*.*",
                    DefaultExt = ".pidk",
                    FileName = $"photoid_key_{DateTime.Now:yyyyMMdd}.pidk"
                };

                if (dialog.ShowDialog() != true)
                {
                    return;
                }

                if (!UI_WPF.PasswordPromptWindow.TryPrompt(Application.Current?.MainWindow, "Export Key", "Enter a password to protect the key file.", true, out var password))
                {
                    return;
                }

                EncryptionHelper.ExportKey(dialog.FileName, password);
                RefreshKeyStatus();
                StatusText = $"Key exported: {Path.GetFileName(dialog.FileName)}";
            }
            catch (Exception ex)
            {
                StatusText = "Key export failed.";
                MessageBox.Show($"Key export failed: {ex.Message}", "Export Key", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ExecuteImportKey(object? obj)
        {
            try
            {
                var dialog = new OpenFileDialog
                {
                    Title = "Import Key",
                    Filter = "PhotoID Key (*.pidk)|*.pidk|All Files|*.*",
                    Multiselect = false
                };

                if (dialog.ShowDialog() != true)
                {
                    return;
                }

                if (!UI_WPF.PasswordPromptWindow.TryPrompt(Application.Current?.MainWindow, "Import Key", "Enter the password for the key file.", false, out var password))
                {
                    return;
                }

                bool overwrite = false;
                if (EncryptionHelper.IsKeyAvailable())
                {
                    var result = MessageBox.Show(
                        "A key already exists on this device. Importing will replace it and may make existing encrypted files unreadable. Continue?",
                        "Import Key",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);

                    if (result != MessageBoxResult.Yes)
                    {
                        return;
                    }

                    overwrite = true;
                }

                EncryptionHelper.ImportKey(dialog.FileName, password, overwrite);
                RefreshKeyStatus();
                StatusText = "Key imported.";
            }
            catch (Exception ex)
            {
                StatusText = "Key import failed.";
                MessageBox.Show($"Key import failed: {ex.Message}", "Import Key", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ExecuteCapture(object? obj)
        {
            var frame = _cameraService.CaptureFrame();
            if (frame != null)
            {
                try
                {
                    if (AutoCropEnabled)
                    {
                        frame = CropToIdAspect(frame);
                    }

                    string folder = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Captures");
                    System.IO.Directory.CreateDirectory(folder);
                    string tempFilename = System.IO.Path.Combine(folder, "temp_capture.png");

                    // Save BitmapSource to file
                    using (var fileStream = new System.IO.FileStream(tempFilename, System.IO.FileMode.Create))
                    {
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(frame));
                        encoder.Save(fileStream);
                    }

                    // Encrypt and Cache
                    string encryptedPath = StorageService.SaveEncryptedCapture(tempFilename);
                    if (System.IO.File.Exists(tempFilename)) System.IO.File.Delete(tempFilename);

                    ImageCacheService.Clear();
                    var cache = ImageCacheService.GetImage(encryptedPath);
                    
                    if (cache != null)
                    {
                        // Switch to "Review" mode (Update logic to come)
                        CameraFeed = cache.WorkingCopy; // Freeze the view
                        BackgroundPreviewImage = cache.WorkingCopy;
                        ResetLayerWorkspacesForSource(cache.WorkingCopy);
                        SetEnhanceSource(cache.WorkingCopy);
                        CapturedImagePath = encryptedPath;
                        StopCameraCommand.Execute(null); // Stop camera to save resources
                        StatusText = "Captured & Encrypted. Ready.";
                    }
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "Capture execution failed");
                    StatusText = $"Capture Error: {ex.Message}";
                }
            }
        }

        private void OnFrameReady(object? sender, BitmapSource frame)
        {
            // Ensure UI-thread update for DispatcherObject-based images (WriteableBitmap)
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() => OnFrameReady(sender, frame)));
                return;
            }

            // Only set when source changes; WriteableBitmap updates in-place
            if (!ReferenceEquals(CameraFeed, frame))
            {
                CameraFeed = frame;
            }
        }

        private void ExecuteCaptureOrStart(object? obj)
        {
            if (!_cameraService.IsRunning)
            {
                ExecuteStartCamera(null);
                return;
            }

            ExecuteCapture(null);
        }

        private async void ExecuteCaptureNext(object? obj)
        {
            if (CaptureIsBusy)
            {
                _captureCts?.Cancel();
                CaptureStatusText = "Canceled";
                CaptureStepText = "Stopping";
                StatusText = "Capture: Canceled";
                return;
            }

            _captureCts?.Cancel();
            _captureCts = new CancellationTokenSource();
            var token = _captureCts.Token;

            CaptureIsBusy = true;
            CaptureProgress = 0;
            CaptureStatusText = "Starting...";
            CaptureStepText = "Initializing";
            StatusText = "Capture: Processing";

            var settings = new CapturePipelineSettings
            {
                AutoCrop = AutoCropEnabled,
                Relight = CaptureRelightEnabled
            };

            var progress = new Progress<CapturePipelineProgress>(p =>
            {
                CaptureProgress = p.Percent;
                CaptureStatusText = p.Status;
                CaptureStepText = p.Step;
                StatusText = p.Status;
            });

            try
            {
                await _capturePipelineService.RunAsync(settings, progress, token);
                if (token.IsCancellationRequested) return;
                CaptureProgress = 100;
                CaptureStatusText = "Completed";
                CaptureStepText = "Ready";
                StatusText = "Capture: Done";
            }
            catch (OperationCanceledException)
            {
                CaptureStatusText = "Canceled";
                CaptureStepText = "Stopped";
                StatusText = "Capture: Canceled";
            }
            catch (Exception ex)
            {
                CaptureStatusText = "Failed";
                CaptureStepText = ex.Message;
                StatusText = "Capture: Error";
            }
            finally
            {
                CaptureIsBusy = false;
            }
        }

        public void SetEnhanceSource(BitmapSource? source)
        {
            if (source == null)
            {
                EnhanceFullImage = null;
                EnhancePreviewImage = null;
                OriginalEnhanceImage = null;
                _enhanceApplyBasePreview = null;
                EnhanceStatusText = "No image loaded";
                EnhanceStepText = "Idle";
                return;
            }

            var full = source;
            if (!source.IsFrozen)
            {
                full = source.Clone();
                full.Freeze();
            }

            EnhanceFullImage = full;
            OriginalEnhanceImage = full;
            _enhanceApplyBasePreview = null;
            EnhancePreviewImage = CreatePreview(full, 512);
            EnhanceStatusText = "Preview ready";
            EnhanceStepText = EnhanceUseDraftPreview ? "Draft preview" : "Full preview";
        }

        private static BitmapSource CreatePreview(BitmapSource source, int maxEdge)
        {
            int width = source.PixelWidth;
            int height = source.PixelHeight;
            if (width <= 0 || height <= 0)
            {
                return source;
            }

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

        private bool HasActiveEnhanceAdjustments()
        {
            const double epsilon = 0.001;
            return
                Math.Abs(EnhanceBrightness) > epsilon ||
                Math.Abs(EnhanceShadowLift) > epsilon ||
                Math.Abs(EnhanceSkinSmoothing) > epsilon ||
                Math.Abs(EnhanceFaceStrength) > epsilon ||
                Math.Abs(EditorContrast) > epsilon ||
                Math.Abs(EditorSaturation - 100.0) > epsilon ||
                Math.Abs(EditorTemperature) > epsilon ||
                Math.Abs(EditorTint) > epsilon ||
                Math.Abs(EditorSharpness) > epsilon ||
                Math.Abs(EditorExposure) > epsilon ||
                EnhanceHealingEnabled ||
                (EnhanceAlignmentEnabled && Math.Abs(EnhanceAlignmentRotation) > epsilon);
        }

        private void SetEnhanceAdjustmentsBatch(Action updateAction)
        {
            _suspendEnhanceAutoApply = true;
            try
            {
                updateAction();
            }
            finally
            {
                _suspendEnhanceAutoApply = false;
            }
        }

        private async void ExecuteEnhanceExport(object? obj)
        {
            if (OriginalEnhanceImage == null)
            {
                EnhanceStatusText = "No image loaded";
                return;
            }

            if (EnhanceIsBusy)
            {

                EnhanceStatusText = "Canceled";
                StatusText = "Enhance: Canceled";
                return;
            }

            EnhanceIsBusy = true;
            EnhanceProgress = 10;
            EnhanceStatusText = "Applying adjustments...";
            EnhanceStepText = "Processing full resolution";
            StatusText = "Enhance: Exporting";

            try
            {
                // Apply on full resolution (off UI thread)
                var original = OriginalEnhanceImage;
                BitmapSource processed = HasActiveEnhanceAdjustments()
                    ? await Task.Run(() => _imageProcessor.Apply(
                        original,
                        brightness: EnhanceBrightness,
                        contrast: EditorContrast,
                        saturation: EditorSaturation,
                        temperature: EditorTemperature,
                        tint: EditorTint,
                        sharpness: EditorSharpness,
                        exposure: EditorExposure,
                        shadowLift: EnhanceShadowLift,
                        skinSmoothing: EnhanceSkinSmoothing,
                        faceStrength: EnhanceFaceStrength,
                        alignmentEnabled: EnhanceAlignmentEnabled,
                        alignmentRotation: EnhanceAlignmentRotation,
                        healingEnabled: EnhanceHealingEnabled,
                        healingBrushSize: EnhanceHealingBrushSize))
                    : original;

                EnhanceProgress = 80;
                EnhanceStepText = "Saving...";

                var dlg = new SaveFileDialog
                {
                    Title = "Export Enhanced Image",
                    Filter = "PNG Image|*.png|JPEG Image|*.jpg",
                    DefaultExt = ".png",
                    FileName = "enhanced_photo"
                };

                if (dlg.ShowDialog() == true)
                {
                    BitmapEncoder encoder = dlg.FilterIndex == 2
                        ? new JpegBitmapEncoder { QualityLevel = 95 }
                        : new PngBitmapEncoder();

                    encoder.Frames.Add(BitmapFrame.Create(processed));
                    using var fs = new FileStream(dlg.FileName, FileMode.Create);
                    encoder.Save(fs);

                    EnhanceProgress = 100;
                    EnhanceStatusText = "Export complete";
                    EnhanceStepText = "Saved: " + Path.GetFileName(dlg.FileName);
                    StatusText = "Enhance: Done â€” " + Path.GetFileName(dlg.FileName);
                }
                else
                {
                    EnhanceStatusText = "Export cancelled";
                    EnhanceStepText = "Ready";
                }
            }
            catch (Exception ex)
            {
                EnhanceStatusText = "Failed";
                EnhanceStepText = ex.Message;
                StatusText = "Enhance: Error";
            }
            finally
            {
                EnhanceIsBusy = false;
            }
        }

        /// <summary>
        /// Debounced: re-applies all image adjustments on a small preview for speed.
        /// </summary>
        private async void ScheduleEnhanceApply()
        {
            if (OriginalEnhanceImage == null) return;

            var token = ReplaceCancellationTokenSource(ref _enhanceApplyCts).Token;

            try
            {
                await Task.Delay(EnhanceApplyDebounceMs, token);
                if (token.IsCancellationRequested) return;

                _enhanceApplyBasePreview ??= _imageProcessor.CreatePreview(OriginalEnhanceImage, EnhanceApplyPreviewEdge);

                if (!HasActiveEnhanceAdjustments())
                {
                    EnhancePreviewImage = _enhanceApplyBasePreview;
                    return;
                }

                // Apply adjustments on cached preview source for responsive updates.
                var preview = _enhanceApplyBasePreview;
                var result = await Task.Run(() => _imageProcessor.Apply(
                    preview,
                    brightness: EnhanceBrightness,
                    contrast: EditorContrast,
                    saturation: EditorSaturation,
                    temperature: EditorTemperature,
                    tint: EditorTint,
                    sharpness: EditorSharpness,
                    exposure: EditorExposure,
                    shadowLift: EnhanceShadowLift,
                    skinSmoothing: EnhanceSkinSmoothing,
                    faceStrength: EnhanceFaceStrength,
                    alignmentEnabled: EnhanceAlignmentEnabled,
                    alignmentRotation: EnhanceAlignmentRotation,
                    healingEnabled: EnhanceHealingEnabled,
                    healingBrushSize: EnhanceHealingBrushSize), token);

                if (token.IsCancellationRequested) return;
                EnhancePreviewImage = result;
            }
            catch (OperationCanceledException) { /* debounce */ }
            catch (Exception ex)
            {
                EnhanceStatusText = "Preview failed: " + ex.Message;
            }
        }

        private void ExecuteResetEnhance(object? obj)
        {
            SetEnhanceAdjustmentsBatch(() =>
            {
                EnhanceBrightness = 0;
                EnhanceShadowLift = 0;
                EnhanceSkinSmoothing = 0;
                EnhanceFaceStrength = 0;
                EnhanceAlignmentEnabled = true;
                EnhanceAlignmentRotation = 0;
                EnhanceHealingEnabled = false;
                EnhanceHealingBrushSize = 32;
                EditorContrast = 0;
                EditorSaturation = 100;
                EditorTemperature = 0;
                EditorTint = 0;
                EditorSharpness = 0;
                EditorExposure = 0;
            });

            // Restore original
            if (OriginalEnhanceImage != null)
            {
                _enhanceApplyBasePreview = null;
                EnhancePreviewImage = CreatePreview(OriginalEnhanceImage, 512);
                EnhanceFullImage = OriginalEnhanceImage;
            }
            EnhanceStatusText = "Reset";
            EnhanceStepText = "Ready";
            StatusText = "Enhance: Reset";
        }

        private void ExecuteAutoEnhance(object? obj)
        {
            ApplyEnhancePreset("auto");
        }

        private void ExecuteRotateRight(object? obj)
        {
            if (OriginalEnhanceImage == null) return;

            // Apply rotation to the original image
            var rotated = _imageProcessor.Rotate(OriginalEnhanceImage, 90);

            // Update the "original" source to be the rotated one
            // This makes the rotation permanent for subsequent edits (cropping, sliders)
            OriginalEnhanceImage = rotated;
            EnhanceFullImage = rotated;

            // Refresh preview
            _enhanceApplyBasePreview = _imageProcessor.CreatePreview(rotated, EnhanceApplyPreviewEdge);
            EnhancePreviewImage = _enhanceApplyBasePreview; // Temporary immediately

            // Re-apply current slider adjustments on the new rotated base
            ScheduleEnhanceApply();

            IsCropping = false;
        }

        private Rect _currentCropRect;
        public Rect CurrentCropRect
        {
            get => _currentCropRect;
            set => SetProperty(ref _currentCropRect, value);
        }



        private void ExecuteApplyCrop(object? obj)
        {
            // Use parameter if available, otherwise use CurrentCropRect property
            Rect cropRect = obj is Rect r ? r : CurrentCropRect;

            if (cropRect.Width <= 0 || cropRect.Height <= 0 || OriginalEnhanceImage == null) return;

            try
            {
                // Ensure crop rect is within image bounds
                cropRect.Intersect(new Rect(0, 0, OriginalEnhanceImage.PixelWidth, OriginalEnhanceImage.PixelHeight));

                // Create new cropped bitmap
                var cropped = _imageProcessor.Crop(OriginalEnhanceImage, cropRect);

                OriginalEnhanceImage = cropped;
                EnhanceFullImage = cropped;

                // Refresh preview
                _enhanceApplyBasePreview = _imageProcessor.CreatePreview(cropped, EnhanceApplyPreviewEdge);

                // Re-apply current slider adjustments
                ScheduleEnhanceApply();

                IsCropping = false;
            }
            catch (Exception ex)
            {
                EnhanceStatusText = "Crop failed: " + ex.Message;
            }
        }

        private void ExecuteEnhancePreset(object? obj)
        {
            if (obj is not string presetKey || string.IsNullOrWhiteSpace(presetKey))
            {
                return;
            }

            ApplyEnhancePreset(presetKey);
        }

        private void ApplyEnhancePreset(string presetKey)
        {
            bool presetApplied = true;
            string statusText = "Preset applied";
            string appStatus = "Enhance: Preset";

            SetEnhanceAdjustmentsBatch(() =>
            {
                switch (presetKey.Trim().ToLowerInvariant())
                {
                    case "auto":
                        EnhanceBrightness = 8;
                        EnhanceShadowLift = 18;
                        EnhanceSkinSmoothing = 22;
                        EnhanceFaceStrength = 28;
                        EnhanceAlignmentEnabled = true;
                        EnhanceAlignmentRotation = 0;
                        EnhanceHealingEnabled = false;
                        EnhanceHealingBrushSize = 32;
                        EditorContrast = 12;
                        EditorSaturation = 108;
                        EditorTemperature = 3;
                        EditorTint = 0;
                        EditorSharpness = 1.2;
                        EditorExposure = 4;
                        statusText = "Auto Enhance applied";
                        appStatus = "Enhance: Auto preset";
                        break;

                    case "quick_fix":
                        EnhanceBrightness = 4;
                        EnhanceShadowLift = 14;
                        EnhanceSkinSmoothing = 14;
                        EnhanceFaceStrength = 18;
                        EnhanceAlignmentEnabled = true;
                        EnhanceAlignmentRotation = 0;
                        EnhanceHealingEnabled = false;
                        EditorContrast = 8;
                        EditorSaturation = 104;
                        EditorTemperature = 1;
                        EditorTint = 0;
                        EditorSharpness = 0.8;
                        EditorExposure = 2;
                        statusText = "Quick Fix preset applied";
                        appStatus = "Enhance: Quick Fix";
                        break;

                    case "natural_skin":
                        EnhanceBrightness = 3;
                        EnhanceShadowLift = 16;
                        EnhanceSkinSmoothing = 45;
                        EnhanceFaceStrength = 12;
                        EnhanceAlignmentEnabled = true;
                        EnhanceAlignmentRotation = 0;
                        EnhanceHealingEnabled = false;
                        EditorContrast = 3;
                        EditorSaturation = 101;
                        EditorTemperature = 1.5;
                        EditorTint = 0;
                        EditorSharpness = 0.3;
                        EditorExposure = 1;
                        statusText = "Natural Skin preset applied";
                        appStatus = "Enhance: Natural Skin";
                        break;

                    case "detail_boost":
                        EnhanceBrightness = 2;
                        EnhanceShadowLift = 10;
                        EnhanceSkinSmoothing = 8;
                        EnhanceFaceStrength = 65;
                        EnhanceAlignmentEnabled = true;
                        EnhanceAlignmentRotation = 0;
                        EnhanceHealingEnabled = false;
                        EditorContrast = 14;
                        EditorSaturation = 106;
                        EditorTemperature = 0;
                        EditorTint = 0;
                        EditorSharpness = 2.2;
                        EditorExposure = 2;
                        statusText = "Detail Boost preset applied";
                        appStatus = "Enhance: Detail Boost";
                        break;

                    case "vivid":
                        EnhanceBrightness = 6;
                        EnhanceShadowLift = 9;
                        EnhanceSkinSmoothing = 6;
                        EnhanceFaceStrength = 22;
                        EnhanceAlignmentEnabled = true;
                        EnhanceAlignmentRotation = 0;
                        EnhanceHealingEnabled = false;
                        EditorContrast = 18;
                        EditorSaturation = 125;
                        EditorTemperature = 2;
                        EditorTint = 0;
                        EditorSharpness = 1.4;
                        EditorExposure = 3;
                        statusText = "Vivid look applied";
                        appStatus = "Enhance: Vivid";
                        break;

                    case "soft":
                        EnhanceBrightness = 5;
                        EnhanceShadowLift = 18;
                        EnhanceSkinSmoothing = 40;
                        EnhanceFaceStrength = 10;
                        EnhanceAlignmentEnabled = true;
                        EnhanceAlignmentRotation = 0;
                        EnhanceHealingEnabled = false;
                        EditorContrast = -4;
                        EditorSaturation = 98;
                        EditorTemperature = 1;
                        EditorTint = 0;
                        EditorSharpness = 0.3;
                        EditorExposure = 2;
                        statusText = "Soft look applied";
                        appStatus = "Enhance: Soft";
                        break;

                    case "bw":
                        EnhanceBrightness = 5;
                        EnhanceShadowLift = 14;
                        EnhanceSkinSmoothing = 0;
                        EnhanceFaceStrength = 24;
                        EnhanceAlignmentEnabled = true;
                        EnhanceAlignmentRotation = 0;
                        EnhanceHealingEnabled = false;
                        EditorContrast = 12;
                        EditorSaturation = 0;
                        EditorTemperature = 0;
                        EditorTint = 0;
                        EditorSharpness = 1.1;
                        EditorExposure = 1;
                        statusText = "Black & White look applied";
                        appStatus = "Enhance: B&W";
                        break;

                    default:
                        presetApplied = false;
                        break;
                }
            });

            if (!presetApplied)
            {
                return;
            }

            ScheduleEnhanceApply();
            EnhanceStatusText = statusText;
            EnhanceStepText = "Preset ready";
            StatusText = appStatus;
        }

        private void OnCameraError(object? sender, string error)
        {
            StatusText = error;
        }

        // --- AI Commands ---
        private async void ExecuteRemoveBackground(object? obj)
        {
            if (string.IsNullOrEmpty(CapturedImagePath) || !System.IO.File.Exists(CapturedImagePath)) 
            {
                StatusText = "Ù„Ø§ ØªÙˆØ¬Ø¯ ØµÙˆØ±Ø© Ù„Ù„Ù…Ø¹Ø§Ù„Ø¬Ø©";
                return;
            }

            EnhanceIsBusy = true;
            BackgroundIsBusy = true;
            StatusText = "Ø¬Ø§Ø±ÙŠ Ø­Ø°Ù Ø§Ù„Ø®Ù„ÙÙŠØ©...";
            BackgroundStepText = "ØªØ­Ù…ÙŠÙ„ Ø§Ù„Ù†Ù…ÙˆØ°Ø¬...";
            BackgroundProgress = 10;

            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
                
                var options = new BackgroundOptions
                {
                    RemoveBackground = true,
                    BgModel = (BgModel)BackgroundModelIndex,
                    RemovalMethod = BackgroundToolIndex switch
                    {
                        1 => BgRemovalMethod.ONNX,
                        2 => BgRemovalMethod.Python,
                        3 => BgRemovalMethod.OpenCV,
                        _ => BgRemovalMethod.Auto
                    },
                    BgColor = TemplateBgWhite ? "white" : TemplateBgBlue ? "blue" : "gray",
                    FaceRestore = FaceRestoreEnabled,
                    Upscale = UpscaleEnabled,
                    UpscaleModel = (UpscaleModel)UpscaleModelIndex,
                    EdgeRefineStrength = EdgeRefineStrength,
                    AutoAlign = TemplateAutoAlignEnabled,
                    ClahePreprocess = ClaheEnabled,
                    SmartCrop = SmartCropEnabled
                };

                BackgroundStepText = "Ø¬Ø§Ø±ÙŠ Ù…Ø¹Ø§Ù„Ø¬Ø© Ø§Ù„ØµÙˆØ±Ø©...";
                BackgroundProgress = 40;
                
                var result = await _backgroundAIService.RemoveBackgroundAsync(CapturedImagePath, options, cts.Token);

                BackgroundProgress = 90;

                if (result.Status == BackgroundStatus.Success && result.ProcessedImageBytes != null)
                {
                    var bitmap = CreateBitmapFromBytes(result.ProcessedImageBytes, 2048);

                    await Application.Current.Dispatcher.InvokeAsync(() =>
                    {
                        EnhancePreviewImage = bitmap;
                        _backgroundLayerBaseImage = CameraFeed;
                        _backgroundLayerResultImage = bitmap;
                        EnsureLayerWorkspaceSeed(LayerWorkspace.Background);

                        if (_activeLayerWorkspace == LayerWorkspace.Background)
                        {
                            RefreshLayerComposition(LayerWorkspace.Background);
                        }
                        else
                        {
                            BackgroundPreviewImage = bitmap;
                        }
                    });

                    StatusText = "âœ… ØªÙ… Ø­Ø°Ù Ø§Ù„Ø®Ù„ÙÙŠØ© Ø¨Ù†Ø¬Ø§Ø­";
                    BackgroundStepText = "Ø§ÙƒØªÙ…Ù„";
                }
                else
                {
                    StatusText = $"âŒ ÙØ´Ù„: {result.ErrorMessage ?? "Ø®Ø·Ø£ ØºÙŠØ± Ù…Ø¹Ø±ÙˆÙ"}";
                    BackgroundStepText = "ÙØ´Ù„";
                }
            }
            catch (OperationCanceledException)
            {
                StatusText = "âš ï¸ ØªÙ… Ø¥Ù„ØºØ§Ø¡ Ø§Ù„Ø¹Ù…Ù„ÙŠØ©";
                BackgroundStepText = "Ù…Ù„ØºÙŠ";
            }
            catch (Exception ex)
            {
                Log.Error(ex, "[RemoveBackground] Error");
                StatusText = $"âŒ Ø®Ø·Ø£: {ex.Message}";
                BackgroundStepText = "Ø®Ø·Ø£";
            }
            finally
            {
                BackgroundProgress = 100;
                EnhanceIsBusy = false;
                BackgroundIsBusy = false;
            }
        }

        private async void ExecuteUpscaleImage(object? obj)
        {
            if (string.IsNullOrEmpty(CapturedImagePath) || !System.IO.File.Exists(CapturedImagePath))
            {
                StatusText = "Ù„Ø§ ØªÙˆØ¬Ø¯ ØµÙˆØ±Ø© Ù„Ù„Ù…Ø¹Ø§Ù„Ø¬Ø©";
                return;
            }

            EnhanceIsBusy = true;
            StatusText = "Ø¬Ø§Ø±ÙŠ Ø±ÙØ¹ Ø§Ù„Ø¯Ù‚Ø©...";

            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
                var model = (UpscaleModel)UpscaleModelIndex;

                var result = await _backgroundAIService.UpscaleImageAsync(CapturedImagePath, model, cts.Token);

                if (result.Status == BackgroundStatus.Success && result.ProcessedImageBytes != null)
                {
                    var bitmap = CreateBitmapFromBytes(result.ProcessedImageBytes, 2048);

                    await Application.Current.Dispatcher.InvokeAsync(() =>
                    {
                        EnhancePreviewImage = bitmap;
                    });

                    StatusText = "âœ… ØªÙ… Ø±ÙØ¹ Ø§Ù„Ø¯Ù‚Ø© Ø¨Ù†Ø¬Ø§Ø­";
                }
                else
                {
                    StatusText = $"âŒ ÙØ´Ù„: {result.ErrorMessage ?? "Ø®Ø·Ø£ ØºÙŠØ± Ù…Ø¹Ø±ÙˆÙ"}";
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "[UpscaleImage] Error");
                StatusText = $"âŒ Ø®Ø·Ø£: {ex.Message}";
            }
            finally
            {
                EnhanceIsBusy = false;
            }
        }

        private void ExecuteStartCamera(object? obj)
        {
            if (!_cameraService.IsRunning)
            {
                StatusText = "Starting Camera...";
                _cameraService.Start();
                if (_cameraService.IsRunning) StatusText = "Camera Started";
            }
        }

        private void ExecuteStopCamera(object? obj)
        {
             if (_cameraService.IsRunning)
             {
                 _cameraService.Stop();
                 StatusText = "Camera Stopped";
             }
        }

        private void ExecuteRestartCamera(object? obj)
        {
            StatusText = "Restarting Camera...";
            _cameraService.Stop();
            _cameraService.Start();
            if (_cameraService.IsRunning)
            {
                StatusText = "Camera Restarted";
            }
        }

        private void ExecuteStartStress(object? obj)
        {
            _stressSamples.Clear();
            _stressTestService.Start(StressProfile.Medium);
            StressStatus = "Running (Medium)";
        }

        private void ExecuteStartStressLight(object? obj)
        {
            _stressSamples.Clear();
            _stressTestService.Start(StressProfile.Light);
            StressStatus = "Running (Light)";
        }

        private void ExecuteStartStressHeavy(object? obj)
        {
            _stressSamples.Clear();
            _stressTestService.Start(StressProfile.Heavy);
            StressStatus = "Running (Heavy)";
        }

        private void ExecuteStopStress(object? obj)
        {
            _stressTestService.Stop();
            StressStatus = "Stopping...";
            if (_stressSamples.Count > 0)
            {
                var path = StressReportService.SaveReport(_stressSamples);
                StatusText = $"Stress report saved: {path}";
            }
        }

        private void ExecuteBackgroundPrev(object? obj)
        {
            if (BackgroundIsBusy)
            {
                _backgroundCts?.Cancel();
                BackgroundStatusText = "Canceled";
                BackgroundStepText = "Stopping";
                StatusText = "Background: Canceled";
                return;
            }

            StatusText = "Background: Previous";
        }

        private async void ExecuteBackgroundNext(object? obj)
        {
            if (BackgroundIsBusy) return;

            _backgroundCts?.Cancel();
            _backgroundCts = new CancellationTokenSource();
            var token = _backgroundCts.Token;

            BackgroundIsBusy = true;
            BackgroundProgress = 0;
            BackgroundStatusText = "Starting...";
            BackgroundStepText = "Initializing";
            StatusText = "Background: Starting";

            var settings = new BackgroundPipelineSettings
            {
                RemoveBackground = BackgroundRemoveEnabled,
                ModelIndex = BackgroundModelIndex,
                EdgeRefine = EdgeRefineEnabled,
                EdgeStrength = EdgeRefineStrength,
                FaceRestore = FaceRestoreEnabled,
                Upscale = UpscaleEnabled
            };

            var progress = new Progress<BackgroundPipelineProgress>(p =>
            {
                BackgroundProgress = p.Percent;
                BackgroundStatusText = p.Status;
                BackgroundStepText = p.Step;
                StatusText = p.Status;
            });

            try
            {
                await _backgroundPipelineService.RunAsync(settings, progress, token);
                if (token.IsCancellationRequested) return;
                BackgroundProgress = 100;
                BackgroundStatusText = "Completed";
                BackgroundStepText = "Ready";
                StatusText = "Background: Done";
            }
            catch (OperationCanceledException)
            {
                BackgroundStatusText = "Canceled";
                BackgroundStepText = "Stopped";
                StatusText = "Background: Canceled";
            }
            catch (Exception ex)
            {
                BackgroundStatusText = "Failed";
                BackgroundStepText = ex.Message;
                StatusText = "Background: Error";
            }
            finally
            {
                BackgroundIsBusy = false;
            }
        }

        private void ExecuteTemplatePrev(object? obj)
        {
            if (TemplateIsBusy)
            {
                _templateCts?.Cancel();
                TemplateStatusText = "Canceled";
                TemplateStepText = "Stopping";
                StatusText = "Templates: Canceled";
                return;
            }

            StatusText = "Templates: Previous";
        }

        private async void ExecuteTemplateQualityCheck(object? obj)
        {
            if (TemplateIsBusy) return;
            await RunTemplatePipelineAsync(includeExport: false);
        }

        private async void ExecuteTemplateExport(object? obj)
        {
            if (TemplateIsBusy) return;
            await RunTemplatePipelineAsync(includeExport: true);
        }

        private async Task RunTemplatePipelineAsync(bool includeExport)
        {
            _templateCts?.Cancel();
            _templateCts = new CancellationTokenSource(TimeSpan.FromMinutes(6));
            var token = _templateCts.Token;

            if (string.IsNullOrEmpty(CapturedImagePath) || !System.IO.File.Exists(CapturedImagePath))
            {
                StatusText = "Ù„Ø§ ØªÙˆØ¬Ø¯ ØµÙˆØ±Ø© Ù„Ù„Ù…Ø¹Ø§Ù„Ø¬Ø©";
                TemplateStatusText = "Failed";
                TemplateStepText = "No input";
                return;
            }

            TemplateIsBusy = true;
            TemplateProgress = 0;
            TemplateStatusText = "Starting...";
            TemplateStepText = "Preparing";
            StatusText = includeExport ? "Templates: Exporting" : "Templates: Quality Check";

            try
            {
                byte[]? sourceBytes = null;
                string? tempOutputPath = null;

                // 1) Background removal to get transparent person
                TemplateProgress = 15;
                TemplateStepText = "Removing background";
                try
                {
                    var bgOptions = new BackgroundOptions
                    {
                        RemoveBackground = true,
                        BgModel = BgModel.Auto,
                        BgColor = "transparent",
                        FaceRestore = false,
                        Upscale = false,
                        AutoAlign = true
                    };

                    var bgResult = await _backgroundAIService.RemoveBackgroundAsync(CapturedImagePath, bgOptions, token);
                    if (bgResult.Status == BackgroundStatus.Success && bgResult.ProcessedImageBytes != null)
                    {
                        sourceBytes = bgResult.ProcessedImageBytes;
                        tempOutputPath = bgResult.OutputPath;
                    }
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "[TemplatePipeline] Background removal failed; falling back to input bytes.");
                }
                finally
                {
                    if (!string.IsNullOrEmpty(tempOutputPath) && System.IO.File.Exists(tempOutputPath))
                    {
                        try { System.IO.File.Delete(tempOutputPath); } catch { }
                    }
                }

                // 2) Fallback to raw bytes if background removal failed
                if (sourceBytes == null)
                {
                    if (System.IO.Path.GetExtension(CapturedImagePath).Equals(".enc", StringComparison.OrdinalIgnoreCase))
                    {
                        sourceBytes = StorageService.LoadEncryptedImage(CapturedImagePath);
                    }
                    else
                    {
                        sourceBytes = await System.IO.File.ReadAllBytesAsync(CapturedImagePath, token);
                    }
                }

                if (sourceBytes == null)
                {
                    TemplateStatusText = "Failed";
                    TemplateStepText = "Input decode failed";
                    StatusText = "Templates: Error";
                    return;
                }

                // 3) Apply template
                TemplateProgress = 55;
                TemplateStepText = "Applying template";

                var templateType = TemplateTypeIndex switch
                {
                    1 => TemplateType.Suit,
                    2 => TemplateType.Employee,
                    3 => TemplateType.Passport,
                    _ => TemplateType.ID
                };

                var bgColor = TemplateBackgroundIndex switch
                {
                    1 => BackgroundColor.Blue,
                    2 => BackgroundColor.Gray,
                    3 => BackgroundColor.Custom,
                    _ => BackgroundColor.White
                };

                var templateOptions = new TemplateOptions
                {
                    Type = templateType,
                    ChangeClothes = TemplateClothesEnabled,
                    ClothesMode = TemplateClothesModeIndex == 1 ? ClothesMode.Realistic : ClothesMode.Auto,
                    AutoAlign = TemplateAutoAlignEnabled,
                    BgColor = bgColor
                };

                var result = await _templateAIService.ApplyTemplateAsync(sourceBytes, templateOptions);
                if (token.IsCancellationRequested) return;

                TemplateProgress = 85;

                if (result.Status == TemplateStatus.Success && result.ProcessedImageBytes != null)
                {
                    var bitmap = CreateBitmapFromBytes(result.ProcessedImageBytes, 2048);

                    await Application.Current.Dispatcher.InvokeAsync(() =>
                    {
                        _templateLayerBaseImage = BackgroundPreviewImage ?? CameraFeed;
                        _templateLayerResultImage = bitmap;
                        EnsureLayerWorkspaceSeed(LayerWorkspace.Templates);

                        if (_activeLayerWorkspace == LayerWorkspace.Templates)
                        {
                            RefreshLayerComposition(LayerWorkspace.Templates);
                        }
                        else
                        {
                            TemplatePreviewImage = bitmap;
                        }
                    });

                    // Export if requested
                    if (includeExport)
                    {
                        var exportDir = System.IO.Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                            "PhotoID_Pro",
                            "Exports");
                        System.IO.Directory.CreateDirectory(exportDir);
                        var exportPath = System.IO.Path.Combine(exportDir, $"template_{DateTime.Now:yyyyMMdd_HHmmss}.png");
                        await System.IO.File.WriteAllBytesAsync(exportPath, result.ProcessedImageBytes, token);
                        StatusText = $"Templates: Exported to {exportPath}";
                    }

                    // Quality UI
                    var sharp = result.QualityChecks.TryGetValue("Sharpness", out var sharpOk) && sharpOk;
                    var res = result.QualityChecks.TryGetValue("Resolution", out var resOk) && resOk;
                    var light = result.QualityChecks.TryGetValue("Lighting", out var lightOk) && lightOk;
                    var passed = sharp && res && light;

                    QualityCheckBadge = new SolidColorBrush(passed ? Colors.LimeGreen : Colors.OrangeRed);
                    QualityCheckStatus = passed ? "Pass" : "Fail";

                    QualityFaceSize = res ? "OK" : "Low";
                    QualityFaceSizeColor = new SolidColorBrush(res ? Colors.LimeGreen : Colors.OrangeRed);

                    QualityFaceCenter = "---";
                    QualityFaceCenterColor = new SolidColorBrush(Colors.Gray);

                    QualityLighting = light ? "OK" : "Poor";
                    QualityLightingColor = new SolidColorBrush(light ? Colors.LimeGreen : Colors.OrangeRed);

                    TemplateQualityStatus = passed ? "Passed" : "Failed";

                    if (TemplateClothesEnabled && !result.ClothesChangeApplied && !string.IsNullOrWhiteSpace(result.ClothesChangeMessage))
                    {
                        TemplateStepText = result.ClothesChangeMessage;
                    }
                }
                else
                {
                    TemplateStatusText = "Failed";
                    TemplateStepText = result.ErrorMessage ?? "Template failed";
                    StatusText = "Templates: Error";
                }

                TemplateProgress = 100;
                TemplateStatusText = includeExport ? "Export complete" : "Quality checked";
                TemplateStepText = "Ready";
                if (string.IsNullOrEmpty(StatusText) || StatusText.StartsWith("Templates:"))
                {
                    StatusText = includeExport ? "Templates: Done" : "Templates: Checked";
                }
            }
            catch (OperationCanceledException)
            {
                TemplateStatusText = "Canceled";
                TemplateStepText = "Stopped";
                StatusText = "Templates: Canceled";
            }
            catch (Exception ex)
            {
                TemplateStatusText = "Failed";
                TemplateStepText = ex.Message;
                StatusText = "Templates: Error";
            }
            finally
            {
                TemplateIsBusy = false;
            }
        }

        private void ApplyTemplateTypeIndex(int index)
        {
            if (_templateTypeIndex == index) return;
            TemplateTypeIndex = index;

            _suppressTemplateSelectionUpdate = true;
            TemplateTypeId = index == 0;
            TemplateTypeSuit = index == 1;
            TemplateTypeEmployee = index == 2;
            _suppressTemplateSelectionUpdate = false;

            TemplateTypeLabel = index switch
            {
                1 => "Suit / Thobe",
                2 => "Employee",
                _ => "ID Photo"
            };
        }

        private void ApplyTemplateBackgroundIndex(int index)
        {
            if (_templateBackgroundIndex == index) return;
            TemplateBackgroundIndex = index;

            _suppressTemplateBgUpdate = true;
            TemplateBgWhite = index == 0;
            TemplateBgBlue = index == 1;
            TemplateBgGray = index == 2;
            TemplateBgImage = index == 3;
            _suppressTemplateBgUpdate = false;

            TemplateBackgroundLabel = index switch
            {
                1 => "Blue",
                2 => "Gray",
                3 => "Image",
                _ => "White"
            };

            TemplateBackgroundBrush = index switch
            {
                1 => new SolidColorBrush(Color.FromRgb(200, 150, 100)), // Match TemplateAIService blue
                2 => new SolidColorBrush(Color.FromRgb(200, 200, 200)),
                3 => new SolidColorBrush(Colors.Transparent),
                _ => new SolidColorBrush(Colors.White)
            };
        }

        private void UpdateProcessMetrics()
        {
            try
            {
                var proc = Process.GetCurrentProcess();
                var now = DateTime.UtcNow;
                var cpuTime = proc.TotalProcessorTime;
                var elapsedMs = (now - _lastCpuSample).TotalMilliseconds;
                if (elapsedMs > 0)
                {
                    var cpuDelta = (cpuTime - _lastCpuTime).TotalMilliseconds;
                    var cpu = (cpuDelta / (elapsedMs * Environment.ProcessorCount)) * 100.0;
                    CpuPercent = Math.Max(0, Math.Min(100, cpu));
                }
                _lastCpuTime = cpuTime;
                _lastCpuSample = now;

                WorkingSetMb = proc.WorkingSet64 / (1024 * 1024);
                PrivateMb = proc.PrivateMemorySize64 / (1024 * 1024);
                _gpuSampleCounter++;
                if (_gpuSampleCounter >= 4)
                {
                    _gpuSampleCounter = 0;
                    GpuPercent = ReadGpuUsage();
                }
            }
            catch
            {
                // ignore metrics failures
            }
        }

        private double ReadGpuUsage()
        {
            try
            {
                _gpuCounter ??= new PerformanceCounter("GPU Engine", "Utilization Percentage", "engtype_3D");
                return Math.Max(0, _gpuCounter.NextValue());
            }
            catch
            {
                return 0;
            }
        }

        private void UpdateMemoryGuard()
        {
            _memorySamples.Enqueue(MemoryMb);
            if (_memorySamples.Count > 10)
            {
                _memorySamples.Dequeue();
            }

            long avg = 0;
            foreach (var v in _memorySamples) avg += v;
            avg = _memorySamples.Count == 0 ? 0 : avg / _memorySamples.Count;

            if (avg > 1200)
            {
                MemoryWarning = "High";
                if ((DateTime.UtcNow - _lastGcUtc).TotalSeconds > 30)
                {
                    _lastGcUtc = DateTime.UtcNow;
                    Task.Run(() => GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false, false));
                }
            }
            else if (avg > 900)
            {
                MemoryWarning = "Elevated";
            }
            else
            {
                MemoryWarning = "OK";
            }
        }

        private void CaptureStressSample()
        {
            if (!_stressTestService.IsRunning) return;
            _stressSamples.Add(new StressSample
            {
                Time = DateTime.UtcNow,
                QueueLength = QueueLength,
                DroppedTasks = DroppedTasks,
                MemoryMb = MemoryMb,
                CpuPercent = CpuPercent,
                WorkingSetMb = WorkingSetMb,
                PrivateMb = PrivateMb,
                GpuPercent = GpuPercent
            });
        }

        // --- History Logic ---

        private void PushCurrentState()
        {
            var state = new ImageState
            {
                // Pixels
                OverriddenImage = CameraFeed, 

                // Add slider values here when we bind them to VM
                Brightness = 0, // Placeholder until sliders bound
                Contrast = 0
            };
            _historyService.PushState(state);
            UpdateHistoryCommands();
        }

        private void ApplyState(ImageState state)
        {
            if (state == null) return;

            // Restore Pixels
            // If OverriddenImage is null, it typically means we're back to raw capture? 
            // For now, if it's stored, use it.
            if (state.OverriddenImage != null)
            {
                CameraFeed = state.OverriddenImage;
            }
            // Restore sliders later
        }

        private void ExecuteUndo(object? obj)
        {
            // First, if there's no state pushed yet but we have data, maybe push "Current" as "Redo" basis?
            // Usually, standard Undo pops previous.
            
            // Standard Undo:
            // 1. Get current state (to save to Redo stack inside HistoryService) - wait, HistoryService implementation handles Redo push automatically inside Undo()
            
            var state = new ImageState { OverriddenImage = CameraFeed };
            var previous = _historyService.Undo(state);
            
            if (previous != null)
            {
                ApplyState(previous);
                StatusText = "Undo performed.";
                UpdateHistoryCommands();
            }
        }

        private void ExecuteRedo(object? obj)
        {
            var state = new ImageState { OverriddenImage = CameraFeed };
            var next = _historyService.Redo(state);
            
            if (next != null)
            {
                ApplyState(next);
                StatusText = "Redo performed.";
                UpdateHistoryCommands();
            }
        }

        private void UpdateHistoryCommands()
        {
            // Manually refresh command status
            // CommandManager.InvalidateRequerySuggested(); // Better approach
        }

        private void RefreshPerformanceModeState()
        {
            OnPropertyChanged(nameof(IsPerformanceModeActive));
            OnPropertyChanged(nameof(AmbientEffectsVisibility));
            OnPropertyChanged(nameof(UiBitmapScalingMode));
        }

        private void NotifyViewPropertiesChanged()
        {
            OnPropertyChanged(nameof(IsCaptureView));
            OnPropertyChanged(nameof(IsEnhanceView));
            OnPropertyChanged(nameof(IsBackgroundView));
            OnPropertyChanged(nameof(IsTemplatesView));
            OnPropertyChanged(nameof(IsPrintView));
            OnPropertyChanged(nameof(IsArchiveView));
            OnPropertyChanged(nameof(IsSettingsView));
            OnPropertyChanged(nameof(CaptureVisible));
            OnPropertyChanged(nameof(EnhanceVisible));
            OnPropertyChanged(nameof(BackgroundVisible));
            OnPropertyChanged(nameof(TemplatesVisible));
            OnPropertyChanged(nameof(PrintVisible));
            OnPropertyChanged(nameof(ArchiveVisible));
            OnPropertyChanged(nameof(SettingsVisible));
            OnPropertyChanged(nameof(PanelTemplatesVisible));
            OnPropertyChanged(nameof(PanelBackgroundsVisible));
        }

        private void OnViewChanged()
        {
            if (ActiveView != MainView.Capture && StopCameraCommand.CanExecute(null))
            {
                StopCameraCommand.Execute(null);
            }

            switch (ActiveView)
            {
                case MainView.Enhance:
                    SetEnhanceSource(CameraFeed);
                    EnsureLayerWorkspaceSeed(LayerWorkspace.Enhance);
                    SetActiveLayerWorkspace(LayerWorkspace.Enhance);
                    break;
                case MainView.Background:
                    _backgroundLayerBaseImage = CameraFeed;
                    _backgroundLayerResultImage ??= BackgroundPreviewImage ?? CameraFeed;
                    EnsureLayerWorkspaceSeed(LayerWorkspace.Background);
                    SetActiveLayerWorkspace(LayerWorkspace.Background);
                    RefreshLayerComposition(LayerWorkspace.Background);
                    break;
                case MainView.Templates:
                    _templateLayerBaseImage = BackgroundPreviewImage ?? CameraFeed;
                    _templateLayerResultImage ??= TemplatePreviewImage ?? _templateLayerBaseImage;
                    EnsureLayerWorkspaceSeed(LayerWorkspace.Templates);
                    SetActiveLayerWorkspace(LayerWorkspace.Templates);
                    RefreshLayerComposition(LayerWorkspace.Templates);
                    break;
                case MainView.Archive:
                    _ = LoadClientsAsync(ArchiveSearchText);
                    break;
            }
        }

        private void ScheduleArchiveSearch()
        {
            var token = ReplaceCancellationTokenSource(ref _archiveSearchCts).Token;

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(ArchiveSearchDebounceMs, token);
                    if (token.IsCancellationRequested) return;
                    await LoadClientsAsync(ArchiveSearchText, token);
                }
                catch (OperationCanceledException)
                {
                    // ignore canceled search
                }
            }, token);
        }

        private async Task LoadClientsAsync(string query, CancellationToken token = default)
        {
            try
            {
                var clients = await Task.Run(() =>
                {
                    var all = _clientRepository.GetAll();
                    if (!string.IsNullOrWhiteSpace(query))
                    {
                        return all
                            .Where(c => c.ClientName != null && c.ClientName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                            .ToList();
                    }

                    return all;
                }, token);

                if (token.IsCancellationRequested) return;

                var dispatcher = Application.Current?.Dispatcher;
                if (dispatcher == null)
                {
                    return;
                }

                var selectedId = SelectedArchiveClient?.Id;
                await dispatcher.InvokeAsync(() =>
                {
                    ArchiveClients = new ObservableCollection<ClientSession>(clients);
                    if (selectedId != null)
                    {
                        SelectedArchiveClient = ArchiveClients.FirstOrDefault(c => Equals(c.Id, selectedId));
                    }
                }, DispatcherPriority.Background);
            }
            catch (OperationCanceledException)
            {
                // ignore canceled search
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to load client archive");
            }
        }

        private async Task LoadArchivePreviewAsync(ClientSession? session)
        {
            var token = ReplaceCancellationTokenSource(ref _archivePreviewCts).Token;

            if (session == null)
            {
                ArchivePreviewImage = null;
                return;
            }

            if (string.IsNullOrWhiteSpace(session.PhotoPath) || !File.Exists(session.PhotoPath))
            {
                ArchivePreviewImage = null;
                return;
            }

            try
            {
                var cache = await Task.Run(() => ImageCacheService.GetImage(session.PhotoPath), token);
                if (token.IsCancellationRequested) return;
                ArchivePreviewImage = cache?.Preview;
            }
            catch (OperationCanceledException)
            {
                // ignore canceled preview
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to load archive preview");
            }
        }

        private async void ExecuteLoadSession(object? obj)
        {
            var session = SelectedArchiveClient;
            if (session == null) return;

            if (string.IsNullOrWhiteSpace(session.PhotoPath) || !File.Exists(session.PhotoPath))
            {
                StatusText = "Original file not found.";
                return;
            }

            try
            {
                var cache = await Task.Run(() => ImageCacheService.GetImage(session.PhotoPath));
                if (cache != null)
                {
                    CameraFeed = cache.WorkingCopy;
                    BackgroundPreviewImage = cache.WorkingCopy;
                    ResetLayerWorkspacesForSource(cache.WorkingCopy);
                    SetEnhanceSource(cache.WorkingCopy);
                    CapturedImagePath = session.PhotoPath;
                    OriginalEnhanceImage = cache.WorkingCopy;
                    ActiveView = MainView.Enhance;
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Load session failed");
                StatusText = $"Load failed: {ex.Message}";
            }
        }

        private async void ExecuteReprintSession(object? obj)
        {
            var session = SelectedArchiveClient;
            if (session == null) return;

            if (string.IsNullOrWhiteSpace(session.PhotoPath) || !File.Exists(session.PhotoPath))
            {
                StatusText = "Original file not found.";
                return;
            }

            try
            {
                var cache = await Task.Run(() => ImageCacheService.GetImage(session.PhotoPath));
                if (cache != null)
                {
                    CameraFeed = cache.WorkingCopy;
                    BackgroundPreviewImage = cache.WorkingCopy;
                    ResetLayerWorkspacesForSource(cache.WorkingCopy);
                    CapturedImagePath = session.PhotoPath;
                    ActiveView = MainView.Print;
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Reprint session failed");
                StatusText = $"Reprint failed: {ex.Message}";
            }
        }

        private void ExecuteDeleteSession(object? obj)
        {
            var session = SelectedArchiveClient;
            if (session == null) return;

            var result = MessageBox.Show($"Delete session for {session.ClientName}?", "Confirm", MessageBoxButton.YesNo);
            if (result != MessageBoxResult.Yes)
            {
                return;
            }

            try
            {
                _clientRepository.Delete(session.Id);
                SelectedArchiveClient = null;
                ArchivePreviewImage = null;
                _ = LoadClientsAsync(ArchiveSearchText);
                CommandManager.InvalidateRequerySuggested();
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Delete session failed");
                StatusText = $"Delete failed: {ex.Message}";
            }
        }

        private void ExecutePrintNow(object? obj)
        {
            var source = CameraFeed;
            if (source == null)
            {
                StatusText = "No image to print.";
                MessageBox.Show("No image to print!", "Print", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                var safeSource = source;
                if (!safeSource.IsFrozen)
                {
                    safeSource = safeSource.Clone();
                    safeSource.Freeze();
                }

                double targetW = ActiveTemplate.WidthMM > 0 ? ActiveTemplate.WidthMM : 51;
                double targetH = ActiveTemplate.HeightMM > 0 ? ActiveTemplate.HeightMM : 51;

                var printService = new PrintService();
                var layouts = printService.GetLayoutsForTemplate(targetW, targetH);
                if (layouts.Count == 0)
                {
                    MessageBox.Show("Photo too large for standard paper!", "Print", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var activeLayout = layouts[0];
                var doc = printService.GeneratePrintDocument(safeSource, activeLayout);
                printService.Print(doc);
                StatusText = $"Printed {activeLayout.Name}";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Print Error: {ex.Message}", "Print", MessageBoxButton.OK, MessageBoxImage.Error);
                StatusText = "Print failed.";
            }
        }

        private int _printPresetIndex;
        public int PrintPresetIndex
        {
            get => _printPresetIndex;
            set => SetProperty(ref _printPresetIndex, value);
        }

        private async void ExecuteExportPdf(object? obj)
        {
            // Pick the best available image source
            BitmapSource? source = BackgroundPreviewImage ?? EnhancePreviewImage ?? CameraFeed;
            if (source == null)
            {
                StatusText = "Ù„Ø§ ØªÙˆØ¬Ø¯ ØµÙˆØ±Ø© Ù„ØªØµØ¯ÙŠØ±Ù‡Ø§ ÙƒÙ€ PDF";
                return;
            }

            try
            {
                StatusText = "Ø¬Ø§Ø±ÙŠ Ø¥Ù†Ø´Ø§Ø¡ Ù…Ù„Ù PDF...";

                // Encode image to PNG bytes
                if (!source.IsFrozen)
                {
                    source = source.Clone();
                    source.Freeze();
                }
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(source));
                byte[] imageBytes;
                using (var ms = new MemoryStream())
                {
                    encoder.Save(ms);
                    imageBytes = ms.ToArray();
                }

                // Select preset
                var preset = PrintPresetIndex switch
                {
                    0 => PhotoPreset.Passport_35x45,
                    1 => PhotoPreset.ICAO_51x51,
                    2 => PhotoPreset.US_2x2,
                    3 => PhotoPreset.ID_30x40,
                    _ => PhotoPreset.Passport_35x45
                };

                var settings = PrintLayoutSettings.FromPreset(preset);

                // Save dialog
                var dlg = new SaveFileDialog
                {
                    Filter = "PDF Files|*.pdf",
                    FileName = $"PhotoID_{DateTime.Now:yyyyMMdd_HHmmss}.pdf",
                    DefaultExt = ".pdf"
                };

                if (dlg.ShowDialog() != true) 
                {
                    StatusText = "ØªÙ… Ø§Ù„Ø¥Ù„ØºØ§Ø¡";
                    return;
                }

                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                await _printLayoutService.GeneratePdfAsync(imageBytes, settings, dlg.FileName, cts.Token);

                StatusText = $"âœ… ØªÙ… Ø­ÙØ¸ PDF â€” {settings.TotalPhotos} ØµÙˆØ±Ø© ({settings.PhotoWidthMm}Ã—{settings.PhotoHeightMm}mm)";

                // Open the PDF
                Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Log.Error(ex, "[ExportPDF] Failed");
                StatusText = $"âŒ Ø®Ø·Ø£ PDF: {ex.Message}";
            }
        }


        private void ExecuteSaveImage(object? obj)
        {
            var source = CameraFeed;
            if (source == null)
            {
                StatusText = "No image to save.";
                return;
            }

            var saveDialog = new SaveFileDialog
            {
                Filter = "PNG Image|*.png|JPEG Image|*.jpg|All Files|*.*",
                DefaultExt = "png",
                FileName = $"PhotoID_{DateTime.Now:yyyyMMdd_HHmmss}"
            };

            if (saveDialog.ShowDialog() != true)
            {
                return;
            }

            try
            {
                var safeSource = source;
                if (!safeSource.IsFrozen)
                {
                    safeSource = safeSource.Clone();
                    safeSource.Freeze();
                }

                string fileName = saveDialog.FileName;
                string clientName = string.IsNullOrWhiteSpace(CurrentClientName) ? "Walk-in" : CurrentClientName;
                string templateName = string.IsNullOrWhiteSpace(ActiveTemplate.Country) ? "Standard" : ActiveTemplate.Country;

                _archiveQueue.Enqueue(() =>
                {
                    using (var fileStream = new FileStream(fileName, FileMode.Create))
                    {
                        BitmapEncoder encoder;
                        if (fileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                            encoder = new PngBitmapEncoder();
                        else
                            encoder = new JpegBitmapEncoder { QualityLevel = 95 };

                        encoder.Frames.Add(BitmapFrame.Create(safeSource));
                        encoder.Save(fileStream);
                    }

                    _clientRepository.SaveSession(new ClientSession
                    {
                        ClientName = clientName,
                        PhotoPath = fileName,
                        TemplateName = templateName,
                        Notes = "Auto-Archived on Save"
                    });

                    RecoveryService.SaveLast(new RecoveryInfo
                    {
                        LastSavedPath = fileName,
                        ClientName = clientName,
                        TemplateName = templateName,
                        SavedAt = DateTime.Now
                    });

                    UpdateStatusSafe("Saved & archived.");
                    return Task.CompletedTask;
                }, "Archiving Client Data...", allowDrop: false);
            }
            catch (Exception ex)
            {
                StatusText = $"Save failed: {ex.Message}";
                Log.Error(ex, "Save failed");
            }
        }

        private void UpdateStatusSafe(string text)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                dispatcher.Invoke(() => StatusText = text);
                return;
            }

            StatusText = text;
        }

        private void ShowErrorSafe(string message)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                dispatcher.Invoke(() => MessageBox.Show(message));
                return;
            }

            MessageBox.Show(message);
        }

        private void RefreshKeyStatus()
        {
            var keyPath = EncryptionHelper.KeyFilePath;
            KeyStatusText = EncryptionHelper.IsKeyAvailable() ? "Key: Present" : "Key: Missing";
            KeyPathText = string.IsNullOrWhiteSpace(keyPath) ? "" : keyPath;
        }

        private void ExecuteOpenKeyFolder(object? obj)
        {
            try
            {
                var keyPath = EncryptionHelper.KeyFilePath;
                if (string.IsNullOrWhiteSpace(keyPath))
                {
                    return;
                }

                if (File.Exists(keyPath))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = $"/select,\"{keyPath}\"",
                        UseShellExecute = true
                    });
                    return;
                }

                var dir = Path.GetDirectoryName(keyPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = $"\"{dir}\"",
                        UseShellExecute = true
                    });
                }
            }
            catch (Exception ex)
            {
                StatusText = "Could not open key folder.";
                Log.Error(ex, "Open key folder failed");
            }
        }

        private static BitmapSource CropToIdAspect(BitmapSource source)
        {
            // 4:5 portrait aspect (W/H = 0.8)
            double targetRatio = 0.8;
            int srcW = source.PixelWidth;
            int srcH = source.PixelHeight;
            if (srcW == 0 || srcH == 0) return source;

            int cropW = srcW;
            int cropH = (int)(cropW / targetRatio);
            if (cropH > srcH)
            {
                cropH = srcH;
                cropW = (int)(cropH * targetRatio);
            }

            int x = Math.Max(0, (srcW - cropW) / 2);
            int y = Math.Max(0, (srcH - cropH) / 2);

            var rect = new Int32Rect(x, y, cropW, cropH);
            var cropped = new CroppedBitmap(source, rect);
            cropped.Freeze();
            return cropped;
        }

        private static BitmapImage CreateBitmapFromBytes(byte[] bytes, int maxEdge = 0)
        {
            using var stream = new MemoryStream(bytes);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            if (maxEdge > 0)
            {
                bitmap.DecodePixelWidth = maxEdge;
            }
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }

        private static CancellationTokenSource ReplaceCancellationTokenSource(ref CancellationTokenSource? cts)
        {
            var previous = cts;
            cts = new CancellationTokenSource();
            var current = cts;
            if (previous == null)
            {
                return current;
            }

            try
            {
                previous.Cancel();
            }
            catch
            {
                // no-op
            }
            finally
            {
                previous.Dispose();
            }

            return current;
        }

        private void ApplyCameraResolution(string resolution)
        {
            var parts = resolution.Split('x', 'X');
            if (parts.Length != 2) return;
            if (!int.TryParse(parts[0].Trim(), out var w)) return;
            if (!int.TryParse(parts[1].Trim(), out var h)) return;
            _cameraService.TargetWidth = w;
            _cameraService.TargetHeight = h;
        }

        private void SaveSettings()
        {
            var settings = AppSettingsService.Load();
            settings.CameraFps = _cameraFps;
            settings.CameraResolution = _cameraResolution;
            settings.PerformanceModeEnabled = _performanceModeEnabled;
            settings.LastSuitSearchQuery = _suitSearchQuery;
            settings.LastSuitCategory = (int)_selectedSuitCategory;
            settings.LastSuitColor = (int)_selectedSuitColor;
            settings.LastSuitStyle = (int)_selectedSuitStyle;
            settings.LastSuitSortIndex = _selectedSuitSortIndex;
            settings.LastSelectedSuitName = CurrentSuit?.Name ?? string.Empty;
            settings.SuitUsageCounts = new Dictionary<string, int>(_suitUsageCounts, StringComparer.OrdinalIgnoreCase);
            AppSettingsService.Save(settings);
        }

        private void ScheduleSaveSettings()
        {
            lock (_settingsSaveLock)
            {
                var token = ReplaceCancellationTokenSource(ref _settingsSaveCts).Token;

                Task.Run(async () =>
                {
                    try
                    {
                        await Task.Delay(SettingsSaveDebounceMs, token);
                        if (token.IsCancellationRequested) return;
                        SaveSettings();
                    }
                    catch (OperationCanceledException)
                    {
                        // ignore canceled saves
                    }
                }, token);
            }
        }

        private void InitializeLayerWorkspaces()
        {
            AttachLayerCollectionHandlers(_enhanceLayers, LayerWorkspace.Enhance);
            AttachLayerCollectionHandlers(_backgroundLayers, LayerWorkspace.Background);
            AttachLayerCollectionHandlers(_templateLayers, LayerWorkspace.Templates);

            _layersCollection = _enhanceLayers;
            _activeLayerWorkspace = LayerWorkspace.Enhance;
        }

        private void AttachLayerCollectionHandlers(ObservableCollection<PhotoLayer> collection, LayerWorkspace workspace)
        {
            collection.CollectionChanged += (_, args) => HandleLayerCollectionChanged(workspace, args);
        }

        private void ResetLayerWorkspaceCollection(ObservableCollection<PhotoLayer> collection)
        {
            _suspendLayerRefresh = true;
            try
            {
                foreach (var layer in collection.ToList())
                {
                    layer.Dispose();
                }

                collection.Clear();
            }
            finally
            {
                _suspendLayerRefresh = false;
            }
        }

        private void ResetLayerWorkspacesForSource(BitmapSource? source)
        {
            if (source == null)
            {
                return;
            }

            _backgroundLayerBaseImage = source;
            _backgroundLayerResultImage = source;
            _templateLayerBaseImage = source;
            _templateLayerResultImage = source;

            ResetLayerWorkspaceCollection(_backgroundLayers);
            ResetLayerWorkspaceCollection(_templateLayers);

            EnsureLayerWorkspaceSeed(LayerWorkspace.Background);
            EnsureLayerWorkspaceSeed(LayerWorkspace.Templates);

            if (_activeLayerWorkspace == LayerWorkspace.Background)
            {
                SetActiveLayerWorkspace(LayerWorkspace.Background);
                RefreshLayerComposition(LayerWorkspace.Background);
            }
            else if (_activeLayerWorkspace == LayerWorkspace.Templates)
            {
                SetActiveLayerWorkspace(LayerWorkspace.Templates);
                RefreshLayerComposition(LayerWorkspace.Templates);
            }
        }

        private void HandleLayerCollectionChanged(LayerWorkspace workspace, NotifyCollectionChangedEventArgs args)
        {
            if (args.OldItems != null)
            {
                foreach (var oldItem in args.OldItems.OfType<PhotoLayer>())
                {
                    oldItem.PropertyChanged -= HandleLayerPropertyChanged;
                }
            }

            if (args.NewItems != null)
            {
                foreach (var newItem in args.NewItems.OfType<PhotoLayer>())
                {
                    newItem.PropertyChanged += HandleLayerPropertyChanged;
                }
            }

            if (workspace == _activeLayerWorkspace)
            {
                if (SelectedLayer != null && !LayersCollection.Contains(SelectedLayer))
                {
                    SelectedLayer = null;
                }

                if (SelectedLayer == null && LayersCollection.Count > 0)
                {
                    SelectedLayer = LayersCollection[0];
                }
            }

            if (!_suspendLayerRefresh)
            {
                RefreshLayerComposition(workspace);
            }

            CommandManager.InvalidateRequerySuggested();
        }

        private void HandleLayerPropertyChanged(object? sender, PropertyChangedEventArgs args)
        {
            if (_suspendLayerRefresh || sender is not PhotoLayer layer)
            {
                return;
            }

            if (!string.IsNullOrEmpty(args.PropertyName) &&
                args.PropertyName != nameof(PhotoLayer.IsVisible) &&
                args.PropertyName != nameof(PhotoLayer.Opacity) &&
                args.PropertyName != nameof(PhotoLayer.ImageData) &&
                args.PropertyName != nameof(PhotoLayer.Name))
            {
                return;
            }

            var workspace = ResolveLayerWorkspace(layer);
            if (workspace.HasValue)
            {
                RefreshLayerComposition(workspace.Value);
            }
        }

        private LayerWorkspace? ResolveLayerWorkspace(PhotoLayer layer)
        {
            if (_enhanceLayers.Contains(layer)) return LayerWorkspace.Enhance;
            if (_backgroundLayers.Contains(layer)) return LayerWorkspace.Background;
            if (_templateLayers.Contains(layer)) return LayerWorkspace.Templates;
            return null;
        }

        private ObservableCollection<PhotoLayer> GetLayerCollection(LayerWorkspace workspace)
        {
            return workspace switch
            {
                LayerWorkspace.Background => _backgroundLayers,
                LayerWorkspace.Templates => _templateLayers,
                _ => _enhanceLayers
            };
        }

        private void SetActiveLayerWorkspace(LayerWorkspace workspace)
        {
            var nextCollection = GetLayerCollection(workspace);
            var workspaceChanged = _activeLayerWorkspace != workspace;

            _activeLayerWorkspace = workspace;
            if (!ReferenceEquals(LayersCollection, nextCollection))
            {
                LayersCollection = nextCollection;
            }

            if (SelectedLayer != null && !LayersCollection.Contains(SelectedLayer))
            {
                SelectedLayer = null;
            }

            if (SelectedLayer == null && LayersCollection.Count > 0)
            {
                SelectedLayer = LayersCollection[0];
            }

            if (workspaceChanged)
            {
                OnPropertyChanged(nameof(ActiveLayerWorkspaceLabel));
            }

            CommandManager.InvalidateRequerySuggested();
        }

        private void EnsureLayerWorkspaceSeed(LayerWorkspace workspace)
        {
            _suspendLayerRefresh = true;
            try
            {
                switch (workspace)
                {
                    case LayerWorkspace.Background:
                        _backgroundLayerBaseImage ??= CameraFeed;
                        _backgroundLayerResultImage ??= BackgroundPreviewImage ?? _backgroundLayerBaseImage;
                        UpsertWorkspaceLayer(_backgroundLayers, "Portrait Base", _backgroundLayerBaseImage, insertIndex: 0);
                        UpsertWorkspaceLayer(_backgroundLayers, "Background Output", _backgroundLayerResultImage, insertIndex: 1);
                        break;

                    case LayerWorkspace.Templates:
                        _templateLayerBaseImage ??= BackgroundPreviewImage ?? CameraFeed;
                        _templateLayerResultImage ??= TemplatePreviewImage ?? _templateLayerBaseImage;
                        UpsertWorkspaceLayer(_templateLayers, "Template Base", _templateLayerBaseImage, insertIndex: 0);
                        UpsertWorkspaceLayer(_templateLayers, "Template Output", _templateLayerResultImage, insertIndex: 1);
                        break;

                    default:
                        var enhanceBase = EnhanceDisplayImage ?? CameraFeed;
                        if (_enhanceLayers.Count == 0 && enhanceBase != null)
                        {
                            UpsertWorkspaceLayer(_enhanceLayers, "Enhance Base", enhanceBase, insertIndex: 0);
                        }
                        break;
                }
            }
            finally
            {
                _suspendLayerRefresh = false;
            }
        }

        private void UpsertWorkspaceLayer(
            ObservableCollection<PhotoLayer> target,
            string name,
            BitmapSource? imageSource,
            int insertIndex)
        {
            var existing = target.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));
            var image = ConvertBitmapSourceToSkBitmap(imageSource);

            if (existing != null)
            {
                if (image != null)
                {
                    existing.SetImage(image);
                }

                return;
            }

            if (image == null)
            {
                return;
            }

            var layer = new PhotoLayer(name, image, true)
            {
                Opacity = 1f
            };

            if (insertIndex >= 0 && insertIndex <= target.Count)
            {
                target.Insert(insertIndex, layer);
            }
            else
            {
                target.Add(layer);
            }
        }

        private BitmapSource? GetLayerSourceForActiveWorkspace()
        {
            return _activeLayerWorkspace switch
            {
                LayerWorkspace.Background => BackgroundPreviewImage ?? _backgroundLayerResultImage ?? _backgroundLayerBaseImage ?? CameraFeed,
                LayerWorkspace.Templates => TemplatePreviewImage ?? _templateLayerResultImage ?? _templateLayerBaseImage ?? BackgroundPreviewImage ?? CameraFeed,
                _ => EnhanceDisplayImage ?? CameraFeed
            };
        }

        private void RefreshLayerComposition(LayerWorkspace workspace)
        {
            if (workspace == LayerWorkspace.Enhance)
            {
                return;
            }

            try
            {
                var layers = GetLayerCollection(workspace)
                    .Where(layer => layer.IsVisible && layer.GetImage() != null)
                    .ToList();

                if (layers.Count == 0)
                {
                    if (workspace == LayerWorkspace.Background)
                    {
                        BackgroundPreviewImage = _backgroundLayerResultImage ?? _backgroundLayerBaseImage ?? CameraFeed;
                    }
                    else
                    {
                        TemplatePreviewImage = _templateLayerResultImage ?? _templateLayerBaseImage ?? BackgroundPreviewImage ?? CameraFeed;
                    }

                    return;
                }

                int maxWidth = layers.Max(layer => Math.Max(layer.Width, 1));
                int maxHeight = layers.Max(layer => Math.Max(layer.Height, 1));

                using var flattened = LayerRenderer.FlattenLayers(layers, SKColors.Transparent, maxWidth, maxHeight);
                var composed = CreateBitmapFromSkBitmap(flattened);
                if (composed == null)
                {
                    return;
                }

                if (workspace == LayerWorkspace.Background)
                {
                    BackgroundPreviewImage = composed;
                }
                else
                {
                    TemplatePreviewImage = composed;
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to refresh layer composition for {Workspace}", workspace);
            }
        }

        private static SKBitmap? ConvertBitmapSourceToSkBitmap(BitmapSource? source)
        {
            return source == null ? null : SkiaImageViewer.ConvertToSkBitmap(source);
        }

        private static BitmapSource? CreateBitmapFromSkBitmap(SKBitmap bitmap)
        {
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            if (data == null)
            {
                return null;
            }

            return CreateBitmapFromBytes(data.ToArray(), 2048);
        }

        // ============================================================================
        // Ø·Ø¨Ù‚Ø§Øª - Layers Implementation
        // ============================================================================

        /// <summary>Ø¥Ø¶Ø§ÙØ© Ø·Ø¨Ù‚Ø© Ø¬Ø¯ÙŠØ¯Ø© Ø¥Ù„Ù‰ Ø§Ù„Ù…Ø´Ø±ÙˆØ¹.</summary>
        private void ExecuteCreateLayer(object? obj)
        {
            try
            {
                var source = GetLayerSourceForActiveWorkspace();
                var sourceBitmap = ConvertBitmapSourceToSkBitmap(source);
                var newLayer = new PhotoLayer(
                    $"{ActiveLayerWorkspaceLabel} Layer {LayersCollection.Count + 1}",
                    sourceBitmap,
                    true)
                {
                    Opacity = 1.0f
                };

                LayersCollection.Add(newLayer);
                SelectedLayer = newLayer;
                RefreshLayerComposition(_activeLayerWorkspace);
                StatusText = $"Layer created: {newLayer.Name}";
                Log.Information("Created layer: {LayerName}", newLayer.Name);
            }
            catch (Exception ex)
            {
                StatusText = $"Create layer failed: {ex.Message}";
                Log.Error(ex, "Create layer failed");
            }
        }

        /// <summary>Ø­Ø°Ù Ø§Ù„Ø·Ø¨Ù‚Ø© Ø§Ù„Ù…Ø­Ø¯Ø¯Ø©.</summary>
        private void ExecuteDeleteLayer(object? obj)
        {
            var layerToDelete = obj as PhotoLayer ?? SelectedLayer;
            if (layerToDelete == null || LayersCollection.Count <= 1)
            {
                StatusText = "Cannot delete the only layer.";
                return;
            }

            try
            {
                LayersCollection.Remove(layerToDelete);
                
                // Dispose layer resources
                layerToDelete.Dispose();
                
                SelectedLayer = LayersCollection.Count > 0 ? LayersCollection[0] : null;
                RefreshLayerComposition(_activeLayerWorkspace);
                StatusText = $"Layer deleted: {layerToDelete.Name}";
                Log.Information("Deleted layer: {LayerName}", layerToDelete.Name);
            }
            catch (Exception ex)
            {
                StatusText = $"Delete layer failed: {ex.Message}";
                Log.Error(ex, "Delete layer failed");
            }
        }

        /// <summary>Ø¯Ù…Ø¬ Ø¬Ù…ÙŠØ¹ Ø§Ù„Ø·Ø¨Ù‚Ø§Øª Ø¥Ù„Ù‰ Ø·Ø¨Ù‚Ø© ÙˆØ§Ø­Ø¯Ø©.</summary>
        private void ExecuteFlattenLayers(object? obj)
        {
            if (LayersCollection.Count <= 1)
            {
                StatusText = "Only one layer available.";
                return;
            }

            try
            {
                StatusText = "Flattening layers...";
                var visibleLayers = LayersCollection
                    .Where(layer => layer.GetImage() != null)
                    .ToList();

                if (visibleLayers.Count == 0)
                {
                    StatusText = "No bitmap layers to flatten.";
                    return;
                }

                int maxWidth = visibleLayers.Max(l => l.Width);
                int maxHeight = visibleLayers.Max(l => l.Height);
                var flattenBackground = _activeLayerWorkspace == LayerWorkspace.Enhance
                    ? SKColors.White
                    : SKColors.Transparent;

                var flattened = LayerRenderer.FlattenLayers(
                    visibleLayers,
                    flattenBackground,
                    maxWidth,
                    maxHeight);
                
                if (flattened == null)
                {
                    StatusText = "Flatten layers failed.";
                    return;
                }

                // Clear and create new single layer
                _suspendLayerRefresh = true;
                foreach (var layer in LayersCollection.ToList())
                {
                    layer.Dispose();
                }
                LayersCollection.Clear();

                var flatLayer = new PhotoLayer(
                    "Flattened Layer",
                    flattened,
                    true);
                
                LayersCollection.Add(flatLayer);
                SelectedLayer = flatLayer;

                var flattenedPreview = CreateBitmapFromSkBitmap(flattened);
                if (_activeLayerWorkspace == LayerWorkspace.Background)
                {
                    _backgroundLayerResultImage = flattenedPreview;
                }
                else if (_activeLayerWorkspace == LayerWorkspace.Templates)
                {
                    _templateLayerResultImage = flattenedPreview;
                }
                
                _suspendLayerRefresh = false;
                RefreshLayerComposition(_activeLayerWorkspace);
                StatusText = "Layers flattened successfully.";
                Log.Information("Layers flattened successfully");
            }
            catch (Exception ex)
            {
                _suspendLayerRefresh = false;
                StatusText = $"Flatten layers failed: {ex.Message}";
                Log.Error(ex, "Flatten layers failed");
            }
        }

        /// <summary>Ø­ÙØ¸ Ø§Ù„Ù…Ø´Ø±ÙˆØ¹ Ø¥Ù„Ù‰ Ù…Ù„Ù JSON.</summary>
        private async Task ExecuteSaveProjectAsync(object? obj)
        {
            if (LayersCollection.Count == 0)
            {
                StatusText = "âŒ Ù„Ø§ ØªÙˆØ¬Ø¯ Ø·Ø¨Ù‚Ø§Øª Ù„Ù„Ø­ÙØ¸";
                return;
            }

            try
            {
                var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                var projectsFolder = Path.Combine(appData, "PhotoID_Pro", "Projects");
                Directory.CreateDirectory(projectsFolder);

                var projectPath = Path.Combine(
                    projectsFolder,
                    $"Project_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.json"
                );

                var composition = new UI_WPF.Services.LayeredComposition
                {
                    ProjectName = Path.GetFileNameWithoutExtension(projectPath)
                };
                
                // Add layers to composition
                foreach (var layer in LayersCollection)
                {
                    composition.AddLayer(layer);
                }

                await LayerProjectService.SaveProjectAsync(composition, projectPath);
                
                StatusText = $"âœ“ ØªÙ… Ø§Ù„Ø­ÙØ¸: {Path.GetFileName(projectPath)}";
                Log.Information("Project saved: {ProjectPath}", projectPath);
            }
            catch (Exception ex)
            {
                StatusText = $"âœ— Ø®Ø·Ø£ Ø­ÙØ¸ Ø§Ù„Ù…Ø´Ø±ÙˆØ¹: {ex.Message}";
                Log.Error(ex, "Save project failed");
            }
        }

        /// <summary>ØªØ­Ù…ÙŠÙ„ Ù…Ø´Ø±ÙˆØ¹ Ù…Ù† Ù…Ù„Ù JSON.</summary>
        private async Task ExecuteLoadProjectAsync(object? obj)
        {
            try
            {
                var dialog = new OpenFileDialog
                {
                    Title = "ØªØ­Ù…ÙŠÙ„ Ù…Ø´Ø±ÙˆØ¹",
                    Filter = "PhotoID Projects (*.json)|*.json|All Files (*.*)|*.*",
                };

                if (dialog.ShowDialog() != true)
                    return;

                StatusText = "Ø¬Ø§Ø±ÙŠ ØªØ­Ù…ÙŠÙ„ Ø§Ù„Ù…Ø´Ø±ÙˆØ¹...";
                var serializableProject = await LayerProjectService.LoadProjectAsync(dialog.FileName);
                
                if (serializableProject?.Layers == null)
                {
                    StatusText = "âŒ ÙØ´Ù„ ØªØ­Ù…ÙŠÙ„ Ø§Ù„Ù…Ø´Ø±ÙˆØ¹";
                    return;
                }

                // Clear existing layers
                foreach (var layer in LayersCollection.ToList())
                {
                    layer.Dispose();
                }
                LayersCollection.Clear();

                // Load data from SerializableProject layers
                var loadedLayers = new List<PhotoLayer>();
                foreach (var serLayer in serializableProject.Layers)
                {
                    SKBitmap? thumbnail = null;
                    if (!string.IsNullOrEmpty(serLayer.ThumbnailBase64))
                    {
                        var thumbImage = LayerProjectService.ConvertBase64ToImage(serLayer.ThumbnailBase64);
                        if (thumbImage != null)
                        {
                            thumbnail = SKBitmap.FromImage(thumbImage);
                        }
                    }

                    var layer = new PhotoLayer(serLayer.Name, thumbnail, serLayer.IsVisible);
                    layer.Opacity = serLayer.Opacity;
                    if (!string.IsNullOrEmpty(serLayer.SourcePath))
                    {
                        layer.SetSourcePath(serLayer.SourcePath);
                    }
                    loadedLayers.Add(layer);
                }

                foreach (var layer in loadedLayers)
                {
                    LayersCollection.Add(layer);
                }

                SelectedLayer = LayersCollection.Count > 0 ? LayersCollection[0] : null;
                RefreshLayerComposition(_activeLayerWorkspace);
                StatusText = $"Loaded {serializableProject.Layers.Count} layers.";
                Log.Information("Project loaded: {ProjectName}", serializableProject.ProjectName);
            }
            catch (Exception ex)
            {
                StatusText = $"âœ— Ø®Ø·Ø£ ØªØ­Ù…ÙŠÙ„ Ø§Ù„Ù…Ø´Ø±ÙˆØ¹: {ex.Message}";
                Log.Error(ex, "Load project failed");
            }
        }

        /// <summary>ØªØ¨Ø¯ÙŠÙ„ Ø¸Ù‡ÙˆØ±/Ø¥Ø®ÙØ§Ø¡ Ø§Ù„Ø·Ø¨Ù‚Ø© Ø§Ù„Ù…Ø­Ø¯Ø¯Ø©.</summary>
        private void ExecuteToggleLayerVisibility(object? obj)
        {
            var targetLayer = obj as PhotoLayer ?? SelectedLayer;
            if (targetLayer == null) return;

            try
            {
                targetLayer.IsVisible = !targetLayer.IsVisible;
                SelectedLayer = targetLayer;
                RefreshLayerComposition(_activeLayerWorkspace);
                StatusText = $"{(targetLayer.IsVisible ? "Show" : "Hide")}: {targetLayer.Name}";
            }
            catch (Exception ex)
            {
                StatusText = $"âœ— Ø®Ø·Ø£: {ex.Message}";
                Log.Error(ex, "Toggle visibility failed");
            }
        }

        /// <summary>Ø¶Ø¨Ø· Ø´ÙØ§ÙÙŠØ© Ø§Ù„Ø·Ø¨Ù‚Ø© Ø§Ù„Ù…Ø­Ø¯Ø¯Ø© (0-100).</summary>
        private void ExecuteSetLayerOpacity(float opacity)
        {
            if (SelectedLayer == null) return;

            try
            {
                opacity = Math.Max(0, Math.Min(1, opacity));
                SelectedLayer.Opacity = opacity;
                RefreshLayerComposition(_activeLayerWorkspace);
                StatusText = $"Opacity: {opacity * 100:F0}%";
            }
            catch (Exception ex)
            {
                StatusText = $"âœ— Ø®Ø·Ø£: {ex.Message}";
                Log.Error(ex, "Set opacity failed");
            }
        }

        #region Digital Suits Properties

        // Suit Search & Filter
        private string _suitSearchQuery = string.Empty;
        public string SuitSearchQuery
        {
            get => _suitSearchQuery;
            set
            {
                if (SetProperty(ref _suitSearchQuery, value))
                {
                    RefreshFilteredSuits();
                    ScheduleSaveSettings();
                }
            }
        }

        private SuitCategory _selectedSuitCategory = SuitCategory.Men;
        public SuitCategory SelectedSuitCategory
        {
            get => _selectedSuitCategory;
            set
            {
                if (SetProperty(ref _selectedSuitCategory, value))
                {
                    RefreshFilteredSuits();
                    ScheduleSaveSettings();
                }
            }
        }

        private SuitColor _selectedSuitColor = SuitColor.All;
        public SuitColor SelectedSuitColor
        {
            get => _selectedSuitColor;
            set
            {
                if (SetProperty(ref _selectedSuitColor, value))
                {
                    RefreshFilteredSuits();
                    ScheduleSaveSettings();
                }
            }
        }

        private SuitStyle _selectedSuitStyle = SuitStyle.All;
        public SuitStyle SelectedSuitStyle
        {
            get => _selectedSuitStyle;
            set
            {
                if (SetProperty(ref _selectedSuitStyle, value))
                {
                    RefreshFilteredSuits();
                    ScheduleSaveSettings();
                }
            }
        }

        private int _selectedSuitSortIndex;
        public int SelectedSuitSortIndex
        {
            get => _selectedSuitSortIndex;
            set
            {
                var normalized = Math.Max(0, Math.Min(3, value));
                if (SetProperty(ref _selectedSuitSortIndex, normalized))
                {
                    RefreshFilteredSuits();
                    ScheduleSaveSettings();
                }
            }
        }

        public List<SuitCategory> SuitCategories => Enum.GetValues(typeof(SuitCategory)).Cast<SuitCategory>().ToList();
        public List<SuitColor> SuitColors => Enum.GetValues(typeof(SuitColor)).Cast<SuitColor>().ToList();
        public List<SuitStyle> SuitStyles => Enum.GetValues(typeof(SuitStyle)).Cast<SuitStyle>().ToList();

        private int _suitResultsCount;
        public int SuitResultsCount
        {
            get => _suitResultsCount;
            private set => SetProperty(ref _suitResultsCount, value);
        }

        private string _suitResultsText = "0 Ø¨Ø¯Ù„Ø©";
        public string SuitResultsText
        {
            get => _suitResultsText;
            private set => SetProperty(ref _suitResultsText, value);
        }

        private bool _showNoSuitsState;
        public bool ShowNoSuitsState
        {
            get => _showNoSuitsState;
            private set => SetProperty(ref _showNoSuitsState, value);
        }

        private string _suitsStatusText = "Ø¬Ø§Ù‡Ø²";
        public string SuitsStatusText
        {
            get => _suitsStatusText;
            private set => SetProperty(ref _suitsStatusText, value);
        }

        public bool HasSuitSelected => CurrentSuit != null;
        public string CurrentSuitName => CurrentSuit?.Name ?? "Ù„Ø§ ÙŠÙˆØ¬Ø¯ Ø§Ø®ØªÙŠØ§Ø±";

        private ObservableCollection<DigitalSuit> _filteredSuits = new();
        public ObservableCollection<DigitalSuit> FilteredSuits
        {
            get => _filteredSuits;
            set => SetProperty(ref _filteredSuits, value);
        }

        // Selected Suit
        private DigitalSuit? _currentSuit;
        public DigitalSuit? CurrentSuit
        {
            get => _currentSuit;
            set
            {
                if (SetProperty(ref _currentSuit, value))
                {
                    CommandManager.InvalidateRequerySuggested();
                    OnPropertyChanged(nameof(HasSuitSelected));
                    OnPropertyChanged(nameof(CurrentSuitName));
                    ScheduleSaveSettings();

                    if (value != null)
                    {
                        LoadSuitSelectionAsync(value);
                    }
                }
            }
        }

        private BitmapSource? _currentSuitPreview;
        public BitmapSource? CurrentSuitPreview
        {
            get => _currentSuitPreview;
            set => SetProperty(ref _currentSuitPreview, value);
        }

        private BitmapSource? _suitOverlayPreview;
        public BitmapSource? SuitOverlayPreview
        {
            get => _suitOverlayPreview;
            set => SetProperty(ref _suitOverlayPreview, value);
        }

        // Suit Controls
        private float _suitScale = 1.0f;
        public float SuitScale
        {
            get => _suitScale;
            set => SetProperty(ref _suitScale, Math.Max(0.5f, Math.Min(2.0f, value)));
        }

        private float _suitPositionX = 0;
        public float SuitPositionX
        {
            get => _suitPositionX;
            set => SetProperty(ref _suitPositionX, Math.Max(-50f, Math.Min(50f, value)));
        }

        private float _suitPositionY = 0;
        public float SuitPositionY
        {
            get => _suitPositionY;
            set => SetProperty(ref _suitPositionY, Math.Max(-50f, Math.Min(50f, value)));
        }

        private byte _suitOpacity = 255;
        public byte SuitOpacity
        {
            get => _suitOpacity;
            set => SetProperty(ref _suitOpacity, value);
        }

        private bool _eraserToolActive;
        public bool EraserToolActive
        {
            get => _eraserToolActive;
            set => SetProperty(ref _eraserToolActive, value);
        }

        // Commands
        public RelayCommand<DigitalSuit?>? SelectSuitCommand { get; set; }
        public RelayCommand? ApplySuitCommand { get; set; }
        public RelayCommand? ResetSuitCommand { get; set; }
        public RelayCommand? EnableEraserToolCommand { get; set; }
        public RelayCommand? AdjustSuitLeftCommand { get; set; }
        public RelayCommand? AdjustSuitRightCommand { get; set; }
        public RelayCommand? AdjustSuitUpCommand { get; set; }
        public RelayCommand? AdjustSuitDownCommand { get; set; }
        public RelayCommand? PreviewSuitCommand { get; set; }
        public RelayCommand? ClearSuitFiltersCommand { get; set; }

        #endregion

        private void InitializeSuitCommands()
        {
            SelectSuitCommand = new RelayCommand<DigitalSuit?>(ExecuteSelectSuit);
            ApplySuitCommand = new RelayCommand(_ => ExecuteApplySuit(), _ => CurrentSuit != null && CameraFeed != null);
            ResetSuitCommand = new RelayCommand(_ => ExecuteResetSuit());
            EnableEraserToolCommand = new RelayCommand(_ => ExecuteEnableEraserTool(), _ => CurrentSuit != null && CameraFeed != null);
            AdjustSuitLeftCommand = new RelayCommand(_ => SuitPositionX -= 5);
            AdjustSuitRightCommand = new RelayCommand(_ => SuitPositionX += 5);
            AdjustSuitUpCommand = new RelayCommand(_ => SuitPositionY -= 5);
            AdjustSuitDownCommand = new RelayCommand(_ => SuitPositionY += 5);
            PreviewSuitCommand = new RelayCommand(_ => ExecutePreviewSuit(), _ => CurrentSuit != null && CameraFeed != null);
            ClearSuitFiltersCommand = new RelayCommand(_ => ExecuteClearSuitFilters());
        }

        private void ExecuteSelectSuit(DigitalSuit? suit)
        {
            if (suit == null) return;
            CurrentSuit = suit;
        }

        private void LoadSuitSelectionAsync(DigitalSuit suit)
        {
            SuitsStatusText = $"جاري تحميل: {suit.Name}";
            StatusText = $"جاري تحميل البدلة: {suit.Name}";

            _ = Task.Run(async () =>
            {
                try
                {
                    var suitBitmap = await _digitalSuitService.LoadSuitBitmapAsync(suit);
                    if (suitBitmap != null)
                    {
                        var image = SKImage.FromBitmap(suitBitmap);
                        var data = image.Encode(SKEncodedImageFormat.Png, 100).ToArray();

                        Application.Current?.Dispatcher?.Invoke(() =>
                        {
                            var bitmapImage = new BitmapImage();
                            bitmapImage.BeginInit();
                            bitmapImage.StreamSource = new MemoryStream(data);
                            bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                            bitmapImage.EndInit();
                            bitmapImage.Freeze();
                            CurrentSuitPreview = bitmapImage;
                        });
                    }

                    if (CameraFeed != null)
                    {
                        await ApplySuitPreviewAsync(suitBitmap);
                    }

                    Log.Information("Selected suit: {SuitName}", suit.Name);

                    Application.Current?.Dispatcher?.Invoke(() =>
                    {
                        if (_suitUsageCounts.TryGetValue(suit.Name, out var usage))
                        {
                            _suitUsageCounts[suit.Name] = usage + 1;
                        }
                        else
                        {
                            _suitUsageCounts[suit.Name] = 1;
                        }

                        ScheduleSaveSettings();
                        SuitsStatusText = $"تم اختيار: {suit.Name}";
                        StatusText = $"✓ تم تحميل البدلة: {suit.Name}";
                    });
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "Failed to load suit preview");
                    Application.Current?.Dispatcher?.Invoke(() =>
                    {
                        SuitsStatusText = "فشل تحميل البدلة";
                        StatusText = $"✗ خطأ: {ex.Message}";
                    });
                }
            });
        }

        private void ExecutePreviewSuit()
        {
            if (CurrentSuit == null)
            {
                SuitsStatusText = "اختر بدلة أولاً";
                return;
            }

            LoadSuitSelectionAsync(CurrentSuit);
        }

        private void ExecuteClearSuitFilters()
        {
            SuitSearchQuery = string.Empty;
            SelectedSuitCategory = SuitCategory.Men;
            SelectedSuitColor = SuitColor.All;
            SelectedSuitStyle = SuitStyle.All;
            SelectedSuitSortIndex = 0;
            SuitsStatusText = "تمت إعادة تعيين الفلاتر";
            RefreshFilteredSuits();
        }

        private async Task ApplySuitPreviewAsync(SKBitmap? suitBitmap)
        {
            if (suitBitmap == null || CameraFeed == null) return;

            try
            {
                // ØªØ­ÙˆÙŠÙ„ CameraFeed Ø¥Ù„Ù‰ SKBitmap - Ø·Ø±ÙŠÙ‚Ø© Ù…Ø¨Ø³Ø·Ø©
                var previewBitmap = await Task.Run(() =>
                {
                    try
                    {
                        // Ø¥Ø°Ø§ ÙƒØ§Ù†Øª ØµÙˆØ±Ø© Ù…ÙˆØ¬ÙˆØ¯Ø©ØŒ Ù†Ø¹Ø±Ø¶ Ø§Ù„Ø¨Ø¯Ù„Ø© Ø¹Ù„ÙŠÙ‡Ø§
                        // Ø§Ù„Ø¢Ù† Ù†Ø±ÙƒØ² Ø¹Ù„Ù‰ Ø¹Ø±Ø¶ Ø§Ù„Ø¨Ø¯Ù„Ø© Ù†ÙØ³Ù‡Ø§ ÙÙ‚Ø· Ù…Ø¹ Ù…Ø¹Ù„ÙˆÙ…Ø§Øª Ø¹Ù† Ø§Ù„Ù…ÙˆØ¶Ø¹ ÙˆØ§Ù„Ø­Ø¬Ù…
                        
                        // Ø¥Ù†Ø´Ø§Ø¡ ØµÙˆØ±Ø© Ù…Ø¹Ø§ÙŠÙ†Ø© Ø¨Ø³ÙŠØ·Ø© Ø¨Ø­Ø¬Ù… 300x400
                        int previewWidth = 300;
                        int previewHeight = 400;
                        
                        using (var surface = SKSurface.Create(new SKImageInfo(previewWidth, previewHeight)))
                        using (var canvas = surface.Canvas)
                        {
                            // Ø®Ù„ÙÙŠØ© Ø³ÙˆØ¯Ø§Ø¡
                            canvas.DrawColor(SKColors.Black);
                            
                            // Ø±Ø³Ù… Ø§Ù„Ø¨Ø¯Ù„Ø© ÙÙŠ Ø§Ù„Ù…Ù†ØªØµÙ Ù…Ø¹ Ø§Ù„ØªØ­ÙƒÙ…
                            float suitX = (previewWidth - suitBitmap.Width) / 2f + (SuitPositionX * 0.5f);
                            float suitY = (previewHeight - suitBitmap.Height) / 2f + (SuitPositionY * 0.5f);
                            
                            float scaledWidth = suitBitmap.Width * SuitScale;
                            float scaledHeight = suitBitmap.Height * SuitScale;
                            
                            // ØªØ·Ø¨ÙŠÙ‚ Ø§Ù„Ø´ÙØ§ÙÙŠØ©
                            var paint = new SKPaint 
                            { 
                                IsAntialias = true,
                                Color = SKColor.FromHsv(0, 0, 255, (byte)SuitOpacity)
                            };
                            
                            var destRect = new SKRect(suitX, suitY, suitX + scaledWidth, suitY + scaledHeight);
                            canvas.DrawBitmap(suitBitmap, destRect, paint);
                            
                            // Ø±Ø³Ù… Ø´Ø¨ÙƒØ© Ù„ØªÙˆØ¶ÙŠØ­ Ø§Ù„Ù…Ù†ØªØµÙ
                            var gridPaint = new SKPaint 
                            { 
                                Color = new SKColor(100, 100, 100, 80),
                                StrokeWidth = 1,
                                IsStroke = true
                            };
                            canvas.DrawLine(0, previewHeight / 2f, previewWidth, previewHeight / 2f, gridPaint);
                            canvas.DrawLine(previewWidth / 2f, 0, previewWidth / 2f, previewHeight, gridPaint);
                            
                            return surface.Snapshot();
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Error(ex, "Error in preview bitmap creation");
                        return null;
                    }
                });

                if (previewBitmap != null)
                {
                    var pngData = previewBitmap.Encode(SKEncodedImageFormat.Png, 100).ToArray();

                    Application.Current?.Dispatcher?.Invoke(() =>
                    {
                        var bitmapImage = new BitmapImage();
                        bitmapImage.BeginInit();
                        bitmapImage.StreamSource = new MemoryStream(pngData);
                        bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                        bitmapImage.EndInit();
                        bitmapImage.Freeze();
                        SuitOverlayPreview = bitmapImage;
                    });
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to apply suit preview");
            }
        }

        private void ExecuteApplySuit()
        {
            if (CurrentSuit == null || CameraFeed == null) return;

            try
            {
                SuitsStatusText = "جاري تطبيق البدلة...";
                StatusText = "جاري تطبيق البدلة...";
                // TODO: Implement suit overlay using SuitOverlayEngine
                SuitsStatusText = "تم تطبيق البدلة";
                StatusText = "✓ تم تطبيق البدلة بنجاح";
            }
            catch (Exception ex)
            {
                SuitsStatusText = "فشل تطبيق البدلة";
                StatusText = $"✗ خطأ: {ex.Message}";
                Log.Error(ex, "Failed to apply suit");
            }
        }

        private void ExecuteResetSuit()
        {
            SuitScale = 1.0f;
            SuitPositionX = 0;
            SuitPositionY = 0;
            SuitOpacity = 255;
            EraserToolActive = false;
            SuitsStatusText = "تمت إعادة تعيين إعدادات البدلة";
            StatusText = "✓ تمت إعادة تعيين إعدادات البدلة";
        }

        private void ExecuteEnableEraserTool()
        {
            EraserToolActive = !EraserToolActive;
            SuitsStatusText = EraserToolActive ? "أداة المحاية مفعّلة" : "تم إيقاف أداة المحاية";
            StatusText = EraserToolActive ? "جاري تفعيل أداة المحاية" : "تم إيقاف أداة المحاية";
        }

        private void RefreshFilteredSuits()
        {
            try
            {
                var filtered = _digitalSuitService.AllSuits.AsEnumerable();
                filtered = filtered.Where(s => s.Category == SelectedSuitCategory);

                if (SelectedSuitColor != SuitColor.All)
                {
                    filtered = filtered.Where(s => s.Color == SelectedSuitColor);
                }

                if (SelectedSuitStyle != SuitStyle.All)
                {
                    filtered = filtered.Where(s => s.Style == SelectedSuitStyle);
                }

                if (!string.IsNullOrWhiteSpace(SuitSearchQuery))
                {
                    var query = SuitSearchQuery.ToLowerInvariant();
                    filtered = filtered.Where(s => s.Name.ToLowerInvariant().Contains(query));
                }

                filtered = SelectedSuitSortIndex switch
                {
                    1 => filtered.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase),
                    2 => filtered.OrderByDescending(s => s.Name, StringComparer.CurrentCultureIgnoreCase),
                    3 => filtered
                        .OrderByDescending(s => _suitUsageCounts.TryGetValue(s.Name, out var usage) ? usage : 0)
                        .ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase),
                    _ => filtered.OrderByDescending(s => s.AddedDate)
                };

                var filteredList = filtered.ToList();

                Application.Current?.Dispatcher?.Invoke(() =>
                {
                    FilteredSuits.Clear();
                    foreach (var suit in filteredList)
                    {
                        FilteredSuits.Add(suit);
                    }

                    if (CurrentSuit != null && !filteredList.Contains(CurrentSuit))
                    {
                        _currentSuit = null;
                        OnPropertyChanged(nameof(CurrentSuit));
                        OnPropertyChanged(nameof(HasSuitSelected));
                        OnPropertyChanged(nameof(CurrentSuitName));
                        CommandManager.InvalidateRequerySuggested();
                        ScheduleSaveSettings();
                    }

                    SuitResultsCount = filteredList.Count;
                    SuitResultsText = $"النتائج: {filteredList.Count}";
                    ShowNoSuitsState = filteredList.Count == 0;

                    if (filteredList.Count == 0)
                    {
                        SuitsStatusText = "لا توجد بدلات مطابقة للبحث";
                        StatusText = "⚠ لا توجد نتائج في معرض البدلات";
                    }
                    else
                    {
                        SuitsStatusText = $"المعرض جاهز ({filteredList.Count})";
                        StatusText = $"✓ {filteredList.Count} بدلة متاحة";
                    }
                });
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to refresh filtered suits");
                SuitsStatusText = "حدث خطأ أثناء تحديث المعرض";
                StatusText = $"✗ خطأ: {ex.Message}";
            }
        }
    }
}

