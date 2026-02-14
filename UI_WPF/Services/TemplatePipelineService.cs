using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace UI_WPF.Services
{
    public class TemplatePipelineSettings
    {
        public int TemplateTypeIndex { get; set; }
        public bool ClothesEnabled { get; set; }
        public int ClothesModeIndex { get; set; }
        public bool AutoAlign { get; set; }
        public int BackgroundIndex { get; set; }
    }

    public class TemplatePipelineProgress
    {
        public int Percent { get; set; }
        public string Status { get; set; } = string.Empty;
        public string Step { get; set; } = string.Empty;
    }

    public class TemplatePipelineService
    {
        private const int SimulatedStepDelayMs = 350;

        public async Task RunAsync(TemplatePipelineSettings settings, bool includeExport, IProgress<TemplatePipelineProgress> progress, CancellationToken token)
        {
            var steps = BuildSteps(settings, includeExport);
            int totalWeight = 0;
            foreach (var step in steps) totalWeight += step.weight;
            if (totalWeight <= 0) totalWeight = 1;

            int completedWeight = 0;
            foreach (var step in steps)
            {
                token.ThrowIfCancellationRequested();
                progress?.Report(new TemplatePipelineProgress
                {
                    Percent = (int)Math.Round((completedWeight * 100.0) / totalWeight),
                    Status = step.status,
                    Step = step.step
                });

                await Task.Delay(SimulatedStepDelayMs, token);
                completedWeight += step.weight;

                progress?.Report(new TemplatePipelineProgress
                {
                    Percent = (int)Math.Round((completedWeight * 100.0) / totalWeight),
                    Status = step.status,
                    Step = step.step
                });
            }
        }

        private static List<(string step, string status, int weight)> BuildSteps(TemplatePipelineSettings settings, bool includeExport)
        {
            var steps = new List<(string step, string status, int weight)>
            {
                ("Transparent Person", "Prepare subject", 10),
                ($"Template Background ({BackgroundName(settings.BackgroundIndex)})", "Apply template background", 15)
            };

            if (settings.ClothesEnabled)
            {
                steps.Add(($"Clothes Change ({ClothesModeName(settings.ClothesModeIndex)})", "Clothes change", 25));
            }
            else
            {
                steps.Add(("Clothes Change (Skipped)", "Clothes change skipped", 5));
            }

            if (settings.AutoAlign)
            {
                steps.Add(("Alignment (Geometry + Landmarks)", "Alignment", 15));
            }
            else
            {
                steps.Add(("Alignment (Skipped)", "Alignment skipped", 5));
            }

            steps.Add(("Quality Check", "Quality check", 15));

            if (includeExport)
            {
                steps.Add(("Final Export", "Exporting", 20));
            }

            steps.Add(("Finalize", "Finalize", 10));
            return steps;
        }

        private static string ClothesModeName(int index)
        {
            return index switch
            {
                1 => "IDM-VTON",
                _ => "Lite VTON"
            };
        }

        private static string BackgroundName(int index)
        {
            return index switch
            {
                1 => "Blue",
                2 => "Gray",
                3 => "Image",
                _ => "White"
            };
        }
    }
}
