using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace UI_WPF.Services
{
    public class ClientSession
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string ClientName { get; set; } = string.Empty;
        public DateTime Date { get; set; } = DateTime.Now;
        public string PhotoPath { get; set; } = string.Empty; // Path to encrypted original
        public string TemplateName { get; set; } = "Passport";
        public string Notes { get; set; } = string.Empty;
    }

    public class ClientRepository
    {
        private readonly string _dbPath;
        private List<ClientSession> _sessions = new List<ClientSession>();

        public ClientRepository()
        {
            // Save in AppData to allow read/write without admin privs
            _dbPath = ResolveDbPath();
            LoadDatabase();
        }

        private static string ResolveDbPath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string folder = Path.Combine(appData, "PhotoID_Pro");
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, "clients.db.json");
        }

        private void LoadDatabase()
        {
            if (File.Exists(_dbPath))
            {
                try
                {
                    string json = File.ReadAllText(_dbPath);
                    _sessions = JsonSerializer.Deserialize<List<ClientSession>>(json) ?? new List<ClientSession>();
                }
                catch
                {
                    _sessions = new List<ClientSession>();
                }
            }
            else
            {
                _sessions = new List<ClientSession>();
            }
        }

        public void SaveSession(ClientSession session)
        {
            lock (_lock)
            {
                _sessions.Add(session);
                SaveChanges();
            }
        }

        public List<ClientSession> GetAll()
        {
            lock (_lock)
            {
                return _sessions.OrderByDescending(s => s.Date).ToList();
            }
        }

        public void Delete(string id)
        {
            lock (_lock)
            {
                var item = _sessions.FirstOrDefault(s => s.Id == id);
                if (item != null)
                {
                    _sessions.Remove(item);
                    SaveChanges();
                }
            }
        }

        private readonly object _lock = new object();

        private void SaveChanges()
        {
            lock (_lock)
            {
                string json = JsonSerializer.Serialize(_sessions, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(_dbPath, json);
            }
        }

        public static void MigratePaths(string oldPrefix, string newPrefix)
        {
            if (string.IsNullOrWhiteSpace(oldPrefix) || string.IsNullOrWhiteSpace(newPrefix)) return;

            string dbPath = ResolveDbPath();
            if (!File.Exists(dbPath)) return;

            try
            {
                string json = File.ReadAllText(dbPath);
                var sessions = JsonSerializer.Deserialize<List<ClientSession>>(json) ?? new List<ClientSession>();

                string oldNorm = EnsureTrailingSeparator(oldPrefix);
                string newNorm = EnsureTrailingSeparator(newPrefix);
                bool updated = false;

                foreach (var session in sessions)
                {
                    if (!string.IsNullOrWhiteSpace(session.PhotoPath) &&
                        session.PhotoPath.StartsWith(oldNorm, StringComparison.OrdinalIgnoreCase))
                    {
                        session.PhotoPath = newNorm + session.PhotoPath.Substring(oldNorm.Length);
                        updated = true;
                    }
                }

                if (updated)
                {
                    string updatedJson = JsonSerializer.Serialize(sessions, new JsonSerializerOptions { WriteIndented = true });
                    File.WriteAllText(dbPath, updatedJson);
                }
            }
            catch
            {
                // ignore migration errors
            }
        }

        private static string EnsureTrailingSeparator(string path)
        {
            if (path.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)) return path;
            return path + Path.DirectorySeparatorChar;
        }
    }
}
