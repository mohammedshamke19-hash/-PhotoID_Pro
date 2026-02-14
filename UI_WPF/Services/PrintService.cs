using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace UI_WPF.Services
{
    public class PrintLayout
    {
        public string Name { get; set; } = string.Empty;
        public double PaperWidthInch { get; set; }
        public double PaperHeightInch { get; set; }
        public int Columns { get; set; }
        public int Rows { get; set; }
        public double PhotoWidthInch { get; set; }
        public double PhotoHeightInch { get; set; }
        public double MarginInch { get; set; } = 0.1;
    }

    public class PrintService
    {
        private const double DPI = 96.0; // WPF Default DPI

        public List<PrintLayout> GetLayoutsForTemplate(double photoWidthMM, double photoHeightMM)
        {
            // Convert MM to Inch
            double pW = photoWidthMM / 25.4;
            double pH = photoHeightMM / 25.4;
            
            var layouts = new List<PrintLayout>();

            // 1. 4x6 Landscape Grid
            var layout4x6 = CalculateBestFit(4, 6, pW, pH);
            if(layout4x6 != null) { layout4x6.Name = $"4x6 inch (Best Fit: {layout4x6.Columns * layout4x6.Rows})"; layouts.Add(layout4x6); }

            // 2. A4 Grid
            var layoutA4 = CalculateBestFit(8.27, 11.69, pW, pH); // A4
            if(layoutA4 != null) { layoutA4.Name = $"A4 Sheet (Best Fit: {layoutA4.Columns * layoutA4.Rows})"; layouts.Add(layoutA4); }

            return layouts;
        }

        private PrintLayout? CalculateBestFit(double paperW, double paperH, double photoW, double photoH)
        {
            double margin = 0.2; // Safe internal print margin
            
            // Try Standard Orientation
            int cols = (int)((paperW - 2 * margin) / (photoW + 0.05)); // 0.05 gap
            int rows = (int)((paperH - 2 * margin) / (photoH + 0.05));

            // Try Rotated Orientation (Fit more?)
            int colsR = (int)((paperW - 2 * margin) / (photoH + 0.05));
            int rowsR = (int)((paperH - 2 * margin) / (photoW + 0.05));

            int countStandard = cols * rows;
            int countRotated = colsR * rowsR;

            if (countStandard == 0 && countRotated == 0) return null; // Too big

            if (countRotated > countStandard)
            {
                // Return rotated config (swap photo dims effectively or rotate logic)
                // For simplicity, we'll assume we rotate the photo content, but keep layout 'rows/cols' mapped to paper
                // But actually, it's easier to just return the standard max count one for this demo
                // We will stick to standard for now to keep implementation simple safe.
            }

            return new PrintLayout
            {
                PaperWidthInch = paperW,
                PaperHeightInch = paperH,
                Columns = cols,
                Rows = rows,
                PhotoWidthInch = photoW,
                PhotoHeightInch = photoH
            };
        }

        public FixedDocument GeneratePrintDocument(ImageSource photo, PrintLayout layout)
        {
            FixedDocument doc = new FixedDocument();
            PageContent pageContent = new PageContent();
            FixedPage fixedPage = new FixedPage();

            double paperWidthPx = layout.PaperWidthInch * DPI;
            double paperHeightPx = layout.PaperHeightInch * DPI;
            double photoWidthPx = layout.PhotoWidthInch * DPI;
            double photoHeightPx = layout.PhotoHeightInch * DPI;
            double marginPx = layout.MarginInch * DPI;
            double gapPx = 0.05 * DPI; // Small gap between photos

            fixedPage.Width = paperWidthPx;
            fixedPage.Height = paperHeightPx;
            fixedPage.Background = Brushes.White;

            // Draw Photos
            for (int r = 0; r < layout.Rows; r++)
            {
                for (int c = 0; c < layout.Columns; c++)
                {
                    Image img = new Image();
                    img.Source = photo;
                    img.Width = photoWidthPx;
                    img.Height = photoHeightPx;
                    img.Stretch = Stretch.UniformToFill;

                    // Calc Position (Centered Grid)
                    double totalGridW = (layout.Columns * photoWidthPx) + ((layout.Columns - 1) * gapPx);
                    double totalGridH = (layout.Rows * photoHeightPx) + ((layout.Rows - 1) * gapPx);
                    
                    double startX = (paperWidthPx - totalGridW) / 2;
                    double startY = (paperHeightPx - totalGridH) / 2;

                    double x = startX + c * (photoWidthPx + gapPx);
                    double y = startY + r * (photoHeightPx + gapPx);

                    FixedPage.SetLeft(img, x);
                    FixedPage.SetTop(img, y);
                    
                    // Add Cut Marks (Optional Borders)
                    Border border = new Border();
                    border.BorderBrush = Brushes.LightGray;
                    border.BorderThickness = new Thickness(1);
                    border.Width = photoWidthPx;
                    border.Height = photoHeightPx;
                    border.Child = img;

                    FixedPage.SetLeft(border, x);
                    FixedPage.SetTop(border, y);

                    fixedPage.Children.Add(border);
                }
            }

            // Branding / Date
            TextBlock txtInfo = new TextBlock();
            txtInfo.Text = $"PhotoID Pro - {DateTime.Now:yyyy-MM-dd}";
            txtInfo.FontSize = 8;
            txtInfo.Foreground = Brushes.Gray;
            FixedPage.SetLeft(txtInfo, 10);
            FixedPage.SetTop(txtInfo, paperHeightPx - 20);
            fixedPage.Children.Add(txtInfo);

            ((System.Windows.Markup.IAddChild)pageContent).AddChild(fixedPage);
            doc.Pages.Add(pageContent);
            return doc;
        }
        
        public void Print(FixedDocument doc)
        {
            PrintDialog pd = new PrintDialog();
            if (pd.ShowDialog() == true)
            {
                pd.PrintDocument(doc.DocumentPaginator, "PhotoID Pro Job");
            }
        }
    }
}
