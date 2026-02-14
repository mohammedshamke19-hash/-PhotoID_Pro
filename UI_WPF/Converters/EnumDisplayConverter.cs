using System;
using System.Globalization;
using System.Windows.Data;
using UI_WPF.Models;

namespace UI_WPF.Converters
{
    /// <summary>
    /// محول لعرض أسماء Enums بالعربية
    /// Converter to display Enum names in Arabic
    /// </summary>
    public class EnumDisplayConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value == null) return string.Empty;

            return value switch
            {
                SuitCategory category => category switch
                {
                    SuitCategory.Men => "رجالي",
                    SuitCategory.Women => "نسائي",
                    SuitCategory.Kids => "أطفال",
                    SuitCategory.Costume => "تنكري",
                    SuitCategory.Formal => "رسمي",
                    _ => value.ToString() ?? string.Empty
                },
                SuitColor color => color switch
                {
                    SuitColor.All => "الكل",
                    SuitColor.Black => "أسود",
                    SuitColor.Blue => "أزرق",
                    SuitColor.Gray => "رمادي",
                    SuitColor.Brown => "بني",
                    SuitColor.White => "أبيض",
                    SuitColor.Other => "أخرى",
                    _ => value.ToString() ?? string.Empty
                },
                SuitStyle style => style switch
                {
                    SuitStyle.All => "الكل",
                    SuitStyle.Classic => "كلاسيكي",
                    SuitStyle.Modern => "حديث",
                    SuitStyle.Formal => "رسمي",
                    SuitStyle.Sporty => "رياضي",
                    SuitStyle.Other => "أخرى",
                    _ => value.ToString() ?? string.Empty
                },
                _ => value.ToString() ?? string.Empty
            };
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
