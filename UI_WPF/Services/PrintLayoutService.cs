using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Serilog;

namespace UI_WPF.Services;

/// <summary>
/// خدمة إنشاء قوالب الطباعة بـ QuestPDF.
/// ترتب صور الهوية في صفحة واحدة بدقة 300 DPI جاهزة للطباعة.
/// </summary>
public sealed class PrintLayoutService
{
    static PrintLayoutService()
    {
        // QuestPDF Community License (required for open-source / personal use)
        QuestPDF.Settings.License = LicenseType.Community;
    }

    /// <summary>
    /// إنشاء ملف PDF يحتوي على صور الهوية مرتبة في شبكة.
    /// </summary>
    /// <param name="imageBytes">بايتات الصورة (PNG/JPEG)</param>
    /// <param name="settings">إعدادات التخطيط</param>
    /// <param name="outputPath">مسار ملف PDF الناتج</param>
    /// <param name="ct">رمز الإلغاء</param>
    public async Task GeneratePdfAsync(
        byte[] imageBytes,
        PrintLayoutSettings settings,
        string outputPath,
        CancellationToken ct = default)
    {
        await Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                var doc = Document.Create(container =>
                {
                    container.Page(page =>
                    {
                        // Page size
                        var pageSize = settings.PaperSize switch
                        {
                            PaperType.A4 => PageSizes.A4,
                            PaperType.A5 => PageSizes.A5,
                            PaperType.Letter => PageSizes.Letter,
                            PaperType._4x6 => new PageSize(4f, 6f, Unit.Inch),
                            _ => PageSizes.A4
                        };

                        page.Size(pageSize);
                        page.Margin(settings.MarginMm, Unit.Millimetre);

                        if (settings.ShowBorder)
                        {
                            page.PageColor(Colors.White);
                        }

                        page.Content().Column(col =>
                        {
                            // Calculate photo dimensions in points (1 inch = 72 points)
                            float photoWidthMm = settings.PhotoWidthMm;
                            float photoHeightMm = settings.PhotoHeightMm;
                            float gapMm = settings.GapMm;

                            for (int row = 0; row < settings.Rows; row++)
                            {
                                if (row > 0)
                                    col.Item().Height(gapMm, Unit.Millimetre);

                                col.Item().Row(r =>
                                {
                                    for (int c = 0; c < settings.Columns; c++)
                                    {
                                        if (c > 0)
                                            r.ConstantItem(gapMm, Unit.Millimetre);

                                        r.ConstantItem(photoWidthMm, Unit.Millimetre)
                                         .Height(photoHeightMm, Unit.Millimetre)
                                         .Border(settings.ShowCutLines ? 0.3f : 0)
                                         .BorderColor(Colors.Grey.Lighten2)
                                         .Image(imageBytes)
                                         .FitArea();
                                    }
                                });
                            }
                        });

                        // Footer with info
                        if (settings.ShowInfo)
                        {
                            page.Footer()
                                .AlignCenter()
                                .Text(text =>
                                {
                                    text.Span($"{settings.PhotoWidthMm}×{settings.PhotoHeightMm}mm")
                                        .FontSize(7).FontColor(Colors.Grey.Medium);
                                    text.Span($" | {settings.Rows}×{settings.Columns} = {settings.TotalPhotos}")
                                        .FontSize(7).FontColor(Colors.Grey.Medium);
                                    text.Span(" | PhotoID Pro")
                                        .FontSize(7).FontColor(Colors.Grey.Lighten1);
                                });
                        }
                    });
                });

                // Generate PDF
                doc.GeneratePdf(outputPath);

                Log.Information("[Print] PDF generated: {Path} ({Rows}x{Cols}={Total})",
                    outputPath, settings.Rows, settings.Columns, settings.TotalPhotos);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "[Print] PDF generation failed");
                throw;
            }
        }, ct);
    }

    /// <summary>
    /// إنشاء PDF وإرجاع البايتات (بدون حفظ في ملف).
    /// </summary>
    public async Task<byte[]> GeneratePdfBytesAsync(
        byte[] imageBytes,
        PrintLayoutSettings settings,
        CancellationToken ct = default)
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"photoid_{Guid.NewGuid():N}.pdf");
        try
        {
            await GeneratePdfAsync(imageBytes, settings, tempPath, ct);
            return await File.ReadAllBytesAsync(tempPath, ct);
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }
}

#region Models

/// <summary>نوع الورق</summary>
public enum PaperType
{
    A4,
    A5,
    Letter,
    _4x6
}

/// <summary>قوالب صور الهوية الجاهزة</summary>
public enum PhotoPreset
{
    /// <summary>3.5×4.5 سم — جواز سفر عراقي / عربي</summary>
    Passport_35x45,
    /// <summary>5.1×5.1 سم — ICAO جواز دولي</summary>
    ICAO_51x51,
    /// <summary>2×2 إنش — فيزا أمريكية</summary>
    US_2x2,
    /// <summary>3×4 سم — هوية وطنية</summary>
    ID_30x40,
    /// <summary>مخصص</summary>
    Custom
}

/// <summary>إعدادات تخطيط الطباعة</summary>
public class PrintLayoutSettings
{
    /// <summary>نوع الورق</summary>
    public PaperType PaperSize { get; set; } = PaperType.A4;

    /// <summary>عرض الصورة بالمليمتر</summary>
    public float PhotoWidthMm { get; set; } = 35f;

    /// <summary>ارتفاع الصورة بالمليمتر</summary>
    public float PhotoHeightMm { get; set; } = 45f;

    /// <summary>عدد الأعمدة</summary>
    public int Columns { get; set; } = 4;

    /// <summary>عدد الصفوف</summary>
    public int Rows { get; set; } = 2;

    /// <summary>المسافة بين الصور بالمليمتر</summary>
    public float GapMm { get; set; } = 2f;

    /// <summary>هامش الصفحة بالمليمتر</summary>
    public float MarginMm { get; set; } = 10f;

    /// <summary>عرض خطوط القطع</summary>
    public bool ShowCutLines { get; set; } = true;

    /// <summary>عرض حدود الصفحة</summary>
    public bool ShowBorder { get; set; } = true;

    /// <summary>عرض معلومات أسفل الصفحة</summary>
    public bool ShowInfo { get; set; } = true;

    /// <summary>إجمالي عدد الصور</summary>
    public int TotalPhotos => Rows * Columns;

    /// <summary>قوالب جاهزة</summary>
    public static PrintLayoutSettings FromPreset(PhotoPreset preset, PaperType paper = PaperType.A4)
    {
        var s = new PrintLayoutSettings { PaperSize = paper };

        switch (preset)
        {
            case PhotoPreset.Passport_35x45:
                s.PhotoWidthMm = 35f;
                s.PhotoHeightMm = 45f;
                s.Columns = 4;
                s.Rows = 2; // 8 photos on A4
                break;

            case PhotoPreset.ICAO_51x51:
                s.PhotoWidthMm = 51f;
                s.PhotoHeightMm = 51f;
                s.Columns = 3;
                s.Rows = 4; // 12 photos on A4
                break;

            case PhotoPreset.US_2x2:
                s.PhotoWidthMm = 50.8f; // 2 inches
                s.PhotoHeightMm = 50.8f;
                s.Columns = 3;
                s.Rows = 4;
                break;

            case PhotoPreset.ID_30x40:
                s.PhotoWidthMm = 30f;
                s.PhotoHeightMm = 40f;
                s.Columns = 5;
                s.Rows = 2; // 10 photos on A4
                break;

            default:
                break;
        }

        return s;
    }
}

#endregion
