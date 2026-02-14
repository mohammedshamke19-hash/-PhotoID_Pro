using System;
using System.Collections.Generic;
using System.Linq;

namespace UI_WPF.Services
{
    // Represents a snapshot of the image editing parameters
    public class ImageState
    {
        // Pixel Data (for AI results or specialized edits)
        public System.Windows.Media.Imaging.BitmapSource? OverriddenImage { get; set; }

        // Adjustment Parameters
        public double Brightness { get; set; }
        public double Contrast { get; set; }
        public double Saturation { get; set; } // Default 100
        public double Temperature { get; set; }
        public double Sharpness { get; set; }
        public double Exposure { get; set; }
        public double Tint { get; set; }
        
        public ImageState Clone()
        {
            var clone = (ImageState)this.MemberwiseClone();
            // BitmapSource is immutable/freezable usually, so reference copy is okay if frozen.
            // If we needed deep copy of pixels, we'd do it here, but reference to frozen bitmap is efficient.
            return clone;
        }
    }

    public class HistoryService
    {
        private const int MaxHistory = 20;
        private Stack<ImageState> _undoStack = new Stack<ImageState>();
        private Stack<ImageState> _redoStack = new Stack<ImageState>();

        public event EventHandler? StateChanged;

        public bool CanUndo => _undoStack.Count > 0;
        public bool CanRedo => _redoStack.Count > 0;

        // Call this BEFORE making a change
        public void PushState(ImageState state)
        {
            if (state == null) return;
            _undoStack.Push(state.Clone());
            TrimUndoStack();
            _redoStack.Clear(); // New branch of history
            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        public ImageState? Undo(ImageState currentState)
        {
            if (_undoStack.Count == 0) return null;

            // Save current state to Redo
            _redoStack.Push(currentState.Clone());

            var previousState = _undoStack.Pop();
            StateChanged?.Invoke(this, EventArgs.Empty);
            return previousState;
        }

        public ImageState? Redo(ImageState currentState)
        {
            if (_redoStack.Count == 0) return null;

            // Save current state to Undo
            _undoStack.Push(currentState.Clone());

            var nextState = _redoStack.Pop();
            StateChanged?.Invoke(this, EventArgs.Empty);
            return nextState;
        }
        
        public void Clear()
        {
            _undoStack.Clear();
            _redoStack.Clear();
            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        private void TrimUndoStack()
        {
            if (_undoStack.Count <= MaxHistory) return;
            var items = _undoStack.ToArray(); // top -> bottom
            var trimmed = items.Take(MaxHistory).Reverse();
            _undoStack = new Stack<ImageState>(trimmed);
        }
    }
}
