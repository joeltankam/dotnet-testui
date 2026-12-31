using System.Buffers.Binary;
using System.Text;

namespace TestUI.Backends.Relay;

/// <summary>
/// Reads the messages that a test application sends to <c>dotnet test</c>. Only the messages and fields that TestUI
/// needs are known. A message is a length, an id, and fields that have an id and a length, so the rest can be skipped.
/// </summary>
internal static class PipeProtocol
{
    public const int DiscoveredTests = 5;
    public const int TestResults = 6;
    public const int FileArtifacts = 7;
    public const int Handshake = 9;

    private const int HeaderLength = 2 * sizeof(int);
    private const byte IsIdeProperty = 9;

    /// <summary>The answer to every message except the handshake.</summary>
    public static ReadOnlyMemory<byte> Acknowledgement { get; } = new byte[] { sizeof(int), 0, 0, 0, 0, 0, 0, 0 };

    /// <summary>Reads one message, including its header.</summary>
    /// <returns>Null at the end of the stream.</returns>
    public static async Task<byte[]?> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        var length = new byte[sizeof(int)];

        if (await stream.ReadAtLeastAsync(length, length.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false) < length.Length)
        {
            return null;
        }

        var message = new byte[sizeof(int) + BinaryPrimitives.ReadInt32LittleEndian(length)];
        length.CopyTo(message, 0);
        await stream.ReadExactlyAsync(message.AsMemory(sizeof(int)), cancellationToken).ConfigureAwait(false);

        return message;
    }

    public static int GetId(byte[] message)
    {
        return BinaryPrimitives.ReadInt32LittleEndian(message.AsSpan(sizeof(int)));
    }

    /// <summary>Reads the fields of a message.</summary>
    public static Fields GetFields(byte[] message)
    {
        return Fields.Read(message.AsMemory(HeaderLength));
    }

    /// <summary>Adds the property that asks the application for locations, categories and running tests.</summary>
    public static byte[] RequestDetails(byte[] handshake)
    {
        var value = "true"u8;
        var result = new byte[handshake.Length + 1 + sizeof(int) + value.Length];
        handshake.CopyTo(result, 0);
        var property = result.AsSpan(handshake.Length);
        property[0] = IsIdeProperty;
        BinaryPrimitives.WriteInt32LittleEndian(property[1..], value.Length);
        value.CopyTo(property[(1 + sizeof(int))..]);

        var count = result.AsSpan(HeaderLength);
        BinaryPrimitives.WriteUInt16LittleEndian(count, (ushort)(BinaryPrimitives.ReadUInt16LittleEndian(count) + 1));
        BinaryPrimitives.WriteInt32LittleEndian(result, result.Length - sizeof(int));

        return result;
    }

    /// <summary>Fields of a message or of an element of a list.</summary>
    internal sealed class Fields
    {
        private readonly Dictionary<ushort, ReadOnlyMemory<byte>> _values = [];

        private int Length { get; set; }

        public static Fields Read(ReadOnlyMemory<byte> data)
        {
            var fields = new Fields();
            var position = sizeof(ushort);

            for (var count = BinaryPrimitives.ReadUInt16LittleEndian(data.Span); count > 0; count--)
            {
                var id = BinaryPrimitives.ReadUInt16LittleEndian(data.Span[position..]);
                var length = BinaryPrimitives.ReadInt32LittleEndian(data.Span[(position + sizeof(ushort))..]);
                position += sizeof(ushort) + sizeof(int);
                fields._values[id] = data.Slice(position, length);
                position += length;
            }

            fields.Length = position;

            return fields;
        }

        public string? GetString(ushort id)
        {
            return _values.TryGetValue(id, out var value) ? Encoding.UTF8.GetString(value.Span) : null;
        }

        public byte? GetByte(ushort id)
        {
            return _values.TryGetValue(id, out var value) ? value.Span[0] : null;
        }

        public int? GetInt32(ushort id)
        {
            return _values.TryGetValue(id, out var value) ? BinaryPrimitives.ReadInt32LittleEndian(value.Span) : null;
        }

        public long? GetInt64(ushort id)
        {
            return _values.TryGetValue(id, out var value) ? BinaryPrimitives.ReadInt64LittleEndian(value.Span) : null;
        }

        /// <summary>Reads a list whose elements have fields.</summary>
        public List<Fields> GetList(ushort id)
        {
            var elements = new List<Fields>();

            if (!_values.TryGetValue(id, out var value))
            {
                return elements;
            }

            var position = sizeof(int);

            for (var count = BinaryPrimitives.ReadInt32LittleEndian(value.Span); count > 0; count--)
            {
                var element = Read(value[position..]);
                elements.Add(element);
                position += element.Length;
            }

            return elements;
        }
    }
}
