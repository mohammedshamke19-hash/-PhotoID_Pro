using System;
using System.IO;
using Microsoft.Data.Sqlite;
using System.Collections.Generic;

namespace UI_WPF.Data
{
    public class PhotoRecord
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string FilePath { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public string Tags { get; set; } = string.Empty;
        public bool IsEncrypted { get; set; }
    }

    public static class DatabaseHelper
    {
        private static string ResolveDbPath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string folder = Path.Combine(appData, "PhotoID_Pro");
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, "PhotoIDPro.db");
        }

        private static string _dbPath = ResolveDbPath();
        public static string DatabasePath => _dbPath;

        private static string ConnectionString => $"Data Source={_dbPath}";

        public static void InitializeDatabase()
        {
            using (var connection = new SqliteConnection(ConnectionString))
            {
                connection.Open();

                var command = connection.CreateCommand();
                command.CommandText =
                @"
                    CREATE TABLE IF NOT EXISTS Photos (
                        Id TEXT PRIMARY KEY,
                        FilePath TEXT NOT NULL,
                        CreatedAt TEXT NOT NULL,
                        Tags TEXT,
                        IsEncrypted INTEGER DEFAULT 0
                    );
                ";
                command.ExecuteNonQuery();

                // Ensure index exists for faster ordering/filtering by date
                var indexCommand = connection.CreateCommand();
                indexCommand.CommandText =
                @"
                    CREATE INDEX IF NOT EXISTS idx_photos_createdat
                    ON Photos (CreatedAt);
                ";
                indexCommand.ExecuteNonQuery();
            }
        }

        public static void SavePhotoRecord(PhotoRecord record)
        {
            using (var connection = new SqliteConnection(ConnectionString))
            {
                connection.Open();

                var command = connection.CreateCommand();
                command.CommandText =
                @"
                    INSERT INTO Photos (Id, FilePath, CreatedAt, Tags, IsEncrypted)
                    VALUES ($id, $filePath, $createdAt, $tags, $isEncrypted);
                ";
                command.Parameters.AddWithValue("$id", record.Id);
                command.Parameters.AddWithValue("$filePath", record.FilePath);
                command.Parameters.AddWithValue("$createdAt", record.CreatedAt.ToString("o"));
                command.Parameters.AddWithValue("$tags", record.Tags ?? "");
                command.Parameters.AddWithValue("$isEncrypted", record.IsEncrypted ? 1 : 0);

                command.ExecuteNonQuery();
            }
        }

        public static void MigratePaths(string oldPrefix, string newPrefix)
        {
            if (string.IsNullOrWhiteSpace(oldPrefix) || string.IsNullOrWhiteSpace(newPrefix)) return;
            if (!File.Exists(_dbPath)) return;

            string oldNorm = EnsureTrailingSeparator(oldPrefix);
            string newNorm = EnsureTrailingSeparator(newPrefix);

            using (var connection = new SqliteConnection(ConnectionString))
            {
                connection.Open();
                var command = connection.CreateCommand();
                command.CommandText =
                @"
                    UPDATE Photos
                    SET FilePath = REPLACE(FilePath, $oldPrefix, $newPrefix)
                    WHERE FilePath LIKE $oldLike;
                ";
                command.Parameters.AddWithValue("$oldPrefix", oldNorm);
                command.Parameters.AddWithValue("$newPrefix", newNorm);
                command.Parameters.AddWithValue("$oldLike", oldNorm + "%");
                command.ExecuteNonQuery();
            }
        }

        private static string EnsureTrailingSeparator(string path)
        {
            if (path.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)) return path;
            return path + Path.DirectorySeparatorChar;
        }

        public static List<PhotoRecord> GetAllPhotos()
        {
            var photos = new List<PhotoRecord>();

            using (var connection = new SqliteConnection(ConnectionString))
            {
                connection.Open();

                var command = connection.CreateCommand();
                command.CommandText = "SELECT Id, FilePath, CreatedAt, Tags, IsEncrypted FROM Photos ORDER BY CreatedAt DESC";

                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        photos.Add(new PhotoRecord
                        {
                            Id = reader.GetString(0),
                            FilePath = reader.GetString(1),
                            CreatedAt = DateTime.Parse(reader.GetString(2)),
                            Tags = reader.GetString(3),
                            IsEncrypted = reader.GetInt32(4) == 1
                        });
                    }
                }
            }

            return photos;
        }
    }
}
