using System;
using System.Linq;
using System.Windows;
using System.Globalization;
using System.Threading;

namespace UI_WPF.Services
{
    public static class LocalizationService
    {
        public static event EventHandler? LanguageChanged;

        public static void SetLanguage(string cultureCode)
        {
            var dict = new ResourceDictionary();
            switch (cultureCode)
            {
                case "ar-SA":
                    dict.Source = new Uri("Resources/Strings.ar-SA.xaml", UriKind.Relative);
                    break;
                case "en-US":
                default:
                    dict.Source = new Uri("Resources/Strings.en-US.xaml", UriKind.Relative);
                    break;
            }

            // Remove old dictionary
            var oldDict = Application.Current.Resources.MergedDictionaries
                .FirstOrDefault(d => d.Source != null && d.Source.OriginalString.Contains("Strings."));
            
            if (oldDict != null)
            {
                Application.Current.Resources.MergedDictionaries.Remove(oldDict);
            }

            // Add new dictionary
            Application.Current.Resources.MergedDictionaries.Add(dict);

            // Set FlowDirection
            bool isRtl = cultureCode == "ar-SA";
            var flowDirection = isRtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            
            // Apply FlowDirection to all Open Windows
            foreach (Window window in Application.Current.Windows)
            {
                window.FlowDirection = flowDirection;
            }

            // Persist setting (Optional: could serve as a global state)
            Thread.CurrentThread.CurrentUICulture = new CultureInfo(cultureCode);

            LanguageChanged?.Invoke(null, EventArgs.Empty);
        }
    }
}
