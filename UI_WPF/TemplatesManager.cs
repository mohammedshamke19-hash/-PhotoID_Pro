using System.Collections.Generic;

namespace UI_WPF
{
    public class PhotoTemplate
    {
        public string Country { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty; // Passport, Visa, ID
        public double WidthMM { get; set; }
        public double HeightMM { get; set; }
        public string BgColor { get; set; } = "White";
        public string? Description { get; set; }

        public string DisplayName => $"{Country} - {Type}";
    }

    public static class TemplatesManager
    {
        public static List<PhotoTemplate> GetTemplates()
        {
            return new List<PhotoTemplate>
            {
                // North America
                new PhotoTemplate { Country = "USA", Type = "Passport & Visa", WidthMM = 51, HeightMM = 51, BgColor = "White", Description = "2x2 inches. Neutral expression." },
                new PhotoTemplate { Country = "Canada", Type = "Passport", WidthMM = 50, HeightMM = 70, BgColor = "White", Description = "Neutral facial expression." },
                new PhotoTemplate { Country = "Canada", Type = "Visa", WidthMM = 35, HeightMM = 45, BgColor = "White" },

                // Europe (Schengen)
                new PhotoTemplate { Country = "Schengen (EU)", Type = "Standard", WidthMM = 35, HeightMM = 45, BgColor = "Light Grey", Description = "Common for France, Germany, Italy, Spain." },
                new PhotoTemplate { Country = "UK", Type = "Passport", WidthMM = 35, HeightMM = 45, BgColor = "Light Grey", Description = "Cream or light grey background." },
                new PhotoTemplate { Country = "Turkey", Type = "Biometric", WidthMM = 50, HeightMM = 60, BgColor = "White" },

                // Middle East
                new PhotoTemplate { Country = "Saudi Arabia", Type = "Passport", WidthMM = 40, HeightMM = 60, BgColor = "White", Description = "White background." },
                new PhotoTemplate { Country = "UAE", Type = "ID & Passport", WidthMM = 40, HeightMM = 60, BgColor = "Light Grey" },
                new PhotoTemplate { Country = "Kuwait", Type = "Civil ID", WidthMM = 40, HeightMM = 60, BgColor = "Blue" },
                new PhotoTemplate { Country = "Egypt", Type = "Passport", WidthMM = 40, HeightMM = 60, BgColor = "White" },
                new PhotoTemplate { Country = "Qatar", Type = "Passport", WidthMM = 38, HeightMM = 48, BgColor = "Blue" },

                // Asia
                new PhotoTemplate { Country = "China", Type = "Visa", WidthMM = 33, HeightMM = 48, BgColor = "White" },
                new PhotoTemplate { Country = "India", Type = "Passport", WidthMM = 35, HeightMM = 35, BgColor = "White" },
                new PhotoTemplate { Country = "Japan", Type = "Passport", WidthMM = 35, HeightMM = 45, BgColor = "White" },
                new PhotoTemplate { Country = "Philippines", Type = "Passport", WidthMM = 35, HeightMM = 45, BgColor = "Royal Blue" },

                // Oceania
                new PhotoTemplate { Country = "Australia", Type = "Passport", WidthMM = 35, HeightMM = 45, BgColor = "Light Grey" }
            };
        }
    }
}
