using TestUI.Backends.Processes;
using TestUI.Backends.Projects;
using TestUI.Contracts;
using TestUI.Engine;
using TestUI.Shared;

namespace TestUI.Backends.VSTest;

/// <summary>
/// Runs VSTest projects with <c>dotnet test</c>. A logger reports the results and a data collector reports the starts,
/// from two processes. The id of the test joins them.
/// </summary>
public sealed class VSTestBackend : ITestBackend
{
    /// <inheritdoc />
    public string Name => "dotnet test (VSTest)";

    /// <inheritdoc />
    public string? GetUnsupportedReason(TestModule testModule, TestOptions options)
    {
        ArgumentNullException.ThrowIfNull(testModule);

        return testModule.Platform is TestPlatform.VSTest ? null : "the project does not use VSTest.";
    }

    /// <inheritdoc />
    public async Task DiscoverAsync(TestModule testModule, TestOptions options, IBackendSink sink, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(testModule);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(sink);

        var (user, application) = DotnetTest.GetUserArguments(options, keepFilters: false);
        await RunCommandAsync(testModule, options, ["--list-tests", .. user], application, sink, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task RunAsync(BackendRunRequest request, IBackendSink sink, RunCancellation cancellation)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(sink);

        var (user, application) = DotnetTest.GetUserArguments(request.Options, request.ApplyFilters);
        List<string> arguments = ["--collect", "testui", .. user];

        if (request.Tests is not null)
        {
            var filter = string.Join('|', request.Tests.Select(test => $"FullyQualifiedName={EscapeFilter(TestUid.GetFullyQualifiedName(test.Key.Uid))}").Distinct());

            if (request.Module.ProjectPath is not null)
            {
                filter = EscapeProperty(filter);
            }

            arguments.AddRange(["--filter", DotnetTest.CheckFilter(filter, filter)]);
        }

        // VSTest has no request to stop that works on every system, so stopping ends the processes.
        await RunCommandAsync(request.Module, request.Options, arguments, application, sink, cancellation.Stop).ConfigureAwait(false);
    }

    private static async Task RunCommandAsync(
        TestModule testModule,
        TestOptions options,
        List<string> arguments,
        List<string> applicationArguments,
        IBackendSink sink,
        CancellationToken stop)
    {
        using var reporter = new Reporter(testModule, sink, stop);
        var listener = new PipeListener(reporter.ReadAsync);
        await using var ownedListener = listener.ConfigureAwait(false);
        List<string> command = [testModule.ProjectPath ?? testModule.AssemblyPath];

        if (testModule.ProjectPath is not null)
        {
            command.Add("--no-build");
        }

        if (testModule is { ProjectPath: not null, TargetFramework: { } framework } && options.TargetFramework is null)
        {
            command.AddRange(["--framework", framework]);
        }

        command.AddRange(["--logger", "testui", "--test-adapter-path", DotnetTest.ExtensionDirectory, .. arguments]);

        if (applicationArguments.Count > 0)
        {
            command.AddRange(["--", .. applicationArguments]);
        }

        var process = DotnetTest.Start(testModule, options, command, new Dictionary<string, string> { [LiveEvent.PipeVariable] = listener.Name });
        await using var ownedProcess = process.ConfigureAwait(false);
        await process.WaitForExitAsync(stop).ConfigureAwait(false);
        await listener.CompleteAsync().ConfigureAwait(false);

        // The exit code also reports failed tests. Only the last message tells that the command did its work.
        if (!reporter.IsCompleted)
        {
            throw new TestProcessException($"dotnet test ended with exit code {process.ExitCode}.{Environment.NewLine}{process.LastOutput}");
        }
    }

    /// <summary>Escapes the characters that have a meaning in a VSTest filter.</summary>
    internal static string EscapeFilter(string value)
    {
        return string.Concat(value.Select(character => character is '\\' or '(' or ')' or '&' or '|' or '=' or '!' or '~' ? $"\\{character}" : $"{character}"));
    }

    /// <summary>Escapes the characters that MSBuild interprets, because dotnet test gives the filter to a project as a property.</summary>
    internal static string EscapeProperty(string value)
    {
        return value.Replace("%", "%25", StringComparison.Ordinal).Replace("\"", "%22", StringComparison.Ordinal).Replace(";", "%3B", StringComparison.Ordinal);
    }

    private sealed class Reporter(TestModule testModule, IBackendSink sink, CancellationToken cancellationToken) : IDisposable
    {
        private readonly SemaphoreSlim _order = new(1);
        private readonly Lazy<SourceLocator> _locator = new(() => SourceLocator.Load(testModule.AssemblyPath));
        private readonly HashSet<string> _finished = [];
        private volatile bool _isCompleted;

        public bool IsCompleted => _isCompleted;

        public void Dispose()
        {
            _order.Dispose();
        }

        public async Task ReadAsync(Stream pipe, CancellationToken _)
        {
            using var reader = new BinaryReader(pipe);

            while (true)
            {
                LiveEvent liveEvent;

                try
                {
                    liveEvent = LiveEvent.Read(reader);
                }
                catch (EndOfStreamException)
                {
                    return;
                }

                // Two pipes are read at the same time. Deciding and reporting together keeps a start from following its result.
                await _order.WaitAsync(cancellationToken).ConfigureAwait(false);

                try
                {
                    if (Map(liveEvent) is { } backendEvent)
                    {
                        await sink.ReportAsync(backendEvent, cancellationToken).ConfigureAwait(false);
                    }
                }
                finally
                {
                    _order.Release();
                }
            }
        }

        private static TestStatus GetStatus(string outcome)
        {
            return outcome switch
            {
                "Passed" => TestStatus.Passed,
                "Failed" => TestStatus.Failed,
                "Skipped" => TestStatus.Skipped,
                _ => TestStatus.Inconclusive,
            };
        }

        private static string? NullIfEmpty(string value)
        {
            return value.Length == 0 ? null : value;
        }

        private BackendEvent? Map(LiveEvent liveEvent)
        {
            switch (liveEvent.Kind)
            {
                case LiveEventKind.Discovered:
                    return new TestReported(testModule.Key, new TestDetails(Describe(liveEvent), TestStatus.NotRun));
                case LiveEventKind.Started:
                    // The two processes are not synchronized: a result can overtake a start.
                    return _finished.Contains(liveEvent.Id) ? null : new TestReported(testModule.Key, new TestDetails(Describe(liveEvent), TestStatus.Running));
                case LiveEventKind.Finished:
                    _finished.Add(liveEvent.Id);
                    return new TestReported(testModule.Key, new TestDetails(Describe(liveEvent), GetStatus(liveEvent.Outcome))
                    {
                        Duration = TimeSpan.FromTicks(liveEvent.DurationTicks),
                        Message = NullIfEmpty(liveEvent.Message),
                        StackTrace = NullIfEmpty(liveEvent.StackTrace),
                        StandardOutput = NullIfEmpty(liveEvent.StandardOutput),
                        StandardError = NullIfEmpty(liveEvent.StandardError),
                    });
                case LiveEventKind.ProcessStarted:
                    return new TestProcessStarted(testModule.Key, "dotnet test (VSTest)", liveEvent.Number);
                default:
                    _isCompleted = true;
                    return null;
            }
        }

        private TestDescriptor Describe(LiveEvent liveEvent)
        {
            var (typeName, method) = GetNames(liveEvent);
            var (typeNamespace, className) = TestNames.SplitType(typeName);

            return new TestDescriptor(
                new TestKey(testModule.Key, TestUid.Create(liveEvent.Id, liveEvent.FullyQualifiedName)),
                TestNames.GetShortName(liveEvent.DisplayName, typeName))
            {
                Namespace = typeNamespace,
                ClassName = className,
                MethodName = method,
                Categories = [.. liveEvent.Traits.Select(trait => TestNames.GetCategory(trait.Key, trait.Value))],
                Location = liveEvent.File.Length > 0 && liveEvent.Number > 0
                    ? new SourceLocation(liveEvent.File, liveEvent.Number)
                    : _locator.Value.Find(typeName, method),
            };
        }

        private static (string TypeName, string Method) GetNames(LiveEvent liveEvent)
        {
            if (liveEvent.ManagedType.Length > 0)
            {
                return (liveEvent.ManagedType, TestNames.RemoveParameters(liveEvent.ManagedMethod));
            }

            var (typeName, method) = TestNames.SplitType(liveEvent.FullyQualifiedName);

            return (typeName, TestNames.RemoveParameters(method));
        }
    }
}

/// <summary>
/// Id of a VSTest test: its VSTest id, which is unique, and its full name, which is all that a filter understands.
/// </summary>
internal static class TestUid
{
    private const char Separator = ' ';

    public static string Create(string id, string fullyQualifiedName)
    {
        return $"{id}{Separator}{fullyQualifiedName}";
    }

    public static string GetFullyQualifiedName(string uid)
    {
        return uid[(uid.IndexOf(Separator, StringComparison.Ordinal) + 1)..];
    }
}
