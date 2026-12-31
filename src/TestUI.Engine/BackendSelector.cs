using TestUI.Contracts;

namespace TestUI.Engine;

/// <summary>Chooses the backend of a module: the first one that supports it, or the next when that one cannot start.</summary>
internal sealed class BackendSelector(IReadOnlyList<ITestBackend> backends, IEngineLog log)
{
    /// <exception cref="BackendUnavailableException">No backend could handle the module.</exception>
    public async Task InvokeAsync(
        TestModule module,
        TestOptions options,
        Func<ITestBackend, Task> action,
        CancellationToken cancellationToken)
    {
        var reasons = new List<string>();

        foreach (var backend in backends)
        {
            if (backend.GetUnsupportedReason(module, options) is { } reason)
            {
                reasons.Add($"{backend.Name}: {reason}");
                continue;
            }

            try
            {
                await action(backend).ConfigureAwait(false);
                return;
            }
            catch (BackendUnavailableException exception)
            {
                reasons.Add($"{backend.Name}: {exception.Message}");
                await log.WriteAsync(LogSeverity.Warning, module.Name, $"{backend.Name} is not available: {exception.Message}", cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        throw new BackendUnavailableException(string.Join(System.Environment.NewLine, reasons));
    }
}
