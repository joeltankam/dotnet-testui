using System.IO.Pipes;

using TestUI.Backends.Processes;
using TestUI.Backends.Projects;
using TestUI.Contracts;
using TestUI.Engine;

namespace TestUI.Backends.Relay;

/// <summary>
/// Runs Microsoft.Testing.Platform projects with the real <c>dotnet test</c>, and listens to what the test application
/// tells it. Used when JSON-RPC cannot serve a request.
/// </summary>
public sealed class RelayBackend : ITestBackend
{
    private const string TargetsVariable = "CustomAfterMicrosoftCommonTargets";
    private const byte InProgress = 7;
    private const int Success = 0;
    private const int TestsFailed = 2;
    private const int NoTests = 8;

    /// <inheritdoc />
    public string Name => "dotnet test (relay)";

    /// <inheritdoc />
    public string? GetUnsupportedReason(TestModule testModule, TestOptions options)
    {
        ArgumentNullException.ThrowIfNull(testModule);

        if (testModule.Platform is not TestPlatform.TestingPlatform)
        {
            return "the project does not use Microsoft.Testing.Platform.";
        }

        return testModule.ProjectPath is null ? "it needs a project, not only an assembly." : null;
    }

    /// <inheritdoc />
    public async Task DiscoverAsync(TestModule testModule, TestOptions options, IBackendSink sink, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(testModule);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(sink);

        // Other arguments can ask for reports or coverage, which make no sense without a run.
        List<string> arguments = ["--list-tests", .. options.BuildArguments];

        if (options.TargetFramework is { } framework)
        {
            arguments.AddRange(["--framework", framework]);
        }

        await RunCommandAsync(testModule, options, arguments, [], sink, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task RunAsync(BackendRunRequest request, IBackendSink sink, RunCancellation cancellation)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(sink);

        var (user, application) = DotnetTest.GetUserArguments(request.Options, request.ApplyFilters);

        if (request.Tests is not null)
        {
            var uids = request.Tests.Select(test => test.Key.Uid).ToList();
            DotnetTest.CheckFilter(string.Join(' ', uids), string.Empty);
            application = [.. application, "--filter-uid", .. uids];
        }

        // Stopping dotnet test cleanly needs Ctrl+C, which cannot be sent on every system, so its processes are ended.
        await RunCommandAsync(request.Module, request.Options, user, application, sink, cancellation.Stop).ConfigureAwait(false);
    }

    private async Task RunCommandAsync(
        TestModule testModule,
        TestOptions options,
        List<string> arguments,
        List<string> applicationArguments,
        IBackendSink sink,
        CancellationToken stop)
    {
        var reporter = new Reporter(testModule, Name, sink, stop);
        var listener = new PipeListener((pipe, _) => reporter.ConnectAsync(pipe));
        await using var ownedListener = listener.ConfigureAwait(false);
        List<string> command = ["--project", testModule.ProjectPath!, "--no-build"];

        if (testModule.TargetFramework is { } framework && options.TargetFramework is null)
        {
            command.AddRange(["--framework", framework]);
        }

        command.AddRange(arguments);

        if (applicationArguments.Count > 0)
        {
            command.AddRange(["--", .. applicationArguments]);
        }

        var environment = new Dictionary<string, string>
        {
            [TargetsVariable] = Path.Combine(DotnetTest.ExtensionDirectory, "TestUI.Relay.targets"),
            ["TESTUI_NEXT_TARGETS"] = Environment.GetEnvironmentVariable(TargetsVariable) ?? string.Empty,
            ["TESTUI_RELAY"] = Path.Combine(DotnetTest.ExtensionDirectory, "TestUI.Relay.dll"),
            ["TESTUI_PIPE"] = listener.Name,
        };
        var process = DotnetTest.Start(testModule, options, command, environment);
        await using var ownedProcess = process.ConfigureAwait(false);

        try
        {
            await process.WaitForExitAsync(stop).ConfigureAwait(false);
        }
        finally
        {
            await listener.CompleteAsync().ConfigureAwait(false);
            await reporter.CompleteAsync().ConfigureAwait(false);
        }

        // Without a session, the application did not run at all. With another exit code, it did not end normally.
        if (!reporter.HasSession || process.ExitCode is not (Success or TestsFailed or NoTests))
        {
            throw new TestProcessException($"dotnet test ended with exit code {process.ExitCode}.{Environment.NewLine}{process.LastOutput}");
        }
    }

    private sealed class Reporter(TestModule testModule, string backend, IBackendSink sink, CancellationToken stop)
    {
        private readonly Lazy<SourceLocator> _locator = new(() => SourceLocator.Load(testModule.AssemblyPath));
        private readonly List<PipeListener> _applications = [];
        private volatile bool _hasSession;

        public bool HasSession => _hasSession;

        /// <summary>Answers the relay: opens a pipe for the test application, connected to the pipe of the SDK.</summary>
        public Task ConnectAsync(NamedPipeServerStream relay)
        {
            using var reader = new BinaryReader(relay);
            using var writer = new BinaryWriter(relay);
            var sdkPipe = reader.ReadString();
            var application = new PipeListener((pipe, _) => ForwardAsync(pipe, sdkPipe));

            lock (_applications)
            {
                _applications.Add(application);
            }

            writer.Write(application.Name);
            writer.Flush();

            return Task.CompletedTask;
        }

        public async Task CompleteAsync()
        {
            foreach (var application in _applications)
            {
                await application.CompleteAsync().ConfigureAwait(false);
                await application.DisposeAsync().ConfigureAwait(false);
            }
        }

        private async Task ForwardAsync(NamedPipeServerStream application, string sdkPipe)
        {
            var sdk = new NamedPipeClientStream(".", sdkPipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await using var ownedSdk = sdk.ConfigureAwait(false);
            await sdk.ConnectAsync(stop).ConfigureAwait(false);

            while (await PipeProtocol.ReadAsync(application, stop).ConfigureAwait(false) is { } message)
            {
                var id = PipeProtocol.GetId(message);
                var isForSdk = true;

                foreach (var backendEvent in Map(id, message))
                {
                    // The SDK did not ask for running tests, and would count them as results.
                    isForSdk &= backendEvent is not TestReported { Details.Status: TestStatus.Running };
                    await sink.ReportAsync(backendEvent, stop).ConfigureAwait(false);
                }

                if (!isForSdk)
                {
                    await application.WriteAsync(PipeProtocol.Acknowledgement, stop).ConfigureAwait(false);
                    continue;
                }

                await sdk.WriteAsync(message, stop).ConfigureAwait(false);

                if (await PipeProtocol.ReadAsync(sdk, stop).ConfigureAwait(false) is not { } answer)
                {
                    return;
                }

                await application.WriteAsync(id == PipeProtocol.Handshake ? PipeProtocol.RequestDetails(answer) : answer, stop).ConfigureAwait(false);
            }
        }

        private IEnumerable<BackendEvent> Map(int id, byte[] message)
        {
            switch (id)
            {
                case PipeProtocol.Handshake:
                    _hasSession = true;
                    return [new TestProcessStarted(testModule.Key, backend, GetProcessId(message))];
                case PipeProtocol.DiscoveredTests:
                    return PipeProtocol.GetFields(message).GetList(3).Select(MapDiscovered);
                case PipeProtocol.TestResults:
                    var results = PipeProtocol.GetFields(message);
                    return results.GetList(3).Select(MapSuccess).Concat(results.GetList(4).Select(MapFailure)).OfType<BackendEvent>();
                case PipeProtocol.FileArtifacts:
                    return PipeProtocol.GetFields(message).GetList(3).Select(file =>
                    {
                        var path = file.GetString(1) ?? string.Empty;
                        var test = file.GetString(4) is { Length: > 0 } uid ? new TestKey(testModule.Key, uid) : (TestKey?)null;
                        return new FileProduced(testModule.Key, path, file.GetString(2) ?? Path.GetFileName(path), file.GetString(7), test);
                    });
                default:
                    return [];
            }
        }

        /// <summary>Reads the first property of a handshake, which has its own format: the process id, as text.</summary>
        private static int GetProcessId(byte[] message)
        {
            const int Start = (2 * sizeof(int)) + sizeof(ushort);
            var length = BitConverter.ToInt32(message, Start + 1);

            return message[Start] == 0 && int.TryParse(message.AsSpan(Start + 1 + sizeof(int), length), out var processId) ? processId : 0;
        }

        private TestReported MapDiscovered(PipeProtocol.Fields test)
        {
            var typeName = test.GetString(6) ?? string.Empty;
            var typeNamespace = test.GetString(5) ?? string.Empty;
            var fullName = typeNamespace.Length > 0 ? $"{typeNamespace}.{typeName}" : typeName;
            var method = TestNames.RemoveParameters(test.GetString(7) ?? string.Empty);
            var descriptor = new TestDescriptor(CreateKey(test), TestNames.GetShortName(test.GetString(2) ?? string.Empty, fullName))
            {
                Namespace = typeNamespace,
                ClassName = typeName,
                MethodName = method,
                Categories = [.. test.GetList(8).Select(trait => TestNames.GetCategory(trait.GetString(1) ?? string.Empty, trait.GetString(2)))],
                Location = test.GetString(3) is { Length: > 0 } file && test.GetInt32(4) is { } line
                    ? new SourceLocation(file, line)
                    : _locator.Value.Find(fullName, method),
            };

            return new TestReported(testModule.Key, new TestDetails(descriptor, TestStatus.NotRun));
        }

        private TestReported? MapSuccess(PipeProtocol.Fields test)
        {
            if (test.GetByte(10) is 1)
            {
                return null;
            }

            var status = test.GetByte(3) switch
            {
                1 => TestStatus.Passed,
                2 => TestStatus.Skipped,
                InProgress => TestStatus.Running,
                _ => TestStatus.Inconclusive,
            };

            return new TestReported(testModule.Key, new TestDetails(Describe(test), status)
            {
                Duration = GetDuration(test),
                Message = test.GetString(5),
                StandardOutput = test.GetString(6),
                StandardError = test.GetString(7),
            });
        }

        private TestReported? MapFailure(PipeProtocol.Fields test)
        {
            if (test.GetByte(13) is 1)
            {
                return null;
            }

            var exceptions = test.GetList(6);

            return new TestReported(testModule.Key, new TestDetails(Describe(test), test.GetByte(3) is 6 ? TestStatus.Aborted : TestStatus.Failed)
            {
                Duration = GetDuration(test),
                Message = string.Join(Environment.NewLine, exceptions.Select(exception => exception.GetString(1)).Prepend(test.GetString(5)).Where(text => !string.IsNullOrEmpty(text)).Distinct()),
                StackTrace = string.Join(Environment.NewLine, exceptions.Select(exception => exception.GetString(3)).Where(text => !string.IsNullOrEmpty(text))),
                StandardOutput = test.GetString(7),
                StandardError = test.GetString(8),
                Expected = test.GetString(10),
                Actual = test.GetString(11),
            });
        }

        private static TimeSpan? GetDuration(PipeProtocol.Fields test)
        {
            return test.GetInt64(4) is { } ticks ? TimeSpan.FromTicks(ticks) : null;
        }

        private TestKey CreateKey(PipeProtocol.Fields test)
        {
            return new TestKey(testModule.Key, test.GetString(1) ?? string.Empty);
        }

        /// <summary>A result has no class or location. The engine knows them from the discovery.</summary>
        private TestDescriptor Describe(PipeProtocol.Fields test)
        {
            return new TestDescriptor(CreateKey(test), test.GetString(2) ?? string.Empty);
        }
    }
}
