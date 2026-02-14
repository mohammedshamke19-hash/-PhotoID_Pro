using System;
using System.IO;
using System.Threading.Tasks;
using UI_WPF.Data;
using UI_WPF.Security; // Assuming EncryptionHelper is here

namespace UI_WPF.Services
{
    public static class StorageService
    {
        private static readonly string AppDataRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "PhotoID_Pro");

        private static readonly string LegacyRoot = AppDomain.CurrentDomain.BaseDirectory;
        private static readonly string LegacyCaptureFolder = Path.Combine(LegacyRoot, "Captures");

        private static readonly string _captureFolder = Path.Combine(AppDataRoot, "Captures");
        private const string SECURITY_KEY = "PhotoID_Pro_Secure_Key_2026"; 
        private static readonly BackgroundQueueService _dbQueue = new BackgroundQueueService();

        static StorageService()
        {
            MigrateLegacyData();
            Directory.CreateDirectory(_captureFolder);
            DatabaseHelper.InitializeDatabase();
        }

        public static string SaveEncryptedCapture(string tempFilePath)
        {
            string id = Guid.NewGuid().ToString();
            string encryptedFilename = Path.Combine(_captureFolder, $"capture_{DateTime.Now:yyyyMMdd_HHmmss}_{id}.enc");

            // Encrypt and save
            EncryptionHelper.EncryptFile(tempFilePath, encryptedFilename, SECURITY_KEY);

            // Log to DB
            var record = new PhotoRecord
            {
                Id = id,
                FilePath = encryptedFilename,
                CreatedAt = DateTime.Now,
                Tags = "Capture",
                IsEncrypted = true
            };
            _dbQueue.Enqueue(() =>
            {
                DatabaseHelper.SavePhotoRecord(record);
                return Task.CompletedTask;
            }, "Saving photo record...", allowDrop: false);

            return encryptedFilename;
        }

        public static byte[]? LoadEncryptedImage(string filePath)
        {
            if (!File.Exists(filePath)) return null;
            return EncryptionHelper.DecryptFileToMemory(filePath, SECURITY_KEY);
        }

        private static void MigrateLegacyData()
        {
            try
            {
                Directory.CreateDirectory(AppDataRoot);

                if (Directory.Exists(LegacyCaptureFolder))
                {
                    Directory.CreateDirectory(_captureFolder);
                    foreach (var file in Directory.GetFiles(LegacyCaptureFolder))
                    {
                        string dest = Path.Combine(_captureFolder, Path.GetFileName(file));
                        if (!File.Exists(dest))
                        {
                            File.Copy(file, dest, overwrite: false);
                        }
                    }
                }

                string legacyDbPath = Path.Combine(LegacyRoot, "PhotoIDPro.db");
                string newDbPath = DatabaseHelper.DatabasePath;
                if (File.Exists(legacyDbPath) && !File.Exists(newDbPath))
                {
                    var newDir = Path.GetDirectoryName(newDbPath);
                    if (!string.IsNullOrEmpty(newDir))
                    {
                        Directory.CreateDirectory(newDir);
                    }
                    File.Move(legacyDbPath, newDbPath);
                }

                DatabaseHelper.MigratePaths(LegacyCaptureFolder, _captureFolder);
                ClientRepository.MigratePaths(LegacyCaptureFolder, _captureFolder);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Migration warning: {ex.Message}");
            }
        }
    }
}
