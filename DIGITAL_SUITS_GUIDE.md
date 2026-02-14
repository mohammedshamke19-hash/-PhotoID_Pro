# 👔 نظام الملابس الرقمية - دليل الاستعمال

## 📁 **1. مجلد البدلات**

### الموقع:
```
[مجلد التطبيق]/Assets/Suits/
```

### البنية الكاملة:
```
bin/Release/net8.0-windows/
├── PhotoID_Pro.exe
├── Assets/
│   └── Suits/
│       ├── Men/                    ← البدلات الرجالية
│       │   ├── suit_formal_1.webp
│       │   ├── suit_business.png
│       │   ├── Thumbnails/         ← صور مصغرة (100x100)
│       │   │   ├── suit_formal_1.webp
│       │   │   └── suit_business.png
│       │
│       ├── Women/                  ← البدلات النسائية
│       │   ├── dress_1.webp
│       │   ├── blazer.png
│       │   ├── Thumbnails/
│       │   │   ├── dress_1.webp
│       │   │   └── blazer.png
│       │
│       ├── Formal/                 ← البدلات الرسمية
│       │   ├── official_suit.webp
│       │   └── Thumbnails/
│       │       └── official_suit.webp
│       │
│       └── Costume/                ← الملابس التنكرية (اختياري)
│           └── ...
```

---

## 🖼️ **2. صيغ الصور المدعومة**

### ✅ الصيغ الموصى بها:
- **WebP** (الأفضل للأداء) - حجم صغير + شفافية عالية
- **PNG** (عالية الجودة) - شفافية كاملة

### ⚠️ متطلبات الصور:
1. **خلفية شفافة** (Transparent Background) - إلزامي!
2. **دقة عالية** (على الأقل 512x512 بكسل)
3. **صيغة RGBA** (مع قناة ألفا للشفافية)

### 💾 تقليل حجم الملفات:
تحويل PNG ← → WebP يقلل الحجم بنسبة **30-50%**

```bash
# لتحويل الصور إلى WebP (استخدم ImageMagick أو أي أداة أخرى):
# mogrify -format webp *.png
```

---

## 🎨 **3. إضافة البدلات يدوياً**

### خطوات سريعة:

1. **أنشئ المجلدات:**
   ```
   [Exe Folder]/Assets/Suits/Men/
   [Exe Folder]/Assets/Suits/Men/Thumbnails/
   ```

2. **أضف صور البدلات:**
   - اسم الملف: `suit_name.webp` أو `suit_name.png`
   - الحجم: 512x512 على الأقل
   - الخلفية: شفافة 100%

3. **أضف الصور المصغرة:**
   - نفس الاسم، لكن في مجلد `Thumbnails/`
   - الحجم: 100x100 بكسل

---

## 🎯 **4. صفحة البدلات في الواجهة**

### المكان:
صفحة البدلات موجودة **داخل صفحة القوالب** (📋 قوالب) كتبويب منفصل:

```
📸 التقاط | ✨ تحسين | 🎨 خلفية | 📋 قوالب | 🖨️ طباعة | ...
                                    ↑ 
                        تفاصيل أكثر بالأسفل
```

### التبويبات داخل صفحة القوالب:
```
┌─────────────────────────────────┐
│ 📋 قوالب | 👔 ملابس رقمية      │  ← تبويبات
├─────────────────────────────────┤
│  [صفحة القوالب الكلاسيكية]     │
│    أو                          │
│  [معرض البدلات الرقمية]        │
└─────────────────────────────────┘
```

### محتويات تبويب البدلات:

#### 1️⃣ معرض البدلات (Suits Gallery)
- عرض تمرير أفقي للجميع البدلات المتاحة
- صور مصغرة (Thumbnails) بحجم 100x100
- بحث سريع بالاسم
- فلترة حسب الفئة (رجالي، نسائي، إلخ)

#### 2️⃣ معاينة البدلة (Preview)
- عرض البدلة المختارة بحجمها الكامل
- معاينة لكيفية ظهورها على الصورة

#### 3️⃣ أدوات التحكم (Controls)
- **الحجم (Scale):** سحب لتكبير/تصغير البدلة (0.5x - 2.0x)
- **الموضع X:** أسهم يمين/يسار للتحكم الدقيق (±50 بكسل)
- **الموضع Y:** أسهم أعلى/أسفل للتحكم الدقيق (±50 بكسل)
- **الشفافية:** ضبط الشفافية من 0-255

#### 4️⃣ أزرار الإجراءات
- **✓ تطبيق البدلة:** تطبيق البدلة على الصورة الحالية
- **🔧 أداة المحاية:** تفعيل أداة المحاية للتنظيف الدقيق
- **↺ إعادة تعيين:** إعادة جميع الإعدادات للقيم الافتراضية

---

## ⚙️ **5. البرمجة - كيف يعمل النظام**

### الحسابات الرياضية:

#### حساب حجم البدلة المناسب:
```
S = (Distance_Between_Eyes × Scale Factor) / Reference Width
```
حيث:
- **Distance_Between_Eyes**: المسافة بين العينين (من BlazeFace)
- **Scale Factor**: المعامل (عادة 3.5)
- **Reference Width**: عرض البدلة الأساسي (256)

#### موضع البدلة:
```
Start_X = Nose_X - (Suit_Width / 2) + Manual_Offset_X
Start_Y = Chin_Y - (Suit_Height × 0.15) + Manual_Offset_Y
```

### الخدمات الرئيسية:

#### 1. `DigitalSuitService`
```csharp
var suitService = new DigitalSuitService("Assets/Suits");
await suitService.LoadAllSuitsAsync();  // تحميل كل البدلات
var bitmap = await suitService.LoadSuitBitmapAsync(suit);  // تحميل البدلة
```

#### 2. `SuitOverlayEngine`
```csharp
var engine = new SuitOverlayEngine();
engine.DrawSuitOnCanvas(canvas, suitBitmap, faceLandmarks, suitConfig);
```

#### 3. `ClothingEraserTool`
```csharp
var eraser = new ClothingEraserTool();
eraser.IsActive = true;
eraser.BrushSize = 20;
eraser.Erase(bitmap, x, y);  // محاية نقطة
```

---

## 🚀 **6. الأداء على الأجهزة الضعيفة**

### ✅ ما تم تطبيقه:

1. **صور مصغرة فقط** في المعرض
   - التحميل السريع للمعرض
   - استهلاك ذاكرة قليل

2. **تحميل عند الطلب** (On-demand)
   - البدلة الكاملة تُحمل فقط عند الاختيار
   - تم تحرير الذاكرة بين الاختيارات

3. **بيتماب كاش ذكي**
   - تخزين مؤقت للبدلات المستخدمة
   - حد أقصى: 50 بدلة في الكاش
   - حذف آلي للأقدم عند تجاوز الحد

4. **WebP عند الممكن**
   - 30-50% أصغر من PNG
   - دعم كامل للشفافية

---

## 📊 **7. قياس الأداء**

### معلومات استخدام الذاكرة:
```csharp
long memoryMB = digitalSuitService.GetMemoryUsage();
// حساب استهلاك من البدلات المحملة
```

### مراقبة الأداء:
```csharp
_performanceOptimizer.StartMeasurement("suit_overlay");
// القيام بعملية...
_performanceOptimizer.EndMeasurement("suit_overlay");
var report = _performanceOptimizer.GetPerformanceReport();
```

---

## 📝 **8. أمثلة على الاستخدام**

### تحميل وتطبيق بدلة:
```csharp
// 1. تحميل البدلات
var suitService = new DigitalSuitService();
await suitService.LoadAllSuitsAsync();

// 2. اختيار بدلة
var suit = suitService.AllSuits.First();
var suitBitmap = await suitService.LoadSuitBitmapAsync(suit);

// 3. كشف معالم الوجه
var faceLandmarks = DetectFaceWithBlazeFace(imageBitmap);

// 4. رسم البدلة
var engine = new SuitOverlayEngine();
engine.DrawSuitOnCanvas(canvas, suitBitmap, faceLandmarks, suit);
```

### استخدام المحاية:
```csharp
var eraser = new ClothingEraserTool();
eraser.IsActive = true;
eraser.SetBrushSizePreset(EraserPreset.Medium);

// حفظ حالة قبل الحذف
var eraserHistory = new EraserHistoryManager();
eraserHistory.SaveState(suitBitmap);

// محاية
eraser.EraseStroke(suitBitmap, x1, y1, x2, y2);

// إرجاع خطوة للخلف
if (eraserHistory.CanUndo)
{
    suitBitmap = eraserHistory.Undo();
}
```

---

## 🎓 **9. نصائح احترافية**

### ✨ الحصول على أفضل النتائج:

1. **اختر البدلات عالية الجودة:**
   - من Pngtree أو PNGWing بخلفية شفافة تماماً

2. **اضبط `DefaultScaleFactor`:**
   - 3.5 للأشخاص البالغين (الافتراضي)
   - 2.5 للأطفال
   - 4.0 للأكتاف العريضة

3. **استخدم WebP للتوزيع:**
   ```bash
   # تحويل كل الصور:
   for f in *.png; do cwebp "$f" -o "${f%.png}.webp"; done
   ```

4. **اختبر على أجهزة ضعيفة:**
   - راقب استهلاك الذاكرة
   - تأكد من أن المعرض سلس

---

## 🐛 **10. استكشاف الأخطاء**

### البدلات لا تظهر:
- ✅ تحقق من المجلد: `Assets/Suits/Men/`, `Women/`, `Formal/`
- ✅ تأكد من امتداد الملفات: `.webp` أو `.png`
- ✅ تحقق من اللوغات: `var log = Log.Logger`

### المعرض بطيء:
- ✅ استخدم صور مصغرة أصغر (100x100)
- ✅ حول إلى WebP
- ✅ قلل عدد البدلات المحملة

### البدلة لا تتطابق مع الوجه:
- ✅ اضبط `DefaultScaleFactor`
- ✅ استخدم أسهم التحكم اليدوي
- ✅ تأكد من أن كشف الوجه دقيق

---

## 📞 **للمزيد من المساعدة:**

- 📖 اقرأ التعليقات في الكود
- 🔍 انظر إلى `SuitOverlayEngine.cs` للحسابات الرياضية
- 💾 تابع `DigitalSuitService.cs` لإدارة البدلات

---

## ✅ **حالة الدمج**

✅ تم دمج البدلات الرقمية في صفحة القوالب كتبويب منفصل  
✅ تم إضافة جميع الخصائص والأوامر في MainViewModel  
✅ تم بناء التطبيق بنجاح بدون أخطاء  
⏳ الخطوة التالية: إضافة DigitalSuitService والبدء بتحميل البدلات الفعلية
