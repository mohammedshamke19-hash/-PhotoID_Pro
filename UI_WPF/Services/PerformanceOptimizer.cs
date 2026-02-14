using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Serilog;

namespace UI_WPF.Services
{
    /// <summary>
    /// مُحسّن الأداء والذاكرة
    /// Performance and Memory Optimizer
    /// </summary>
    public class PerformanceOptimizer
    {
        private readonly ILogger _logger = Log.ForContext<PerformanceOptimizer>();
        private readonly Stopwatch _stopwatch = new();
        private Dictionary<string, PerformanceMetric> _metrics = new();

        /// <summary>معلومات الأداء / Performance Metrics</summary>
        public class PerformanceMetric
        {
            public string Name { get; set; } = "";
            public long TotalTicks { get; set; }
            public int ExecutionCount { get; set; }
            public long PeakMemory { get; set; }
            public long AverageMemory { get; set; }

            public double AverageMs => (TotalTicks / (double)ExecutionCount) / (Stopwatch.Frequency / 1000d);
        }

        /// <summary>
        /// بدء قياس الأداء
        /// Start Performance Measurement
        /// </summary>
        public void StartMeasurement(string operationName)
        {
            _stopwatch.Restart();
            GC.Collect(0, GCCollectionMode.Optimized);
        }

        /// <summary>
        /// إنهاء قياس الأداء
        /// End Performance Measurement
        /// </summary>
        public void EndMeasurement(string operationName)
        {
            _stopwatch.Stop();

            if (!_metrics.ContainsKey(operationName))
            {
                _metrics[operationName] = new PerformanceMetric { Name = operationName };
            }

            var metric = _metrics[operationName];
            metric.TotalTicks += _stopwatch.ElapsedTicks;
            metric.ExecutionCount++;
            metric.AverageMemory = GC.GetTotalMemory(false) / (1024 * 1024); // MB

            _logger.Debug($"✓ {operationName}: {_stopwatch.ElapsedMilliseconds}ms | الذاكرة: {metric.AverageMemory}MB");
        }

        /// <summary>
        /// الحصول على تقرير الأداء
        /// Get Performance Report
        /// </summary>
        public string GetPerformanceReport()
        {
            var report = "\n=== تقرير الأداء ===\n";

            foreach (var metric in _metrics.Values.OrderByDescending(m => m.TotalTicks))
            {
                report += $"📊 {metric.Name}:\n";
                report += $"   - الوقت المرجح: {metric.AverageMs:F2}ms\n";
                report += $"   - عدد التنفيذ: {metric.ExecutionCount}\n";
                report += $"   - الذاكرة: {metric.AverageMemory}MB\n";
            }

            return report;
        }

        /// <summary>
        /// الحصول على إحصائيات الذاكرة
        /// Get Memory Statistics
        /// </summary>
        public MemoryStatistics GetMemoryStatistics()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();

            var totalMemory = GC.GetTotalMemory(true) / (1024 * 1024); // MB
            var managedMemory = GC.GetTotalMemory(false) / (1024 * 1024); // MB

            return new MemoryStatistics
            {
                TotalMemory = totalMemory,
                ManagedMemory = managedMemory,
                Gen0Collections = GC.CollectionCount(0),
                Gen1Collections = GC.CollectionCount(1),
                Gen2Collections = GC.CollectionCount(2)
            };
        }

        /// <summary>
        /// تطبيق جمع الذاكرة العدوانية
        /// Force Aggressive Garbage Collection
        /// </summary>
        public void OptimizeMemory()
        {
            _logger.Information("تحسين الذاكرة...");

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            var stats = GetMemoryStatistics();
            _logger.Information($"✓ تم تحرير الذاكرة: {stats.TotalMemory}MB المتبقية");
        }

        /// <summary>
        /// مسح البيانات المراقبة
        /// Clear Tracked Metrics
        /// </summary>
        public void Clear()
        {
            _metrics.Clear();
        }

        /// <summary>
        /// الحصول على أبطأ 5 عمليات
        /// Get Top 5 Slowest Operations
        /// </summary>
        public List<PerformanceMetric> GetSlowestOperations(int count = 5)
        {
            return _metrics.Values
                .OrderByDescending(m => m.AverageMs)
                .Take(count)
                .ToList();
        }
    }

    /// <summary>
    /// إحصائيات الذاكرة
    /// Memory Statistics
    /// </summary>
    public class MemoryStatistics
    {
        /// <summary>إجمالي الذاكرة (MB) / Total Memory (MB)</summary>
        public long TotalMemory { get; set; }

        /// <summary>الذاكرة المُدارة (MB) / Managed Memory (MB)</summary>
        public long ManagedMemory { get; set; }

        /// <summary>عدد جمع Gen0 / Gen0 Collections</summary>
        public int Gen0Collections { get; set; }

        /// <summary>عدد جمع Gen1 / Gen1 Collections</summary>
        public int Gen1Collections { get; set; }

        /// <summary>عدد جمع Gen2 / Gen2 Collections</summary>
        public int Gen2Collections { get; set; }

        public override string ToString()
        {
            return $"الذاكرة: {TotalMemory}MB | GC: Gen0={Gen0Collections}, Gen1={Gen1Collections}, Gen2={Gen2Collections}";
        }
    }

    /// <summary>
    /// محسِّب حجم الموارد
    /// Resource Size Calculator
    /// </summary>
    public class ResourceSizeCalculator
    {
        /// <summary>
        /// حساب حجم الطبقة بالـ MB
        /// Calculate Layer Size in MB
        /// </summary>
        public static double GetLayerSize(Models.PhotoLayer layer)
        {
            long bytes = 0;

            if (layer.ImageData != null)
            {
                bytes += layer.ImageData.ByteCount;
            }

            if (layer.Mask?.MaskImage != null)
            {
                bytes += layer.Mask.MaskImage.ByteCount;
            }

            return bytes / (1024.0 * 1024.0);
        }

        /// <summary>
        /// حساب حجم المشروع الكامل بالـ MB
        /// Calculate Total Project Size in MB
        /// </summary>
        public static double GetProjectSize(Models.LayeredComposition composition)
        {
            double totalSize = 0;
            foreach (var layer in composition.Layers)
            {
                totalSize += GetLayerSize(layer);
            }
            return totalSize;
        }

        /// <summary>
        /// الحصول على نص حجم الملف المُقروء
        /// Get Human-Readable File Size
        /// </summary>
        public static string FormatBytes(long bytes)
        {
            string[] sizes = { "B", "KB", "MB", "GB" };
            double length = bytes;
            int order = 0;

            while (length >= 1024 && order < sizes.Length - 1)
            {
                order++;
                length = length / 1024;
            }

            return $"{length:0.##} {sizes[order]}";
        }
    }
}
