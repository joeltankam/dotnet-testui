using System.IO.Pipes;

using Microsoft.VisualStudio.TestPlatform.ObjectModel;

namespace TestUI.Shared;

/// <summary>Sends events from a VSTest extension to TestUI. A lost connection never disturbs the tests.</summary>
internal sealed class LiveEventSender : IDisposable
{
    private const int ConnectionTimeout = 5000;

    private readonly object _gate = new();
    private readonly NamedPipeClientStream? _pipe;
    private BinaryWriter? _writer;

    public LiveEventSender()
    {
        var name = Environment.GetEnvironmentVariable(LiveEvent.PipeVariable);

        if (string.IsNullOrEmpty(name))
        {
            return;
        }

        try
        {
            _pipe = new NamedPipeClientStream(".", name, PipeDirection.Out);
            _pipe.Connect(ConnectionTimeout);
            _writer = new BinaryWriter(_pipe);
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or UnauthorizedAccessException)
        {
            _pipe?.Dispose();
        }
    }

    public static LiveEvent Describe(LiveEventKind kind, TestCase test)
    {
        return new LiveEvent
        {
            Kind = kind,
            Id = test.Id.ToString("N"),
            FullyQualifiedName = test.FullyQualifiedName ?? string.Empty,
            DisplayName = test.DisplayName ?? string.Empty,
            ManagedType = GetProperty(test, "TestCase.ManagedType"),
            ManagedMethod = GetProperty(test, "TestCase.ManagedMethod"),
            File = test.CodeFilePath ?? string.Empty,
            Number = test.LineNumber,
            Traits = [.. test.Traits.Select(trait => new KeyValuePair<string, string>(trait.Name, trait.Value ?? string.Empty))],
        };
    }

    public void Send(LiveEvent liveEvent)
    {
        lock (_gate)
        {
            try
            {
                if (_writer is not null)
                {
                    liveEvent.Write(_writer);
                }
            }
            catch (IOException)
            {
                _writer = null;
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _writer = null;
            _pipe?.Dispose();
        }
    }

    private static string GetProperty(TestCase test, string id)
    {
        var property = test.Properties.FirstOrDefault(candidate => candidate.Id == id);

        return property is null ? string.Empty : test.GetPropertyValue(property) as string ?? string.Empty;
    }
}
