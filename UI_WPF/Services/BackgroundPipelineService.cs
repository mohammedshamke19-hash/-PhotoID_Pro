using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace UI_WPF.Services
{
    public class BackgroundPipelineSettings
    {
        public bool RemoveBackground { get; set; }
        public int ModelIndex { get; set; }
        public bool EdgeRefine { get; set; }
        public double EdgeStrength { get; set; }
        public bool FaceRestore { get; set; }
        public bool Upscale { get; set; }
    }

    public class BackgroundPipelineProgress
    {
        public int Percent { get; set; }
        public string Status { get; set; } = string.Empty;
        public string Step { get; set; } = string.Empty;
    }

    public class BackgroundPipelineService
    {
        private const int SimulatedStepDelayMs = 350;

        public async Task RunAsync(BackgroundPipelineSettings settings, IProgress<BackgroundPipelineProgress> progress, CancellationToken token)
        {
            var steps = BuildSteps(settings);
            int totalWeight = 0;
            foreach (var step in steps) totalWeight += step.weight;
            if (totalWeight <= 0) totalWeight = 1;

            int completedWeight = 0;
            foreach (var step in steps)
            {
                token.ThrowIfCancellationRequested();
                progress?.Report(new BackgroundPipelineProgress
                {
                    Percent = (int)Math.Round((completedWeight * 100.0) / totalWeight),
                    Status = step.status,
                    Step = step.step
                });

                await Task.Delay(SimulatedStepDelayMs, token);
                completedWeight += step.weight;

                progress?.Report(new BackgroundPipelineProgress
                {
                    Percent = (int)Math.Round((completedWeight * 100.0) / totalWeight),
                    Status = step.status,
                    Step = step.step
                });
            }
        }

        private static List<(string step, string status, int weight)> BuildSteps(BackgroundPipelineSettings settings)
        {
            var steps = new List<(string step, string status, int weight)>
            {
                ("Input Image", "Preparing image", 10)
            };

            if (settings.FaceRestore)
            {
                steps.Add(("GFPGAN v1.4", "Face restoration", 20));
            }

            if (settings.RemoveBackground)
            {
                string model = ModelName(settings.ModelIndex);
                steps.Add(($"BG Removal ({model})", "Background removal", 35));
            }
            else
            {
                steps.Add(("BG Removal (Skipped)", "Background removal skipped", 5));
            }

            if (settings.EdgeRefine)
            {
                steps.Add(($"Edge Refinement ({settings.EdgeStrength:0}%)", "Edge refinement", 15));
            }
            else
            {
                steps.Add(("Edge Refinement (Skipped)", "Edge refinement skipped", 5));
            }

            if (settings.Upscale)
            {
                steps.Add(("Real-ESRGAN x4 Lite", "Upscaling", 20));
            }

            steps.Add(("Finalize", "Finalize", 10));
            return steps;
        }

        private static string ModelName(int index)
        {
            return index switch
            {
                1 => "BiRefNet Portrait",
                2 => "BiRefNet HR",
                3 => "BiRefNet Lite 2K",
                4 => "U2-Net Light",
                5 => "MediaPipe Selfie",
                _ => "Auto"
            };
        }
    }
}
