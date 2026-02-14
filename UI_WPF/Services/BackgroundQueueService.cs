using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace UI_WPF.Services
{
    public class BackgroundQueueService : IDisposable
    {
        private readonly BlockingCollection<Func<Task>> _taskQueue;
        private CancellationTokenSource _cancellationTokenSource = new CancellationTokenSource();
        private Task _workerTask;
        private long _enqueuedCount;
        private long _processedCount;
        private long _droppedCount;

        public event Action<string>? OnStatusChanged;
        public event Action<Exception>? OnError;

        public int QueueLength => _taskQueue.Count;
        public long EnqueuedCount => Interlocked.Read(ref _enqueuedCount);
        public long ProcessedCount => Interlocked.Read(ref _processedCount);
        public long DroppedCount => Interlocked.Read(ref _droppedCount);

        public BackgroundQueueService(int capacity = 200)
        {
            _taskQueue = new BlockingCollection<Func<Task>>(capacity);
            // Start the consumer thread
            _workerTask = Task.Run(ProcessQueue);
        }

        public void Enqueue(Func<Task> task, string description = "Processing...", bool allowDrop = true)
        {
            if (_cancellationTokenSource.IsCancellationRequested) return;
            
            var wrapped = new Func<Task>(async () => 
            {
                OnStatusChanged?.Invoke(description);
                try
                {
                    await task();
                }
                catch (Exception ex)
                {
                    OnError?.Invoke(ex);
                }
                finally
                {
                    OnStatusChanged?.Invoke("Ready");
                }
            });

            if (allowDrop)
            {
                if (_taskQueue.TryAdd(wrapped))
                {
                    Interlocked.Increment(ref _enqueuedCount);
                }
                else
                {
                    Interlocked.Increment(ref _droppedCount);
                    OnStatusChanged?.Invoke("Queue overloaded");
                }
            }
            else
            {
                _taskQueue.Add(wrapped);
                Interlocked.Increment(ref _enqueuedCount);
            }
        }

        private async Task ProcessQueue()
        {
            foreach (var workItem in _taskQueue.GetConsumingEnumerable(_cancellationTokenSource.Token))
            {
                if (_cancellationTokenSource.IsCancellationRequested) break;
                
                try 
                {
                    await workItem();
                    Interlocked.Increment(ref _processedCount);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Background Queue Error: {ex.Message}");
                }
            }
        }

        public void Dispose()
        {
            _cancellationTokenSource.Cancel();
            _taskQueue.CompleteAdding();
            try
            {
                _workerTask.Wait(1000); 
            }
            catch { /* Ignore cancellation errors */ }
            _taskQueue.Dispose();
        }
    }
}
