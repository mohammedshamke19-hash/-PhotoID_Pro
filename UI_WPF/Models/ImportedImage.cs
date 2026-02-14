using System.Windows.Media.Imaging;

namespace UI_WPF.Models
{
    public class ImportedImage
    {
        public string FilePath { get; set; } = string.Empty;
        public BitmapSource? Thumbnail { get; set; }
        public string FileName => System.IO.Path.GetFileName(FilePath);
    }
}
