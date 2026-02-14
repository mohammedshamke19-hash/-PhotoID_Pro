using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Serilog;
using UI_WPF.Models;

namespace UI_WPF.Services.Engine;

/// <summary>
/// Executes AI pipeline via Python CLI
/// Calls: python src/pipeline/manager.py --image ... --out ... --config "{json}" --print-json
/// </summary>
public sealed class PythonCliConnector : IEngineConnector
{
    private readonly string _pythonPath;
    private readonly string _scriptPath;
    private readonly string _workingDir;
    private readonly SemaphoreSlim _semaphore; // Queue: one at a time

    public PythonCliConnector(string? pythonPath = null, string? engineRoot = null)
    {
        // Default engine root (AI Engine folder)
        var aiEnginePath = engineRoot ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            "AI Engin"
        );

        // Default Python path (prefer engine venv if present)
        _pythonPath = ResolvePythonPath(pythonPath, aiEnginePath);
        
        // Working directory is src folder (for relative imports with -m)
        _workingDir = Path.Combine(aiEnginePath, "src");
        _scriptPath = "pipeline.manager"; // Module path (not file path)
        
        // Limit concurrent executions (1 for Low/Mid tier systems)
        _semaphore = new SemaphoreSlim(1, 1);
        
        DebugLog($"Initialized. Python: {_pythonPath}, WorkDir: {_workingDir}");
    }

    public async Task<EngineResult> RunAsync(PipelineRequest request, CancellationToken ct = default)
    {
        // Validate input
        DebugLog($"RunAsync Start: {request.InputPath}");
        if (string.IsNullOrEmpty(request.InputPath) || !File.Exists(request.InputPath))
        {
            DebugLog($"Input not found: {request.InputPath}");
            return EngineResult.Failure($"Input file not found: {request.InputPath}");
        }

        // Generate output path if not specified
        var outputPath = request.OutputPath;
        if (string.IsNullOrEmpty(outputPath))
        {
            var inputDir = Path.GetDirectoryName(request.InputPath) ?? "";
            var inputName = Path.GetFileNameWithoutExtension(request.InputPath);
            outputPath = Path.Combine(inputDir, $"{inputName}_processed.png");
        }

        // Wait for queue (one process at a time)
        await _semaphore.WaitAsync(ct);
        
        try
        {
            return await ExecutePythonAsync(request, outputPath, ct);
        }
        finally
        {
            _semaphore.Release();
        }
    }

    private async Task<EngineResult> ExecutePythonAsync(PipelineRequest request, string outputPath, CancellationToken ct)
    {
        // Build arguments using -m to run as module
        var configJson = request.ToJson();

        var inputName = Path.GetFileName(request.InputPath);
        var outputName = Path.GetFileName(outputPath);
        Log.Information("[PythonCLI] Running pipeline: {Mode}, input: {Input}, output: {Output}", request.PipelineMode, inputName, outputName);
        DebugLog($"Executing pipeline: {request.PipelineMode}, input: {inputName}, output: {outputName}");

        var psi = new ProcessStartInfo
        {
            FileName = _pythonPath,
            WorkingDirectory = _workingDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        psi.ArgumentList.Add("-m");
        psi.ArgumentList.Add(_scriptPath);
        psi.ArgumentList.Add("--image");
        psi.ArgumentList.Add(request.InputPath);
        psi.ArgumentList.Add("--out");
        psi.ArgumentList.Add(outputPath);
        psi.ArgumentList.Add("--config");
        psi.ArgumentList.Add(configJson);
        psi.ArgumentList.Add("--print-json");

        // Add PYTHONPATH for imports
        psi.Environment["PYTHONPATH"] = _workingDir;

        try
        {
            using var process = new Process { StartInfo = psi };
            process.Start();

            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();

            // Wait for process with cancellation
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromMinutes(5)); // 5 minute timeout

            try
            {
                await process.WaitForExitAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                return EngineResult.Failure("Operation cancelled or timed out");
            }

            var stdout = await outputTask;
            var stderr = await errorTask;

            if (process.ExitCode != 0)
            {
                Log.Error("[PythonCLI] Exit code {Code}: {Error}", process.ExitCode, stderr);
                DebugLog($"ExitCode: {process.ExitCode}, Stderr: {stderr}");
                return EngineResult.Failure($"Python error (exit {process.ExitCode}): {stderr}");
            }

            // Try to parse JSON result
            if (!string.IsNullOrEmpty(stdout))
            {
                try
                {
                    using var doc = JsonDocument.Parse(stdout);
                    var root = doc.RootElement;
                    
                    if (root.TryGetProperty("ok", out var okProp) && okProp.GetBoolean())
                    {
                        // Python returns "output" not "output_path"
                        var outPath = root.TryGetProperty("output", out var pathProp) 
                            ? pathProp.GetString() ?? outputPath 
                            : outputPath;
                        
                        return EngineResult.Success(outPath, stdout);
                    }
                    else if (root.TryGetProperty("error", out var errProp))
                    {
                        return EngineResult.Failure(errProp.GetString() ?? "Unknown error");
                    }
                }
                catch (JsonException)
                {
                    // Not JSON, treat stdout as success indicator
                }
            }

            // If output file exists, consider it success
            if (File.Exists(outputPath))
            {
                return EngineResult.Success(outputPath, stdout);
            }

            return EngineResult.Failure($"Output file not created. Stderr: {stderr}");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "[PythonCLI] Exception running Python");
            DebugLog($"Exception: {ex}");
            return EngineResult.Failure($"Exception: {ex.Message}");
        }
    }

    public async Task<bool> IsAvailableAsync()
    {
        try
        {
            // Check Python is available
            var psi = new ProcessStartInfo
            {
                FileName = _pythonPath,
                Arguments = "--version",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true
            };

            using var process = Process.Start(psi);
            if (process == null) return false;
            
            await process.WaitForExitAsync();
            
            // Check script exists (as directory package)
            var pipelineDir = Path.Combine(_workingDir, "pipeline");
            return process.ExitCode == 0 && Directory.Exists(pipelineDir);
        }
        catch
        {
            return false;
        }
    }

    private void DebugLog(string message)
    {
        try
        {
            var logPath = Path.Combine(_workingDir, "..", "debug_connector.log");
            File.AppendAllText(logPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [connector] {message}{Environment.NewLine}");
        }
        catch { }
    }

    private static string ResolvePythonPath(string? pythonPath, string engineRoot)
    {
        if (!string.IsNullOrWhiteSpace(pythonPath))
            return pythonPath;

        var venvCandidates = new[]
        {
            Path.Combine(engineRoot, ".venv", "Scripts", "python.exe"),
            Path.Combine(engineRoot, ".venv", "bin", "python")
        };

        foreach (var candidate in venvCandidates)
        {
            if (File.Exists(candidate))
                return candidate;
        }

        return FindPython();
    }

    private static string FindPython()
    {
        // Try common Python paths
        var candidates = new[]
        {
            "python",
            "python3",
            @"C:\Python311\python.exe",
            @"C:\Python310\python.exe",
            @"C:\Users\" + Environment.UserName + @"\AppData\Local\Programs\Python\Python311\python.exe",
            @"C:\Users\" + Environment.UserName + @"\AppData\Local\Programs\Python\Python310\python.exe"
        };

        foreach (var candidate in candidates)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = candidate,
                    Arguments = "--version",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true
                };
                using var p = Process.Start(psi);
                p?.WaitForExit(2000);
                if (p?.ExitCode == 0) return candidate;
            }
            catch { }
        }

        return "python"; // Fallback
    }
}
