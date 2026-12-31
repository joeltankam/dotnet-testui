using System.Buffers;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TestUI.Hosting;

/// <summary>A command line given to TestUI.</summary>
/// <param name="WorkingDirectory">Directory that relative paths refer to.</param>
/// <param name="Arguments">Arguments of <c>dotnet test</c>.</param>
public sealed record LaunchRequest(string WorkingDirectory, IReadOnlyList<string> Arguments);

/// <summary>Lets a second launch in the same repository reuse the open window.</summary>
public static class LaunchChannel
{
    private const int MaxMessageLength = 1024 * 1024;
    private static readonly TimeSpan _sendTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Sends a request to the window of the repository.</summary>
    /// <returns>Whether a window accepted it.</returns>
    public static async Task<bool> TrySendAsync(LaunchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_sendTimeout);

        try
        {
            var pipe = new NamedPipeClientStream(".", GetPipeName(request.WorkingDirectory), PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await using var ownedPipe = pipe.ConfigureAwait(false);
            await pipe.ConnectAsync(TimeSpan.Zero, timeout.Token).ConfigureAwait(false);
            var message = JsonSerializer.SerializeToUtf8Bytes(request, LaunchJsonContext.Default.LaunchRequest);
            await pipe.WriteAsync(BitConverter.GetBytes(message.Length), timeout.Token).ConfigureAwait(false);
            await pipe.WriteAsync(message, timeout.Token).ConfigureAwait(false);
            var answer = new byte[1];

            return await pipe.ReadAsync(answer, timeout.Token).ConfigureAwait(false) == 1;
        }
        catch (Exception exception) when (exception is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>Receives the requests of a repository until canceled. Does nothing when another window already does.</summary>
    public static async Task ListenAsync(string workingDirectory, Func<LaunchRequest, Task> onRequest, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(onRequest);

        try
        {
            var pipe = new NamedPipeServerStream(
                GetPipeName(workingDirectory),
                PipeDirection.InOut,
                maxNumberOfServerInstances: 1,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await using var ownedPipe = pipe.ConfigureAwait(false);

            while (true)
            {
                await pipe.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);

                try
                {
                    if (await ReadAsync(pipe, cancellationToken).ConfigureAwait(false) is { } request)
                    {
                        await pipe.WriteAsync(new byte[] { 1 }, cancellationToken).ConfigureAwait(false);
                        await onRequest(request).ConfigureAwait(false);
                    }
                }
                catch (Exception exception) when (exception is IOException or JsonException)
                {
                    // The other side disappeared or is not TestUI.
                }

                pipe.Disconnect();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Another window of the same repository listens already.
        }
    }

    /// <summary>Finds the repository of a directory, or the directory itself outside of a repository.</summary>
    internal static string GetScope(string workingDirectory)
    {
        for (var directory = new DirectoryInfo(workingDirectory); directory is not null; directory = directory.Parent)
        {
            // In a worktree, .git is a file.
            if (Path.Exists(Path.Combine(directory.FullName, ".git")))
            {
                return directory.FullName;
            }
        }

        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(workingDirectory));
    }

    private static string GetPipeName(string workingDirectory)
    {
        var scope = GetScope(workingDirectory);
        var identity = $"{Environment.UserName}|{(OperatingSystem.IsLinux() ? scope : scope.ToUpperInvariant())}";

        // Short, because a pipe is a file with a limited path length on macOS and Linux.
        return $"testui-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(identity)))[..16]}";
    }

    private static async Task<LaunchRequest?> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        var header = new byte[sizeof(int)];
        await stream.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
        var length = BitConverter.ToInt32(header);

        if (length is <= 0 or > MaxMessageLength)
        {
            return null;
        }

        var buffer = ArrayPool<byte>.Shared.Rent(length);

        try
        {
            await stream.ReadExactlyAsync(buffer.AsMemory(0, length), cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize(buffer.AsSpan(0, length), LaunchJsonContext.Default.LaunchRequest);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}

[JsonSerializable(typeof(LaunchRequest))]
internal sealed partial class LaunchJsonContext : JsonSerializerContext;
