using System;
using System.Buffers;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace UI_WPF.Services
{
    public enum StressProfile
    {
        Light,
        Medium,
        Heavy
    }

    public class StressTestService
    {
        private readonly BackgroundQueueService _queue;
        private CancellationTokenSource? _cts;
        private Task? _producerTask;

        public bool IsRunning => _producerTask != null && !_producerTask.IsCompleted;

        public StressTestService(BackgroundQueueService queue)
        {
            _queue = queue;
        }

        public void Start(StressProfile profile = StressProfile.Medium)
        {
            if (IsRunning) return;
            var settings = GetProfile(profile);
            _cts = new CancellationTokenSource();
            _producerTask = Task.Run(() => ProduceLoad(settings.durationSeconds, settings.concurrency, settings.payloadBytes, settings.ioOps, _cts.Token));
        }

        public void Stop()
        {
            _cts?.Cancel();
        }

        private async Task ProduceLoad(int durationSeconds, int concurrency, int payloadBytes, int ioOps, CancellationToken token)
        {
            var end = DateTime.UtcNow.AddSeconds(durationSeconds);
            while (DateTime.UtcNow < end && !token.IsCancellationRequested)
            {
                for (int i = 0; i < concurrency; i++)
                {
                    if (token.IsCancellationRequested) break;
                    _queue.Enqueue(() => SimulatedWork(payloadBytes, ioOps, token), "Stress test running...");
                }

                await Task.Delay(50, token);
            }
        }

        private static Task SimulatedWork(int payloadBytes, int ioOps, CancellationToken token)
        {
            // CPU + memory + light IO to simulate pressure
            return Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();

                byte[]? buffer = null;
                try
                {
                    buffer = ArrayPool<byte>.Shared.Rent(payloadBytes);
                    RandomNumberGenerator.Fill(buffer.AsSpan(0, payloadBytes));

                    using (var sha = SHA256.Create())
                    {
                        _ = sha.ComputeHash(buffer, 0, payloadBytes);
                    }

                    for (int i = 0; i < ioOps; i++)
                    {
                        string temp = Path.Combine(Path.GetTempPath(), $"photoid_stress_{Guid.NewGuid():N}.bin");
                        using (var fs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            fs.Write(buffer, 0, payloadBytes);
                        }
                        File.Delete(temp);
                    }
                }
                finally
                {
                    if (buffer != null)
                    {
                        ArrayPool<byte>.Shared.Return(buffer);
                    }
                }
            }, token);
        }

        private static (int durationSeconds, int concurrency, int payloadBytes, int ioOps) GetProfile(StressProfile profile)
        {
            return profile switch
            {
                StressProfile.Light => (30, 2, 512 * 1024, 1),
                StressProfile.Heavy => (90, 8, 4 * 1024 * 1024, 3),
                _ => (60, 4, 2 * 1024 * 1024, 2),
            };
        }
    }
}
