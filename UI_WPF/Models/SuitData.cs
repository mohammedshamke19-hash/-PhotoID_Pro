using System;
using System.Collections.ObjectModel;

namespace UI_WPF.Models
{
    /// <summary>
    /// نموذج البدلة الرقمية
    /// Digital Suit Data Model
    /// </summary>
    public class DigitalSuit
    {
        /// <summary>معرف فريد / Unique ID</summary>
        public Guid Id { get; } = Guid.NewGuid();

        /// <summary>اسم البدلة / Suit Name</summary>
        public string Name { get; set; } = "Suit";

        /// <summary>الفئة (رجالي/نسائي) / Category</summary>
        public SuitCategory Category { get; set; } = SuitCategory.Men;

        /// <summary>اللون / Color</summary>
        public SuitColor Color { get; set; } = SuitColor.All;

        /// <summary>النمط / Style</summary>
        public SuitStyle Style { get; set; } = SuitStyle.All;

        /// <summary>وصف البدلة / Description</summary>
        public string Description { get; set; } = "";

        /// <summary>مسار ملف البدلة الكاملة / Full Suit File Path</summary>
        public string FullSuitPath { get; set; } = "";

        /// <summary>مسار صورة البدلة المصغرة / Thumbnail Path</summary>
        public string ThumbnailPath { get; set; } = "";

        /// <summary>عرض البدلة المرجعي (بكسل) / Reference Width</summary>
        public int ReferenceWidth { get; set; } = 256;

        /// <summary>ارتفاع البدلة المرجعي (بكسل) / Reference Height</summary>
        public int ReferenceHeight { get; set; } = 512;

        /// <summary>معامل التكبير الافتراضي / Default Scale Factor</summary>
        public float DefaultScaleFactor { get; set; } = 3.5f;

        /// <summary>إزاحة الموضع X (نسبة) / Position X Offset</summary>
        public float PositionXOffset { get; set; } = 0f;

        /// <summary>إزاحة الموضع Y (نسبة) / Position Y Offset</summary>
        public float PositionYOffset { get; set; } = 0f;

        /// <summary>هل البدلة متاحة / Is Available</summary>
        public bool IsAvailable { get; set; } = true;

        /// <summary>تاريخ الإضافة / Added Date</summary>
        public DateTime AddedDate { get; } = DateTime.Now;

        /// <summary>الكلمات المفتاحية / Tags</summary>
        public ObservableCollection<string> Tags { get; } = new();

        /// <summary>
        /// نسخ البدلة
        /// Clone Suit
        /// </summary>
        public DigitalSuit Clone()
        {
            var cloned = new DigitalSuit
            {
                Name = Name,
                Category = Category,
                Color = Color,
                Style = Style,
                Description = Description,
                FullSuitPath = FullSuitPath,
                ThumbnailPath = ThumbnailPath,
                ReferenceWidth = ReferenceWidth,
                ReferenceHeight = ReferenceHeight,
                DefaultScaleFactor = DefaultScaleFactor,
                PositionXOffset = PositionXOffset,
                PositionYOffset = PositionYOffset,
                IsAvailable = IsAvailable
            };

            foreach (var tag in Tags)
                cloned.Tags.Add(tag);

            return cloned;
        }

        public override string ToString() => Name;
    }

    /// <summary>
    /// فئات البدلات
    /// Suit Categories
    /// </summary>
    public enum SuitCategory
    {
        /// <summary>رجالي / Men</summary>
        Men = 0,

        /// <summary>نسائي / Women</summary>
        Women = 1,

        /// <summary>أطفال / Kids</summary>
        Kids = 2,

        /// <summary>تنكري / Costume</summary>
        Costume = 3,

        /// <summary>رسمي / Formal</summary>
        Formal = 4
    }

    /// <summary>
    /// ألوان البدلات
    /// Suit Colors
    /// </summary>
    public enum SuitColor
    {
        /// <summary>الكل / All</summary>
        All = 0,

        /// <summary>أسود / Black</summary>
        Black = 1,

        /// <summary>أزرق / Blue</summary>
        Blue = 2,

        /// <summary>رمادي / Gray</summary>
        Gray = 3,

        /// <summary>بني / Brown</summary>
        Brown = 4,

        /// <summary>أبيض / White</summary>
        White = 5,

        /// <summary>ألوان أخرى / Other</summary>
        Other = 6
    }

    /// <summary>
    /// أنماط البدلات
    /// Suit Styles
    /// </summary>
    public enum SuitStyle
    {
        /// <summary>الكل / All</summary>
        All = 0,

        /// <summary>كلاسيكي / Classic</summary>
        Classic = 1,

        /// <summary>حديث / Modern</summary>
        Modern = 2,

        /// <summary>رسمي / Formal</summary>
        Formal = 3,

        /// <summary>رياضي / Sporty</summary>
        Sporty = 4,

        /// <summary>أنماط أخرى / Other</summary>
        Other = 5
    }

    /// <summary>
    /// معالم الوجه المكتشفة (BlazeFace)
    /// Face Landmarks from BlazeFace
    /// </summary>
    public class FaceLandmarks
    {
        /// <summary>نقطة الأنف / Nose</summary>
        public (float X, float Y) Nose { get; set; }

        /// <summary>الأذن اليسرى / Left Ear</summary>
        public (float X, float Y) LeftEar { get; set; }

        /// <summary>الأذن اليمنى / Right Ear</summary>
        public (float X, float Y) RightEar { get; set; }

        /// <summary>العين اليسرى / Left Eye</summary>
        public (float X, float Y) LeftEye { get; set; }

        /// <summary>العين اليمنى / Right Eye</summary>
        public (float X, float Y) RightEye { get; set; }

        /// <summary>الفك / Mouth</summary>
        public (float X, float Y) Mouth { get; set; }

        /// <summary>الذقن المحسوبة / Calculated Chin</summary>
        public (float X, float Y) Chin => 
            ((Nose.X + Mouth.X) / 2, Mouth.Y + (Mouth.Y - Nose.Y) * 0.5f);

        /// <summary>
        /// الحصول على عرض الوجه بالبكسل
        /// Get Face Width
        /// </summary>
        public float GetFaceWidth() => Math.Abs(RightEar.X - LeftEar.X);

        /// <summary>
        /// الحصول على ارتفاع الوجه بالبكسل
        /// Get Face Height
        /// </summary>
        public float GetFaceHeight() => Math.Abs(Mouth.Y - (LeftEye.Y + RightEye.Y) / 2);

        /// <summary>
        /// الحصول على المسافة بين العينين
        /// Get Eye Distance
        /// </summary>
        public float GetEyeDistance() => Math.Abs(RightEye.X - LeftEye.X);

        /// <summary>
        /// هل البيانات صحيحة
        /// Is Valid
        /// </summary>
        public bool IsValid() => GetFaceWidth() > 0 && GetFaceHeight() > 0;
    }
}
