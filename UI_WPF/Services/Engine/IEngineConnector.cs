using System.Threading;
using System.Threading.Tasks;
using UI_WPF.Models;

namespace UI_WPF.Services.Engine;

/// <summary>
/// Interface for executing AI pipeline via different backends
/// </summary>
public interface IEngineConnector
{
    /// <summary>
    /// Execute pipeline request
    /// </summary>
    /// <param name="request">Pipeline configuration</param>
    /// <param name="ct">Cancellation token</param>
    /// <returns>Result with output path and status</returns>
    Task<EngineResult> RunAsync(PipelineRequest request, CancellationToken ct = default);

    /// <summary>
    /// Check if the engine is available and ready
    /// </summary>
    Task<bool> IsAvailableAsync();
}
