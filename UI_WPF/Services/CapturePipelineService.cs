using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace UI_WPF.Services
{
    public class CapturePipelineSettings
    {
        public bool AutoCrop { get; set; }
        public bool Relight { get; set; }
    }

    public class CapturePipelineProgress
    {
        public int Percent { get; set; }
        public string Status { get; set; } = string.Empty;
        public string Step { get; set; } = string.Empty;
    }

    public class CapturePipelineService
    {
        private const int SimulatedStepDelayMs = 300;

        public async Task RunAsync(CapturePipelineSettings settings, IProgress<CapturePipelineProgress> progress, CancellationToken token)
        {
            var steps = BuildSteps(settings);
            int totalWeight = 0;
            foreach (var step in steps) totalWeight += step.weight;
            if (totalWeight <= 0) totalWeight = 1;

            int completedWeight = 0;
            foreach (var step in steps)
            {
                token.ThrowIfCancellationRequested();
                progress?.Report(new CapturePipelineProgress
                {
                    Percent = (int)Math.Round((completedWeight * 100.0) / totalWeight),
                    Status = step.status,
                    Step = step.step
                });

                await Task.Delay(SimulatedStepDelayMs, token);
                completedWeight += step.weight;

                progress?.Report(new CapturePipelineProgress
                {
                    Percent = (int)Math.Round((completedWeight * 100.0) / totalWeight),
                    Status = step.status,
                    Step = step.step
                });
            }
        }

        private static List<(string step, string status, int weight)> BuildSteps(CapturePipelineSettings settings)
        {
            var steps = new List<(string step, string status, int weight)>
            {
                ("Capture Image", "Capturing image", 25)
            };

            if (settings.AutoCrop)
            {
                steps.Add(("OpenCV Haar (Face Detect)", "Face detection", 20));
            }
            else
            {
                steps.Add(("Face Detect (Skipped)", "Face detection skipped", 5));
            }

            if (settings.Relight)
            {
                steps.Add(("SimpleRelighter", "Light normalization", 20));
            }
            else
            {
                steps.Add(("Relight (Skipped)", "Relight skipped", 5));
            }

            steps.Add(("Quality Check", "Quality check", 15));
            steps.Add(("Save Clean Input", "Saving clean input", 15));
            steps.Add(("Finalize", "Finalize", 5));

            return steps;
        }
    }
}
