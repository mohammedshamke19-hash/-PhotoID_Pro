using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Serilog;
using UI_WPF.Models;

namespace UI_WPF.Services
{
    /// <summary>
    /// خدمة إدارة البدلات الرقمية
    /// Digital Suits Management Service
    /// </summary>
    public class DigitalSuitService
    {
        private readonly ILogger _logger = Log.ForContext<DigitalSuitService>();
        private readonly string _suitsDirectoryPath;
        private readonly Dictionary<Guid, SKBitmap> _suitBitmapCache = new();
        private readonly Dictionary<Guid, SKBitmap> _thumbnailCache = new();

        /// <summary>مجموعة جميع البدلات المتاحة / All Available Suits</summary>
        public ObservableCollection<DigitalSuit> AllSuits { get; } = new();

        /// <summary>البدلات الرجالية / Men's Suits</summary>
        public IEnumerable<DigitalSuit> MenSuits => AllSuits.Where(s => s.Category == SuitCategory.Men);

        /// <summary>البدلات النسائية / Women's Suits</summary>
        public IEnumerable<DigitalSuit> WomenSuits => AllSuits.Where(s => s.Category == SuitCategory.Women);

        public DigitalSuitService(string assetsDirectory = "Assets/Suits")
        {
            _suitsDirectoryPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, assetsDirectory);
            _logger.Information("تم تهيئة خدمة البدلات في: {SuitsPath}", _suitsDirectoryPath);
        }

        /// <summary>
        /// تحميل جميع البدلات من المجلد
        /// Load All Suits
        /// </summary>
        public async Task LoadAllSuitsAsync()
        {
            await Task.Run(() =>
            {
                try
                {
                    AllSuits.Clear();

                    if (!Directory.Exists(_suitsDirectoryPath))
                    {
                        Directory.CreateDirectory(_suitsDirectoryPath);
                        _logger.Warning("تم إنشاء مجلد البدلات الفارغ جديد");
                    }
                    else
                    {
                        // تحميل البدلات الرجالية
                        LoadSuitsFromCategory(
                            Path.Combine(_suitsDirectoryPath, "Men"),
                            SuitCategory.Men);

                        // تحميل البدلات النسائية
                        LoadSuitsFromCategory(
                            Path.Combine(_suitsDirectoryPath, "Women"),
                            SuitCategory.Women);

                        // تحميل البدلات الأخرى
                        LoadSuitsFromCategory(
                            Path.Combine(_suitsDirectoryPath, "Formal"),
                            SuitCategory.Formal);

                        _logger.Information("تم تحميل {Count} بدلة بنجاح", AllSuits.Count);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, "خطأ في تحميل البدلات");
                }
            });
        }

        /// <summary>
        /// تحميل البدلات من فئة معينة
        /// Load Suits from Category
        /// </summary>
        private void LoadSuitsFromCategory(string categoryPath, SuitCategory category)
        {
            if (!Directory.Exists(categoryPath))
                return;

            var files = Directory.GetFiles(categoryPath, "*.webp")
                .Concat(Directory.GetFiles(categoryPath, "*.png"));

            foreach (var filePath in files)
            {
                try
                {
                    var suit = CreateSuitFromFile(filePath, category);
                    if (suit != null)
                        AllSuits.Add(suit);
                }
                catch (Exception ex)
                {
                    _logger.Warning(ex, "لا يمكن تحميل البدلة: {FilePath}", filePath);
                }
            }
        }

        /// <summary>
        /// إنشاء بدلة من ملف
        /// Create Suit from File
        /// </summary>
        private DigitalSuit? CreateSuitFromFile(string filePath, SuitCategory category)
        {
            if (!File.Exists(filePath))
                return null;

            var fileName = Path.GetFileNameWithoutExtension(filePath);
            var thumbnailPath = Path.Combine(
                Path.GetDirectoryName(filePath) ?? "",
                "Thumbnails",
                Path.GetFileName(filePath));

            return new DigitalSuit
            {
                Name = fileName,
                Category = category,
                FullSuitPath = filePath,
                ThumbnailPath = thumbnailPath,
                IsAvailable = File.Exists(filePath)
            };
        }

        /// <summary>
        /// تحميل صورة البدلة الكاملة
        /// Load Full Suit Bitmap
        /// </summary>
        public async Task<SKBitmap?> LoadSuitBitmapAsync(DigitalSuit suit)
        {
            return await Task.Run(() =>
            {
                try
                {
                    // التحقق من الكاش أولاً
                    if (_suitBitmapCache.TryGetValue(suit.Id, out var cached))
                        return cached;

                    if (!File.Exists(suit.FullSuitPath))
                    {
                        _logger.Warning("ملف البدلة غير موجود: {Path}", suit.FullSuitPath);
                        return null;
                    }

                    var bitmap = SKBitmap.Decode(suit.FullSuitPath);
                    _suitBitmapCache[suit.Id] = bitmap;

                    _logger.Information("تم تحميل البدلة: {Name} ({Size}x{Size})",
                        suit.Name, bitmap?.Width, bitmap?.Height);

                    return bitmap;
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, "خطأ في تحميل صورة البدلة: {Name}", suit.Name);
                    return null;
                }
            });
        }

        /// <summary>
        /// تحميل صورة البدلة المصغرة
        /// Load Thumbnail Bitmap
        /// </summary>
        public async Task<SKBitmap?> LoadThumbnailAsync(DigitalSuit suit)
        {
            return await Task.Run(() =>
            {
                try
                {
                    // التحقق من الكاش
                    if (_thumbnailCache.TryGetValue(suit.Id, out var cached))
                        return cached;

                    // التحقق من وجود صورة مصغرة محفوظة مسبقاً
                    if (File.Exists(suit.ThumbnailPath))
                    {
                        var thumbnail = SKBitmap.Decode(suit.ThumbnailPath);
                        _thumbnailCache[suit.Id] = thumbnail;
                        return thumbnail;
                    }

                    // إنشاء صورة مصغرة من الصورة الكاملة
                    if (!File.Exists(suit.FullSuitPath))
                        return null;

                    var fullBitmap = SKBitmap.Decode(suit.FullSuitPath);
                    if (fullBitmap == null)
                        return null;

                    // تقليل الحجم إلى 100x100
                    var info = new SKImageInfo(100, 100, SKColorType.Rgba8888);
                    var thumbnail2 = new SKBitmap(info);

                    using (var canvas = new SKCanvas(thumbnail2))
                    using (var paint = new SKPaint { FilterQuality = SKFilterQuality.High })
                    {
                        var destRect = new SKRect(0, 0, 100, 100);
                        canvas.DrawBitmap(fullBitmap, destRect, paint);
                    }

                    fullBitmap.Dispose();
                    _thumbnailCache[suit.Id] = thumbnail2;

                    return thumbnail2;
                }
                catch (Exception ex)
                {
                    _logger.Warning(ex, "خطأ في تحميل صورة البدلة المصغرة: {Name}", suit.Name);
                    return null;
                }
            });
        }

        /// <summary>
        /// البحث عن بدلات بناءً على الكلمات المفتاحية
        /// Search Suits
        /// </summary>
        public IEnumerable<DigitalSuit> SearchSuits(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
                return AllSuits;

            var lowerQuery = query.ToLower();
            return AllSuits.Where(s =>
                s.Name.ToLower().Contains(lowerQuery) ||
                s.Description.ToLower().Contains(lowerQuery) ||
                s.Tags.Any(t => t.ToLower().Contains(lowerQuery)));
        }

        /// <summary>
        /// تصفية البدلات حسب الفئة
        /// Filter by Category
        /// </summary>
        public IEnumerable<DigitalSuit> FilterByCategory(SuitCategory category)
        {
            return AllSuits.Where(s => s.Category == category);
        }

        /// <summary>
        /// إضافة بدلة جديدة
        /// Add New Suit
        /// </summary>
        public async Task<bool> AddSuitAsync(DigitalSuit suit, string sourceFilePath)
        {
            return await Task.Run(() =>
            {
                try
                {
                    if (!File.Exists(sourceFilePath))
                    {
                        _logger.Warning("ملف المصدر غير موجود: {Path}", sourceFilePath);
                        return false;
                    }

                    // تحديد مسار الحفظ
                    string categoryFolder = suit.Category switch
                    {
                        SuitCategory.Men => "Men",
                        SuitCategory.Women => "Women",
                        SuitCategory.Formal => "Formal",
                        SuitCategory.Costume => "Costume",
                        _ => "Other"
                    };

                    var targetDirectory = Path.Combine(_suitsDirectoryPath, categoryFolder);
                    Directory.CreateDirectory(targetDirectory);

                    var targetPath = Path.Combine(targetDirectory, 
                        Path.GetFileName(sourceFilePath));

                    // نسخ الملف
                    File.Copy(sourceFilePath, targetPath, overwrite: true);
                    suit.FullSuitPath = targetPath;

                    AllSuits.Add(suit);
                    _logger.Information("تم إضافة بدلة جديدة: {Name}", suit.Name);

                    return true;
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, "خطأ في إضافة بدلة جديدة");
                    return false;
                }
            });
        }

        /// <summary>
        /// حذف بدلة
        /// Delete Suit
        /// </summary>
        public async Task<bool> DeleteSuitAsync(DigitalSuit suit)
        {
            return await Task.Run(() =>
            {
                try
                {
                    // حذف من الكاش
                    if (_suitBitmapCache.TryGetValue(suit.Id, out var bitmap))
                    {
                        bitmap.Dispose();
                        _suitBitmapCache.Remove(suit.Id);
                    }

                    if (_thumbnailCache.TryGetValue(suit.Id, out var thumbnail))
                    {
                        thumbnail.Dispose();
                        _thumbnailCache.Remove(suit.Id);
                    }

                    // حذف الملف
                    if (File.Exists(suit.FullSuitPath))
                        File.Delete(suit.FullSuitPath);

                    AllSuits.Remove(suit);
                    _logger.Information("تم حذف البدلة: {Name}", suit.Name);

                    return true;
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, "خطأ في حذف البدلة");
                    return false;
                }
            });
        }

        /// <summary>
        /// حساب استهلاك الذاكرة
        /// Get Memory Usage
        /// </summary>
        public long GetMemoryUsage()
        {
            long totalBytes = 0;
            foreach (var bitmap in _suitBitmapCache.Values)
                totalBytes += bitmap?.ByteCount ?? 0;
            foreach (var bitmap in _thumbnailCache.Values)
                totalBytes += bitmap?.ByteCount ?? 0;
            return totalBytes / (1024 * 1024); // MB
        }

        /// <summary>
        /// تحرير الموارد
        /// Dispose & Clear Cache
        /// </summary>
        public void Dispose()
        {
            foreach (var bitmap in _suitBitmapCache.Values)
                bitmap?.Dispose();
            _suitBitmapCache.Clear();

            foreach (var bitmap in _thumbnailCache.Values)
                bitmap?.Dispose();
            _thumbnailCache.Clear();

            _logger.Information("تم تحرير موارد خدمة البدلات");
        }
    }
}
