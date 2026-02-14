using System;
using System.Collections.Generic;

namespace UI_WPF.Services
{
    /// <summary>
    /// طلب (أمر) قابل للتراجع والإعادة
    /// Undoable/Redoable Command
    /// </summary>
    public interface IUndoRedoCommand
    {
        /// <summary>تنفيذ الأمر / Execute Command</summary>
        void Execute();

        /// <summary>التراجع عن الأمر / Undo Command</summary>
        void Undo();

        /// <summary>الاسم / Command Name</summary>
        string Name { get; }
    }

    /// <summary>
    /// قيمة الطبقة المحفوظة (للتراجع والإعادة)
    /// Saved Layer Value (for Undo/Redo)
    /// </summary>
    public class LayerMemento
    {
        public Guid LayerId { get; set; }
        public string Name { get; set; } = "";
        public float Opacity { get; set; } = 1.0f;
        public bool IsVisible { get; set; } = true;
        public Models.BlendMode BlendMode { get; set; } = Models.BlendMode.Normal;
        public string SourcePath { get; set; } = "";
    }

    /// <summary>
    /// أمر تغيير خصائص الطبقة
    /// Layer Property Change Command
    /// </summary>
    public class LayerPropertyCommand : IUndoRedoCommand
    {
        private readonly Models.PhotoLayer _layer;
        private readonly LayerMemento _beforeState;
        private LayerMemento? _afterState;
        private readonly Action<Models.PhotoLayer, LayerMemento> _applyState;

        public string Name { get; }

        public LayerPropertyCommand(
            Models.PhotoLayer layer,
            string propertyName,
            Action<Models.PhotoLayer, LayerMemento> applyState)
        {
            _layer = layer;
            _applyState = applyState;
            Name = $"تعديل {propertyName}";

            // حفظ الحالة السابقة
            _beforeState = CaptureState(_layer);
        }

        public void Execute()
        {
            _afterState = CaptureState(_layer);
        }

        public void Undo()
        {
            if (_afterState != null)
                _applyState(_layer, _beforeState);
        }

        private static LayerMemento CaptureState(Models.PhotoLayer layer)
        {
            return new LayerMemento
            {
                LayerId = layer.Id,
                Name = layer.Name,
                Opacity = layer.Opacity,
                IsVisible = layer.IsVisible,
                BlendMode = layer.BlendMode,
                SourcePath = layer.SourcePath
            };
        }
    }

    /// <summary>
    /// أمر إضافة طبقة
    /// Add Layer Command
    /// </summary>
    public class AddLayerCommand : IUndoRedoCommand
    {
        private readonly IList<Models.PhotoLayer> _layers;
        private readonly Models.PhotoLayer _layer;
        private readonly int _insertIndex;

        public string Name => $"إضافة طبقة: {_layer.Name}";

        public AddLayerCommand(IList<Models.PhotoLayer> layers, Models.PhotoLayer layer, int insertIndex = -1)
        {
            _layers = layers;
            _layer = layer;
            _insertIndex = insertIndex;
        }

        public void Execute()
        {
            if (_insertIndex >= 0 && _insertIndex < _layers.Count)
                _layers.Insert(_insertIndex, _layer);
            else
                _layers.Add(_layer);
        }

        public void Undo()
        {
            if (_layers.Contains(_layer))
                _layers.Remove(_layer);
        }
    }

    /// <summary>
    /// أمر حذف طبقة
    /// Delete Layer Command
    /// </summary>
    public class DeleteLayerCommand : IUndoRedoCommand
    {
        private readonly IList<Models.PhotoLayer> _layers;
        private readonly Models.PhotoLayer _layer;
        private readonly int _originalIndex;

        public string Name => $"حذف طبقة: {_layer.Name}";

        public DeleteLayerCommand(IList<Models.PhotoLayer> layers, Models.PhotoLayer layer)
        {
            _layers = layers;
            _layer = layer;
            _originalIndex = -1;
            for (int i = 0; i < layers.Count; i++)
            {
                if (layers[i] == layer)
                {
                    _originalIndex = i;
                    break;
                }
            }
        }

        public void Execute()
        {
            if (_layers.Contains(_layer))
                _layers.Remove(_layer);
        }

        public void Undo()
        {
            if (_originalIndex >= 0 && _originalIndex <= _layers.Count)
                _layers.Insert(_originalIndex, _layer);
            else
                _layers.Add(_layer);
        }
    }

    /// <summary>
    /// أمر إعادة ترتيب الطبقات
    /// Reorder Layer Command
    /// </summary>
    public class MoveLayerCommand : IUndoRedoCommand
    {
        private readonly IList<Models.PhotoLayer> _layers;
        private readonly Models.PhotoLayer _layer;
        private readonly int _fromIndex;
        private readonly int _toIndex;

        public string Name => $"نقل طبقة: {_layer.Name}";

        public MoveLayerCommand(
            IList<Models.PhotoLayer> layers,
            Models.PhotoLayer layer,
            int fromIndex,
            int toIndex)
        {
            _layers = layers;
            _layer = layer;
            _fromIndex = fromIndex;
            _toIndex = toIndex;
        }

        public void Execute()
        {
            if (_fromIndex >= 0 && _fromIndex < _layers.Count)
            {
                _layers.RemoveAt(_fromIndex);
                if (_toIndex <= _layers.Count)
                    _layers.Insert(_toIndex, _layer);
            }
        }

        public void Undo()
        {
            var currentIndex = -1;
            for (int i = 0; i < _layers.Count; i++)
            {
                if (_layers[i] == _layer)
                {
                    currentIndex = i;
                    break;
                }
            }
            if (currentIndex >= 0)
            {
                _layers.RemoveAt(currentIndex);
                if (_fromIndex <= _layers.Count)
                    _layers.Insert(_fromIndex, _layer);
            }
        }
    }

    /// <summary>
    /// مدير Undo/Redo
    /// Undo/Redo Manager
    /// </summary>
    public class UndoRedoManager
    {
        private readonly Stack<IUndoRedoCommand> _undoStack = new();
        private readonly Stack<IUndoRedoCommand> _redoStack = new();
        private const int MaxHistorySize = 100;

        /// <summary>حدث عند تغيير سجل Undo/Redo / Event when history changes</summary>
        public event EventHandler<EventArgs>? HistoryChanged;

        /// <summary>
        /// هل يمكن التراجع / Can Undo
        /// </summary>
        public bool CanUndo => _undoStack.Count > 0;

        /// <summary>
        /// هل يمكن الإعادة / Can Redo
        /// </summary>
        public bool CanRedo => _redoStack.Count > 0;

        /// <summary>
        /// عدد عمليات Undo المتاحة / Undo History Count
        /// </summary>
        public int UndoCount => _undoStack.Count;

        /// <summary>
        /// عدد عمليات Redo المتاحة / Redo History Count
        /// </summary>
        public int RedoCount => _redoStack.Count;

        /// <summary>
        /// تنفيذ أمر
        /// Execute Command
        /// </summary>
        public void Execute(IUndoRedoCommand command)
        {
            command.Execute();
            _undoStack.Push(command);
            _redoStack.Clear();

            // الحفاظ على حد أقصى للسجل لتوفير الذاكرة
            if (_undoStack.Count > MaxHistorySize)
            {
                var items = new List<IUndoRedoCommand>(_undoStack);
                items.RemoveRange(0, _undoStack.Count - MaxHistorySize);
                _undoStack.Clear();
                foreach (var item in items)
                    _undoStack.Push(item);
            }

            HistoryChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// التراجع عن آخر عملية
        /// Undo Last Operation
        /// </summary>
        public void Undo()
        {
            if (!CanUndo) return;

            var command = _undoStack.Pop();
            command.Undo();
            _redoStack.Push(command);

            HistoryChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// إعادة آخر عملية تم التراجع عنها
        /// Redo Last Undone Operation
        /// </summary>
        public void Redo()
        {
            if (!CanRedo) return;

            var command = _redoStack.Pop();
            command.Execute();
            _undoStack.Push(command);

            HistoryChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// الحصول على اسم آخر عملية يمكن التراجع عنها
        /// Get Last Undo Command Name
        /// </summary>
        public string? GetLastUndoName()
        {
            return _undoStack.Count > 0 ? _undoStack.Peek().Name : null;
        }

        /// <summary>
        /// الحصول على اسم آخر عملية يمكن إعادتها
        /// Get Last Redo Command Name
        /// </summary>
        public string? GetLastRedoName()
        {
            return _redoStack.Count > 0 ? _redoStack.Peek().Name : null;
        }

        /// <summary>
        /// مسح كل السجل
        /// Clear History
        /// </summary>
        public void Clear()
        {
            _undoStack.Clear();
            _redoStack.Clear();
            HistoryChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
