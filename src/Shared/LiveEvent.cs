namespace TestUI.Shared;

/// <summary>What the VSTest logger and data collector tell TestUI.</summary>
internal enum LiveEventKind : byte
{
    /// <summary>A test was found.</summary>
    Discovered = 1,

    /// <summary>A test started.</summary>
    Started = 2,

    /// <summary>A test finished.</summary>
    Finished = 3,

    /// <summary>The run or the discovery ended normally.</summary>
    Completed = 4,

    /// <summary>The test process started.</summary>
    ProcessStarted = 5,
}

/// <summary>
/// A message of the VSTest extensions. This file is compiled into both sides, and has no dependency because the
/// extensions are loaded into processes of the .NET SDK.
/// </summary>
internal sealed class LiveEvent
{
    /// <summary>Environment variable with the name of the pipe to connect to.</summary>
    public const string PipeVariable = "TESTUI_PIPE";

    public LiveEventKind Kind { get; set; }

    public string Id { get; set; } = string.Empty;

    public string FullyQualifiedName { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string ManagedType { get; set; } = string.Empty;

    public string ManagedMethod { get; set; } = string.Empty;

    public string File { get; set; } = string.Empty;

    /// <summary>Line of the test, or id of the test process.</summary>
    public int Number { get; set; }

    public string Outcome { get; set; } = string.Empty;

    public long DurationTicks { get; set; }

    public string Message { get; set; } = string.Empty;

    public string StackTrace { get; set; } = string.Empty;

    public string StandardOutput { get; set; } = string.Empty;

    public string StandardError { get; set; } = string.Empty;

    public List<KeyValuePair<string, string>> Traits { get; set; } = new();

    public static LiveEvent Read(BinaryReader reader)
    {
        var liveEvent = new LiveEvent
        {
            Kind = (LiveEventKind)reader.ReadByte(),
            Id = reader.ReadString(),
            FullyQualifiedName = reader.ReadString(),
            DisplayName = reader.ReadString(),
            ManagedType = reader.ReadString(),
            ManagedMethod = reader.ReadString(),
            File = reader.ReadString(),
            Number = reader.ReadInt32(),
            Outcome = reader.ReadString(),
            DurationTicks = reader.ReadInt64(),
            Message = reader.ReadString(),
            StackTrace = reader.ReadString(),
            StandardOutput = reader.ReadString(),
            StandardError = reader.ReadString(),
        };

        for (var count = reader.ReadInt32(); count > 0; count--)
        {
            liveEvent.Traits.Add(new KeyValuePair<string, string>(reader.ReadString(), reader.ReadString()));
        }

        return liveEvent;
    }

    public void Write(BinaryWriter writer)
    {
        writer.Write((byte)Kind);
        writer.Write(Id);
        writer.Write(FullyQualifiedName);
        writer.Write(DisplayName);
        writer.Write(ManagedType);
        writer.Write(ManagedMethod);
        writer.Write(File);
        writer.Write(Number);
        writer.Write(Outcome);
        writer.Write(DurationTicks);
        writer.Write(Message);
        writer.Write(StackTrace);
        writer.Write(StandardOutput);
        writer.Write(StandardError);
        writer.Write(Traits.Count);

        foreach (var trait in Traits)
        {
            writer.Write(trait.Key);
            writer.Write(trait.Value);
        }

        writer.Flush();
    }
}
