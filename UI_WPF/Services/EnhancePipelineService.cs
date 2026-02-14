using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace UI_WPF.Services
{
    public class EnhancePipelineSettings
    {
        public bool UseDraftPreview { get; set; }
        public bool HealingEnabled { get; set; }
        public double HealingBrushSize { get; set; }
        public bool AlignmentEnabled { get; set; }
        public double AlignmentRotation { get; set; }
        public double FaceStrength { get; set; }
        public double SkinSmoothing { get; set; }
        public double Brightness { get; set; }
        public double ShadowLift { get; set; }
    }

    public class EnhancePipelineProgress
    {
        public int Percent { get; set; }
        public string Status { get; set; } = string.Empty;
        public string Step { get; set; } = string.Empty;
    }

    public class EnhancePipelineService
    {
        private const int SimulatedStepDelayMs = 320;

        public async Task RunAsync(EnhancePipelineSettings settings, IProgress<EnhancePipelineProgress> progress, CancellationToken token)
        {
            var steps = BuildSteps(settings);
            int totalWeight = 0;
            foreach (var step in steps) totalWeight += step.weight;
            if (totalWeight <= 0) totalWeight = 1;

            int completedWeight = 0;
            foreach (var step in steps)
            {
                token.ThrowIfCancellationRequested();
                progress?.Report(new EnhancePipelineProgress
                {
                    Percent = (int)Math.Round((completedWeight * 100.0) / totalWeight),
                    Status = step.status,
                    Step = step.step
                });

                await Task.Delay(SimulatedStepDelayMs, token);
                completedWeight += step.weight;

                progress?.Report(new EnhancePipelineProgress
                {
                    Percent = (int)Math.Round((completedWeight * 100.0) / totalWeight),
                    Status = step.status,
                    Step = step.step
                });
            }
        }

        private static List<(string step, string status, int weight)> BuildSteps(EnhancePipelineSettings settings)
        {
            var steps = new List<(string step, string status, int weight)>
            {
                ("Load Source", "Loading source image", 10)
            };

            if (settings.UseDraftPreview)
            {
                steps.Add(("Draft Preview", "Preparing draft preview", 8));
            }

            if (settings.HealingEnabled)
            {
                steps.Add(("LaMa Inpainting", "Healing brush", 14));
            }

            if (settings.AlignmentEnabled)
            {
                steps.Add(("Alignment", "Aligning face & guides", 10));
            }

            if (settings.FaceStrength > 0.1)
            {
                steps.Add(("GFPGAN Restore", "Restoring face", 14));
            }

            if (settings.SkinSmoothing > 0.1)
            {
                steps.Add(("Skin Retouch", "Smoothing skin", 10));
            }

            if (Math.Abs(settings.Brightness) > 0.1 || settings.ShadowLift > 0.1)
            {
                steps.Add(("Relighting", "Relighting adjustments", 10));
            }

            steps.Add(("Composite", "Compositing layers", 12));
            steps.Add(("Final Export", "Exporting full resolution", 12));

            return steps;
        }
    }
}
