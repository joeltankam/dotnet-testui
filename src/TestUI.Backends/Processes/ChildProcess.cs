using System.ComponentModel;
using System.Diagnostics;

using TestUI.Engine;

namespace TestUI.Backends.Processes;

/// <summary>A child process whose output is read line by line.</summary>
internal sealed class ChildProcess : IAsyncDisposable
{
    private const int KeptLines = 200;

    private static readonly TimeSpan _killTimeout = TimeSpan.FromSeconds(5);

    private readonly Process _process;
    private readonly Queue<string> _lastLines = new();
    private readonly Task _output;

    private ChildProcess(Process process, Action<string>? onLine)
    {
        _process = process;
        _output = Task.WhenAll(ReadAsync(process.StandardOutput, onLine), ReadAsync(process.StandardError, onLine));
    }

    public int Id => _process.Id;

    public int ExitCode => _process.ExitCode;

    /// <summary>The end of what the process wrote, to explain a failure.</summary>
    public string LastOutput
    {
        get
        {
            lock (_lastLines)
            {
                return string.Join(Environment.NewLine, _lastLines);
            }
        }
    }

    /// <summary>Explains the end of the process with its last output, or with the application control block that caused it.</summary>
    public TestProcessException GetFailure(string summary, Exception? cause = null)
    {
        var output = LastOutput;

        return ApplicationControl.IsBlock(output)
            ? new TestProcessException($"{ApplicationControl.Explanation}{Environment.NewLine}{output}", cause)
            : new TestProcessException($"{summary}{Environment.NewLine}{output}", cause);
    }

    /// <exception cref="Win32Exception">The process cannot be started.</exception>
    public static ChildProcess Start(
        string fileName,
        IEnumerable<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string>? environment = null,
        Action<string>? onLine = null)
    {
        var startInfo = new ProcessStartInfo(fileName, arguments)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true,
        };
        RemoveInheritedToolVariables(startInfo.Environment);

        foreach (var (name, value) in environment ?? new Dictionary<string, string>())
        {
            startInfo.Environment[name] = value;
        }

        var process = Process.Start(startInfo) ?? throw new InvalidOperationException($"{fileName} did not start.");
        process.StandardInput.Close();

        return new ChildProcess(process, onLine);
    }

    /// <summary>Waits for the end of the process and of its output. Kills it when canceled.</summary>
    public async Task WaitForExitAsync(CancellationToken kill)
    {
        try
        {
            await _process.WaitForExitAsync(kill).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            await KillAsync().ConfigureAwait(false);
            throw;
        }

        try
        {
            // A grandchild that outlives the process can keep the output open.
            await _output.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (!_process.HasExited)
        {
            await KillAsync().ConfigureAwait(false);
        }

        _process.Dispose();
    }

    /// <summary>
    /// The .NET CLI passes its own settings to its children. They would break a child that uses another SDK, or make
    /// a test application believe that it belongs to another run.
    /// </summary>
    private static void RemoveInheritedToolVariables(IDictionary<string, string?> environment)
    {
        var inherited = environment.Keys
            .Where(name => name.StartsWith("MSBuild", StringComparison.OrdinalIgnoreCase) || name.StartsWith("TESTINGPLATFORM_", StringComparison.OrdinalIgnoreCase))
            .ToList();

        inherited.ForEach(name => environment.Remove(name));
    }

    /// <summary>Kills the process and waits until it is gone, so that its files can be used again.</summary>
    private async Task KillAsync()
    {
        try
        {
            _process.Kill(entireProcessTree: true);
            await _process.WaitForExitAsync(CancellationToken.None).WaitAsync(_killTimeout, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or AggregateException or TimeoutException)
        {
            // It ended at the same moment, or the system does not let it end. Nothing more can be done.
        }
    }

    private async Task ReadAsync(StreamReader reader, Action<string>? onLine)
    {
        while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            lock (_lastLines)
            {
                _lastLines.Enqueue(line);

                if (_lastLines.Count > KeptLines)
                {
                    _lastLines.Dequeue();
                }
            }

            onLine?.Invoke(line);
        }
    }
}
