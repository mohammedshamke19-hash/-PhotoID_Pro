using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media.Imaging;
using UI_WPF.Security;

namespace UI_WPF.Services
{
    public class CacheEntry
    {
        public string FilePath { get; set; } = string.Empty;
        public BitmapSource? Preview { get; set; } // Low-Res (e.g. 512px)
        public BitmapSource? WorkingCopy { get; set; } // Mid-Res (e.g. 2048px) or Original Decoded
        public byte[]? RawBytes { get; set; } // Decrypted original bytes (for processing)
        public DateTime LastAccess { get; set; }
    }

    public static class ImageCacheService
    {
        // Thread-safe MRU-like dictionary with memory cap
        private static readonly Dictionary<string, CacheEntry> _cache = new Dictionary<string, CacheEntry>();
        private static readonly object _lock = new object();
        private const int MAX_CACHE_SIZE = 20; // Keep last 20 images
        private const long MAX_CACHE_BYTES = 300L * 1024L * 1024L; // 300 MB cap

        public static void Clear()
        {
            lock (_lock)
            {
                _cache.Clear();
            }
        }

        public static CacheEntry? GetImage(string filePath, bool keepRawBytes = false)
        {
            lock (_lock)
            {
                if (_cache.ContainsKey(filePath))
                {
                    _cache[filePath].LastAccess = DateTime.Now;
                    return _cache[filePath];
                }
            }

            // Load, Decrypt, and Cache (outside lock)
            return LoadAndCache(filePath, keepRawBytes);
        }

        private static CacheEntry? LoadAndCache(string filePath, bool keepRawBytes)
        {
            try
            {
                if (!File.Exists(filePath)) return null;

                // 1. Decrypt (Expensive Op)
                byte[]? decryptedBytes = StorageService.LoadEncryptedImage(filePath);
                if (decryptedBytes == null) return null;

                // 2. Create Bitmap (Full)
                var fullBitmap = CreateBitmap(decryptedBytes);
                
                // 3. Create Preview (Fast resizing)
                var previewBitmap = ResizeBitmap(fullBitmap, 512);

                var entry = new CacheEntry
                {
                    FilePath = filePath,
                    RawBytes = keepRawBytes ? decryptedBytes : null,
                    WorkingCopy = fullBitmap,
                    Preview = previewBitmap,
                    LastAccess = DateTime.Now
                };

                lock (_lock)
                {
                    // Manage Cache Size (count-based)
                    if (_cache.Count >= MAX_CACHE_SIZE)
                    {
                        RemoveOldestEntry_NoLock();
                    }

                    _cache[filePath] = entry;

                    // Manage Cache Size (memory-based)
                    TrimToMemoryBudget_NoLock();
                }
                return entry;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Cache Error: {ex.Message}");
                return null;
            }
        }

        public static void ReleaseRawBytes(string filePath)
        {
            lock (_lock)
            {
                if (_cache.TryGetValue(filePath, out var entry))
                {
                    entry.RawBytes = null;
                }
            }
        }

        private static void RemoveOldestEntry_NoLock()
        {
            string? oldestKey = null;
            DateTime oldestTime = DateTime.MaxValue;
            foreach (var kvp in _cache)
            {
                if (kvp.Value.LastAccess < oldestTime)
                {
                    oldestTime = kvp.Value.LastAccess;
                    oldestKey = kvp.Key;
                }
            }
            if (oldestKey != null) _cache.Remove(oldestKey);
        }

        private static void TrimToMemoryBudget_NoLock()
        {
            long total = 0;
            foreach (var kvp in _cache)
            {
                total += EstimateEntryBytes(kvp.Value);
            }

            while (total > MAX_CACHE_BYTES && _cache.Count > 1)
            {
                string? oldestKey = null;
                DateTime oldestTime = DateTime.MaxValue;
                foreach (var kvp in _cache)
                {
                    if (kvp.Value.LastAccess < oldestTime)
                    {
                        oldestTime = kvp.Value.LastAccess;
                        oldestKey = kvp.Key;
                    }
                }
                if (oldestKey == null) break;
                if (_cache.TryGetValue(oldestKey, out var entry))
                {
                    total -= EstimateEntryBytes(entry);
                }
                _cache.Remove(oldestKey);
            }
        }

        private static long EstimateEntryBytes(CacheEntry entry)
        {
            long raw = entry.RawBytes?.LongLength ?? 0;
            long preview = EstimateBitmapBytes(entry.Preview);
            long working = EstimateBitmapBytes(entry.WorkingCopy);
            return raw + preview + working;
        }

        private static long EstimateBitmapBytes(BitmapSource? bitmap)
        {
            if (bitmap == null) return 0;
            int bpp = bitmap.Format.BitsPerPixel;
            if (bpp <= 0) bpp = 32;
            return (long)bitmap.PixelWidth * bitmap.PixelHeight * bpp / 8;
        }

        private static BitmapSource CreateBitmap(byte[] bytes)
        {
            using (var stream = new MemoryStream(bytes))
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.StreamSource = stream;
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze(); // Make thread-safe
                return bitmap;
            }
        }

        private static BitmapSource ResizeBitmap(BitmapSource source, int width)
        {
            double scale = (double)width / source.PixelWidth;
            if (scale >= 1) return source; // Don't upscale

            var transformed = new TransformedBitmap(source, new System.Windows.Media.ScaleTransform(scale, scale));
            transformed.Freeze();
            return transformed;
        }
    }
}
