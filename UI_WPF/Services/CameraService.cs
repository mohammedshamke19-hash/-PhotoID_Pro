using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OpenCvSharp;
using OpenCvSharp.WpfExtensions;
using Serilog;

namespace UI_WPF.Services
{
    public class CameraService : IDisposable
    {
        private VideoCapture? _capture;
        private Mat? _frame;
        private bool _isCameraRunning = false;
        private CancellationTokenSource? _loopCts;
        private Task? _loopTask;
        private WriteableBitmap? _writeable;
        private readonly object _frameLock = new object();
        private Dispatcher? _dispatcher;
        private int _targetFps = 30;
        private int _effectiveFps = 30;
        private long _lastUiUpdateMs = 0;
        private long _fpsWindowStartMs = 0;
        private int _fpsFrameCount = 0;
        private int _actualFps = 0;
        private int _targetWidth = 1280;
        private int _targetHeight = 720;
        private double _exposure;
        private Mat? _adjusted;
        private int _uiUpdatePending = 0;
        private double _renderScale = 1.0;
        private int _uiDropCount = 0;
        private int _uiStableCount = 0;
        private Mat? _scaled;
        private const double MinRenderScale = 0.5;
        private const int DropThreshold = 5;
        private const int StableFramesToRecover = 60;

        // Event to pass the frame to the ViewModel
        public event EventHandler<BitmapSource>? FrameReady;
        public event EventHandler<string>? ErrorOccurred;

        public bool IsRunning => _isCameraRunning;
        public int TargetFps
        {
            get => _targetFps;
            set
            {
                if (value < 5) value = 5;
                if (value > 60) value = 60;
                _targetFps = value;
                if (_effectiveFps > _targetFps)
                {
                    _effectiveFps = _targetFps;
                }
            }
        }
        public int ActualFps => _actualFps;
        public int TargetWidth
        {
            get => _targetWidth;
            set
            {
                if (value < 320) value = 320;
                _targetWidth = value;
                ApplyCaptureSettings();
            }
        }

        public int TargetHeight
        {
            get => _targetHeight;
            set
            {
                if (value < 240) value = 240;
                _targetHeight = value;
                ApplyCaptureSettings();
            }
        }

        public double Exposure
        {
            get => _exposure;
            set => _exposure = value;
        }

        public void Start()
        {
            if (_isCameraRunning) return;

            try
            {
                _capture = new VideoCapture(0, VideoCaptureAPIs.DSHOW);
                _capture.Set(VideoCaptureProperties.FrameWidth, _targetWidth);
                _capture.Set(VideoCaptureProperties.FrameHeight, _targetHeight);
                _capture.Set(VideoCaptureProperties.Fps, _targetFps);

                if (_capture.IsOpened())
                {
                    _frame = new Mat();
                    _isCameraRunning = true;
                    _effectiveFps = _targetFps;
                    _dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
                    _loopCts = new CancellationTokenSource();

                    // Prime first frame to determine size and create WriteableBitmap on UI thread
                    if (_capture.Read(_frame) && !_frame.Empty())
                    {
                        _dispatcher.Invoke(() =>
                        {
                            _writeable = new WriteableBitmap(_frame.Width, _frame.Height, 96, 96,
                                System.Windows.Media.PixelFormats.Bgr24, null);
                            FrameReady?.Invoke(this, _writeable);
                        });
                    }

                    _loopTask = Task.Run(() => CaptureLoop(_loopCts.Token));
                }
                else
                {
                    ErrorOccurred?.Invoke(this, "Camera failed to open.");
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Camera Initialization Failed");
                ErrorOccurred?.Invoke(this, $"Camera init error: {ex.Message}");
            }
        }

        public void Stop()
        {
            _isCameraRunning = false;
            _loopCts?.Cancel();

            try
            {
                _loopTask?.Wait(500);
            }
            catch
            {
                // Ignore cancellation wait errors
            }
            finally
            {
                _loopTask = null;
                _loopCts?.Dispose();
                _loopCts = null;
            }

            _capture?.Release();
            _capture?.Dispose();
            _capture = null;

            lock (_frameLock)
            {
                _frame?.Dispose();
                _frame = null;
                _adjusted?.Dispose();
                _adjusted = null;
                _scaled?.Dispose();
                _scaled = null;
            }

            _writeable = null;
            Interlocked.Exchange(ref _uiUpdatePending, 0);
        }

        public BitmapSource? CaptureFrame()
        {
            if (_isCameraRunning && _capture != null && !_capture.IsDisposed && _frame != null && !_frame.Empty())
            {
                lock (_frameLock)
                {
                    if (_frame.Empty()) return null;
                    var bmp = BitmapSourceConverter.ToBitmapSource(_frame);
                    bmp.Freeze();
                    return bmp;
                }
            }
            return null;
        }

        private void CaptureLoop(CancellationToken token)
        {
            var sw = Stopwatch.StartNew();
            long lastTick = 0;
            int frameIntervalMs = Math.Max(1, (int)Math.Round(1000.0 / _targetFps));

            while (!token.IsCancellationRequested)
            {
                if (!_isCameraRunning || _capture == null || _capture.IsDisposed || _frame == null)
                {
                    Thread.Sleep(50);
                    continue;
                }

                // Keep frame pacing in sync with the latest adaptive FPS.
                int effectiveFps = Math.Max(5, _effectiveFps);
                frameIntervalMs = Math.Max(1, (int)Math.Round(1000.0 / effectiveFps));

                long now = sw.ElapsedMilliseconds;
                int delay = frameIntervalMs - (int)(now - lastTick);
                if (delay > 0)
                {
                    Thread.Sleep(delay);
                }
                lastTick = sw.ElapsedMilliseconds;

                bool ok;
                lock (_frameLock)
                {
                    ok = _capture.Read(_frame);
                }

                if (!ok || _frame.Empty())
                {
                    continue;
                }

                // Queue guard: if UI update is still pending, skip dispatch to avoid backlog
                if (Interlocked.CompareExchange(ref _uiUpdatePending, 1, 0) != 0)
                {
                    // UI is congested; lower FPS temporarily
                    _uiStableCount = 0;
                    _uiDropCount++;
                    if (_uiDropCount >= DropThreshold && _renderScale > MinRenderScale)
                    {
                        _renderScale = MinRenderScale;
                        _uiDropCount = 0;
                    }
                    if (_effectiveFps > 15) _effectiveFps = 15;
                    continue;
                }

                try
                {
                    var dispatcher = _dispatcher;
                    if (dispatcher == null)
                    {
                        Interlocked.Exchange(ref _uiUpdatePending, 0);
                        continue;
                    }

                    dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
                    {
                        try
                        {
                            if (!_isCameraRunning || token.IsCancellationRequested) return;
                            if (_frame == null) return;

                            lock (_frameLock)
                            {
                                if (_frame.Empty()) return;

                                Mat source = _frame;
                                if (Math.Abs(_exposure) > 0.01)
                                {
                                    _adjusted ??= new Mat();
                                    double alpha = 1.0 + (_exposure / 100.0);
                                    Cv2.ConvertScaleAbs(_frame, _adjusted, alpha, 0);
                                    source = _adjusted;
                                }

                                Mat renderSource = source;
                                double renderScale = _renderScale;
                                if (renderScale < 0.99)
                                {
                                    _scaled ??= new Mat();
                                    int targetW = Math.Max(1, (int)Math.Round(source.Width * renderScale));
                                    int targetH = Math.Max(1, (int)Math.Round(source.Height * renderScale));
                                    Cv2.Resize(source, _scaled, new OpenCvSharp.Size(targetW, targetH), 0, 0, InterpolationFlags.Area);
                                    renderSource = _scaled;
                                }

                                if (_writeable == null ||
                                    _writeable.PixelWidth != renderSource.Width ||
                                    _writeable.PixelHeight != renderSource.Height)
                                {
                                    _writeable = new WriteableBitmap(renderSource.Width, renderSource.Height, 96, 96,
                                        System.Windows.Media.PixelFormats.Bgr24, null);
                                    FrameReady?.Invoke(this, _writeable);
                                }

                                if (_writeable != null)
                                {
                                    UpdateWriteableBitmap(renderSource, _writeable);
                                }
                            }
                            _lastUiUpdateMs = sw.ElapsedMilliseconds;
                            if (_fpsWindowStartMs == 0)
                            {
                                _fpsWindowStartMs = _lastUiUpdateMs;
                            }
                            _fpsFrameCount++;
                            var windowElapsed = _lastUiUpdateMs - _fpsWindowStartMs;
                            if (windowElapsed >= 1000)
                            {
                                var fps = (int)Math.Round((_fpsFrameCount * 1000.0) / Math.Max(1, windowElapsed));
                                Interlocked.Exchange(ref _actualFps, fps);
                                _fpsFrameCount = 0;
                                _fpsWindowStartMs = _lastUiUpdateMs;
                            }

                            // If UI keeps up, gradually restore FPS
                            if (_effectiveFps < _targetFps)
                            {
                                _effectiveFps = Math.Min(_targetFps, _effectiveFps + 5);
                            }

                            _uiDropCount = 0;
                            _uiStableCount++;
                            if (_renderScale < 1.0 && _uiStableCount >= StableFramesToRecover)
                            {
                                _renderScale = 1.0;
                                _uiStableCount = 0;
                            }
                        }
                        finally
                        {
                            Interlocked.Exchange(ref _uiUpdatePending, 0);
                        }
                    }));
                }
                catch (Exception ex)
                {
                    Interlocked.Exchange(ref _uiUpdatePending, 0);
                    Log.Warning(ex, "Error processing camera frame");
                }
            }
        }

        public void Dispose()
        {
            Stop();
        }

        private void ApplyCaptureSettings()
        {
            if (_capture == null || _capture.IsDisposed) return;
            try
            {
                _capture.Set(VideoCaptureProperties.FrameWidth, _targetWidth);
                _capture.Set(VideoCaptureProperties.FrameHeight, _targetHeight);
                _capture.Set(VideoCaptureProperties.Fps, _targetFps);
            }
            catch
            {
                // Ignore device setting errors
            }
        }

        private static void UpdateWriteableBitmap(Mat source, WriteableBitmap target)
        {
            if (source.Empty()) return;

            if (target.PixelWidth != source.Width || target.PixelHeight != source.Height)
            {
                return;
            }

            var rect = new Int32Rect(0, 0, source.Width, source.Height);
            int stride = (int)source.Step();
            int size = stride * source.Height;
            if (size <= 0) return;

            target.WritePixels(rect, source.Data, size, stride);
        }
    }
}
