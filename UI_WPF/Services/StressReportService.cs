using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace UI_WPF.Services
{
    public class StressSample
    {
        public DateTime Time { get; set; }
        public int QueueLength { get; set; }
        public long DroppedTasks { get; set; }
        public long MemoryMb { get; set; }
        public double CpuPercent { get; set; }
        public long WorkingSetMb { get; set; }
        public long PrivateMb { get; set; }
        public double GpuPercent { get; set; }
    }

    public static class StressReportService
    {
        public static string SaveReport(IEnumerable<StressSample> samples)
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string folder = Path.Combine(appData, "PhotoID_Pro", "reports");
            Directory.CreateDirectory(folder);

            string path = Path.Combine(folder, $"stress_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
            var sb = new StringBuilder();
            sb.AppendLine("time,queue,dropped,mem_mb,cpu_pct,ws_mb,private_mb,gpu_pct");
            foreach (var s in samples)
            {
                sb.AppendLine($"{s.Time:O},{s.QueueLength},{s.DroppedTasks},{s.MemoryMb},{s.CpuPercent:F1},{s.WorkingSetMb},{s.PrivateMb},{s.GpuPercent:F1}");
            }

            File.WriteAllText(path, sb.ToString());
            return path;
        }
    }
}
