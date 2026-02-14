using System;
using System.Collections.ObjectModel;
using System.Linq;

namespace UI_WPF.Models
{
    /// <summary>
    /// مجموعة طبقات (مجلد)
    /// Layer Group (Folder)
    /// </summary>
    public class LayerGroup
    {
        /// <summary>معرّف المجموعة / Group ID</summary>
        public Guid Id { get; } = Guid.NewGuid();

        /// <summary>اسم المجموعة / Group Name</summary>
        public string Name { get; set; } = "مجموعة جديدة";

        /// <summary>هل المجموعة مرئية / Is Group Visible</summary>
        public bool IsVisible { get; set; } = true;

        /// <summary>درجة الشفافية / Group Opacity</summary>
        public byte Opacity { get; set; } = 255;

        /// <summary>هل المجموعة مطوية / Is Collapsed</summary>
        public bool IsCollapsed { get; set; } = false;

        /// <summary>وضع الدمج / Blend Mode</summary>
        public BlendMode BlendMode { get; set; } = BlendMode.Normal;

        /// <summary>الطبقات في المجموعة / Layers in Group</summary>
        public ObservableCollection<LayerGroupItem> Items { get; } = new ObservableCollection<LayerGroupItem>();

        /// <summary>
        /// الحصول على إجمالي عدد الطبقات (بما فيها الطبقات المتداخلة)
        /// Get Total Layer Count (Including Nested)
        /// </summary>
        public int GetTotalLayerCount()
        {
            int count = 0;
            foreach (var item in Items)
            {
                if (item.IsLayer)
                {
                    count++;
                }
                else if (item.Group != null)
                {
                    count += item.Group.GetTotalLayerCount();
                }
            }
            return count;
        }

        /// <summary>
        /// البحث عن طبقة بالمعرّف
        /// Find Layer by ID
        /// </summary>
        public PhotoLayer? FindLayer(Guid layerId)
        {
            foreach (var item in Items)
            {
                if (item.IsLayer && item.Layer?.Id == layerId)
                    return item.Layer;
                
                if (item.Group != null)
                {
                    var found = item.Group.FindLayer(layerId);
                    if (found != null)
                        return found;
                }
            }
            return null;
        }

        /// <summary>
        /// إضافة طبقة للمجموعة
        /// Add Layer to Group
        /// </summary>
        public void AddLayer(PhotoLayer layer)
        {
            Items.Add(LayerGroupItem.CreateLayer(layer));
        }

        /// <summary>
        /// إضافة مجموعة فرعية
        /// Add Sub-Group
        /// </summary>
        public void AddGroup(LayerGroup group)
        {
            Items.Add(LayerGroupItem.CreateGroup(group));
        }

        /// <summary>
        /// نسخ المجموعة
        /// Clone Group
        /// </summary>
        public LayerGroup Clone()
        {
            var cloned = new LayerGroup
            {
                Name = Name + " (نسخة)",
                IsVisible = IsVisible,
                Opacity = Opacity,
                BlendMode = BlendMode,
                IsCollapsed = IsCollapsed
            };

            foreach (var item in Items)
            {
                if (item.IsLayer && item.Layer != null)
                {
                    cloned.Items.Add(LayerGroupItem.CreateLayer(item.Layer.Clone()));
                }
                else if (item.Group != null)
                {
                    cloned.Items.Add(LayerGroupItem.CreateGroup(item.Group.Clone()));
                }
            }

            return cloned;
        }
    }

    /// <summary>
    /// عنصر في مجموعة الطبقات (طبقة أو مجموعة فرعية)
    /// Item in Layer Group (Layer or Sub-Group)
    /// </summary>
    public class LayerGroupItem
    {
        /// <summary>ما إذا كان العنصر طبقة / Is Item a Layer</summary>
        public bool IsLayer { get; private set; }

        /// <summary>الطبقة (إن كانت موجودة) / Layer (if exists)</summary>
        public PhotoLayer? Layer { get; private set; }

        /// <summary>المجموعة (إن كانت موجودة) / Group (if exists)</summary>
        public LayerGroup? Group { get; private set; }

        private LayerGroupItem() { }

        /// <summary>
        /// إنشاء عنصر طبقة
        /// Create Layer Item
        /// </summary>
        public static LayerGroupItem CreateLayer(PhotoLayer layer)
        {
            return new LayerGroupItem { IsLayer = true, Layer = layer };
        }

        /// <summary>
        /// إنشاء عنصر مجموعة
        /// Create Group Item
        /// </summary>
        public static LayerGroupItem CreateGroup(LayerGroup group)
        {
            return new LayerGroupItem { IsLayer = false, Group = group };
        }

        /// <summary>
        /// الحصول على الاسم
        /// Get Name
        /// </summary>
        public string GetName()
        {
            return IsLayer ? (Layer?.Name ?? "طبقة بدون اسم") : (Group?.Name ?? "مجموعة بدون اسم");
        }
    }
}
