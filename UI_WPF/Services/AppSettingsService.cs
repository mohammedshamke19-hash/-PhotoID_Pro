using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace UI_WPF.Services
{
    public class AppSettings
    {
        // Camera settings
        public int CameraFps { get; set; } = 30;
        public string CameraResolution { get; set; } = "1280x720";

        // UI Preferences
        public double WindowWidth { get; set; } = 1200;
        public double WindowHeight { get; set; } = 800;
        
        // Template & Background settings
        public string LastUsedTemplate { get; set; } = "USA";
        public string LastBackgroundColor { get; set; } = "#FFFFFF";
        public int LastBackgroundModel { get; set; } = 0; // Auto
        public int LastBackgroundTool { get; set; } = 0; // Auto
        
        // Enhance settings
        public int LastZoomLevel { get; set; } = 100;
        public double EnhanceBrightness { get; set; } = 0;
        public double EnhanceContrast { get; set; } = 0;
        public double EnhanceSaturation { get; set; } = 100;
        
        // Feature toggles
        public bool AutoCropEnabled { get; set; } = true;
        public bool EdgeRefineEnabled { get; set; } = true;
        public int EdgeRefineStrength { get; set; } = 50;
        public bool FaceRestoreEnabled { get; set; } = true;
        public bool UpscaleEnabled { get; set; } = false;
        
        // UI toggles
        public bool CompactModeEnabled { get; set; } = false;
        public bool PerformanceModeEnabled { get; set; } = true;
        
        // Recent files
        public string LastSavedPath { get; set; } = "";
        public DateTime LastSavedTime { get; set; } = DateTime.Now;

        // Digital suits gallery preferences
        public string LastSuitSearchQuery { get; set; } = "";
        public int LastSuitCategory { get; set; } = 0; // Men
        public int LastSuitColor { get; set; } = 0;    // All
        public int LastSuitStyle { get; set; } = 0;    // All
        public int LastSuitSortIndex { get; set; } = 0; // Newest
        public string LastSelectedSuitName { get; set; } = "";
        public Dictionary<string, int> SuitUsageCounts { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public static class AppSettingsService
    {
        private static readonly object _lock = new object();
        private static readonly string _settingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "PhotoID_Pro",
            "settings.json");

        public static AppSettings Load()
        {
            lock (_lock)
            {
                try
                {
                    if (!File.Exists(_settingsPath))
                    {
                        return new AppSettings();
                    }

                    var json = File.ReadAllText(_settingsPath);
                    var settings = JsonSerializer.Deserialize<AppSettings>(json);
                    return settings ?? new AppSettings();
                }
                catch
                {
                    return new AppSettings();
                }
            }
        }

        public static void Save(AppSettings settings)
        {
            lock (_lock)
            {
                var dir = Path.GetDirectoryName(_settingsPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions
                {
                    WriteIndented = true
                });
                File.WriteAllText(_settingsPath, json);
            }
        }
    }
}
