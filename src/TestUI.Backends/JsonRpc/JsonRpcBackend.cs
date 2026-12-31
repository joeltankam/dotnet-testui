using Microsoft.Testing.Platform.ServerMode.Client;

using TestUI.Contracts;
using TestUI.Engine;

namespace TestUI.Backends.JsonRpc;

/// <summary>Runs Microsoft.Testing.Platform applications through their public JSON-RPC server mode.</summary>
public sealed class JsonRpcBackend : ITestBackend
{
    /// <inheritdoc />
    public string Name => "JSON-RPC";

    /// <inheritdoc />
    public string? GetUnsupportedReason(TestModule testModule, TestOptions options)
    {
        ArgumentNullException.ThrowIfNull(testModule);
        ArgumentNullException.ThrowIfNull(options);

        if (testModule.Platform is not TestPlatform.TestingPlatform)
        {
            return "the project does not use Microsoft.Testing.Platform.";
        }

        return options.SdkArguments.Count > 0 ? $"only dotnet test understands {options.SdkArguments[0]}." : null;
    }

    /// <inheritdoc />
    public async Task DiscoverAsync(TestModule testModule, TestOptions options, IBackendSink sink, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(testModule);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(sink);

        // Arguments can ask for reports or coverage, which make no sense without a run.
        var reporter = new Reporter(testModule, sink, cancellationToken);
        await using var server = await ServerModeProcess.StartAsync(testModule, options, [], reporter.Attach, cancellationToken).ConfigureAwait(false);

        try
        {
            await server.Client.DiscoverTestsAsync(cancellationToken).ConfigureAwait(false);
            await server.ExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (MtpServerConnectionClosedException exception)
        {
            throw await server.GetFailureAsync(exception, cancellationToken).ConfigureAwait(false);
        }
        catch (MtpServerErrorException exception)
        {
            throw new TestProcessException(exception.Message, exception);
        }
    }

    /// <inheritdoc />
    public async Task RunAsync(BackendRunRequest request, IBackendSink sink, RunCancellation cancellation)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(sink);

        var options = request.Options;
        var arguments = request.ApplyFilters ? options.ApplicationArguments.Concat(options.FilterArguments) : options.ApplicationArguments;
        var reporter = new Reporter(request.Module, sink, cancellation.Kill);
        await using var server = await ServerModeProcess.StartAsync(request.Module, options, arguments, reporter.Attach, cancellation.Stop).ConfigureAwait(false);
        await sink.ReportAsync(new TestProcessStarted(request.Module.Key, Name, server.ProcessId), cancellation.Kill).ConfigureAwait(false);

        try
        {
            var result = await SendRunAsync(server.Client, request, cancellation.Stop).ConfigureAwait(false);
            reporter.ReportFiles(result.Artifacts);
            await server.ExitAsync(cancellation.Kill).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellation.Kill.IsCancellationRequested)
        {
            // The application received the request to stop. It ends when the current tests allow it, unless it is killed.
            await server.ExitAsync(cancellation.Kill).ConfigureAwait(false);
            throw;
        }
        catch (MtpServerConnectionClosedException exception)
        {
            throw await server.GetFailureAsync(exception, cancellation.Kill).ConfigureAwait(false);
        }
        catch (MtpServerErrorException exception)
        {
            throw new TestProcessException(exception.Message, exception);
        }
    }

    private static Task<MtpRunResult> SendRunAsync(MtpServerClient client, BackendRunRequest request, CancellationToken stop)
    {
        if (request.Tests is not null)
        {
            return client.RunTestsAsync([.. request.Tests.Select(test => test.Key.Uid)], stop);
        }

        // Some frameworks ignore a tree filter given on the command line in this mode.
        return request is { ApplyFilters: true, Options.TreeFilter: { } filter }
            ? client.RunTestsWithFilterAsync(filter, stop)
            : client.RunTestsAsync(stop);
    }

    private sealed class Reporter(TestModule testModule, IBackendSink sink, CancellationToken cancellationToken)
    {
        private readonly TestNodeMapper _mapper = new(testModule);
        private readonly HashSet<string> _files = [];

        public void Attach(MtpServerClient client)
        {
            client.TestNodesUpdated += (_, updated) =>
            {
                foreach (var change in updated.Changes)
                {
                    if (_mapper.Map(change) is { } details)
                    {
                        Report(new TestReported(testModule.Key, details));
                    }
                }
            };
            client.AttachmentsReceived += (_, received) => ReportFiles(received.Attachments);
            client.LogReceived += (_, log) =>
            {
                if (log.Level is "Warning" or "Error" or "Critical")
                {
                    Report(new BackendMessage(testModule.Key, log.Level is "Warning" ? LogSeverity.Warning : LogSeverity.Error, log.Message));
                }
            };
        }

        public void ReportFiles(IReadOnlyList<MtpAttachment> attachments)
        {
            foreach (var attachment in attachments)
            {
                if (attachment.Uri is { Length: > 0 } path && _files.Add(path))
                {
                    Report(new FileProduced(testModule.Key, path, attachment.DisplayName ?? Path.GetFileName(path), attachment.Type));
                }
            }
        }

        private void Report(BackendEvent backendEvent)
        {
            var pending = sink.ReportAsync(backendEvent, cancellationToken);

            if (!pending.IsCompletedSuccessfully)
            {
                // The client raises events on its reading loop. Blocking it is what slows the test process down.
#pragma warning disable VSTHRD002
                pending.AsTask().GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
            }
        }
    }
}
