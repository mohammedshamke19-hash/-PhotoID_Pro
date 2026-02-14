namespace UI_WPF.Models;

/// <summary>
/// Request DTO passed from ViewModel → Service → Engine
/// </summary>
public sealed class PipelineRequest
{
    /// <summary>Input image path</summary>
    public string InputPath { get; init; } = "";
    
    /// <summary>Output image path (auto-generated if empty)</summary>
    public string OutputPath { get; init; } = "";

    /// <summary>Pipeline mode: auto, capture, background, template</summary>
    public string PipelineMode { get; init; } = "auto";
    
    /// <summary>Face restoration: auto, on, off</summary>
    public string FaceRestore { get; init; } = "auto";
    
    /// <summary>Relighting: auto, histogram, clahe, off</summary>
    public string Relighting { get; init; } = "auto";
    
    /// <summary>Relighting strength (0-100)</summary>
    public int RelightingStrength { get; init; } = 35;

    /// <summary>Background removal model: auto, birefnet_portrait, birefnet_hr, birefnet_lite2k, u2net</summary>
    public string BgRemovalModel { get; init; } = "auto";
    
    /// <summary>Background color: transparent, white, blue, gray, or hex #RRGGBB</summary>
    public string BgColor { get; init; } = "white";
    
    /// <summary>Upscale: auto, x4_lite, x4_plus, off</summary>
    public string Upscale { get; init; } = "auto";
    
    /// <summary>Target output size (longest edge)</summary>
    public int TargetSize { get; init; } = 1024;
    
    /// <summary>Auto-align face: on, off</summary>
    public string AutoAlign { get; init; } = "on";
    
    /// <summary>Template type: passport, id, license, custom</summary>
    public string TemplateType { get; init; } = "id";

    /// <summary>Convert to JSON string for CLI</summary>
    public string ToJson()
    {
        return System.Text.Json.JsonSerializer.Serialize(this, new System.Text.Json.JsonSerializerOptions
        {
            PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.SnakeCaseLower,
            WriteIndented = false
        });
    }
}

/// <summary>
/// Result from Python Engine
/// </summary>
public sealed record EngineResult(
    bool Ok,
    string OutputPath,
    string RawJson,
    string? ErrorMessage = null
)
{
    public static EngineResult Success(string outputPath, string json) =>
        new(true, outputPath, json);

    public static EngineResult Failure(string error) =>
        new(false, "", "", error);
}
