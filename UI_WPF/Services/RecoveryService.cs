using System;
using System.IO;
using System.Text.Json;

namespace UI_WPF.Services
{
    public class RecoveryInfo
    {
        public string LastSavedPath { get; set; } = string.Empty;
        public string ClientName { get; set; } = string.Empty;
        public string TemplateName { get; set; } = string.Empty;
        public DateTime SavedAt { get; set; } = DateTime.MinValue;
    }

    public static class RecoveryService
    {
        private static readonly string _path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "PhotoID_Pro",
            "recovery.json");

        public static void SaveLast(RecoveryInfo info)
        {
            try
            {
                var dir = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                var json = JsonSerializer.Serialize(info, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(_path, json);
            }
            catch
            {
                // ignore recovery errors
            }
        }

        public static RecoveryInfo? TryLoad()
        {
            try
            {
                if (!File.Exists(_path)) return null;
                var json = File.ReadAllText(_path);
                return JsonSerializer.Deserialize<RecoveryInfo>(json);
            }
            catch
            {
                return null;
            }
        }
    }
}
