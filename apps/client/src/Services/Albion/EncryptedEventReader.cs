using System.Buffers.Binary;

namespace AlbionPortaler.Client.Services.Albion;

// Lists the encrypted Photon events in UDP payloads, by size. Their contents cannot
// be read (the key is exchanged per connection), and the vendored PhotonParser skips
// them, so this reads only the framing: 12-byte packet header, then commands of
// type 6 (reliable), 7 (unreliable, +4 bytes) or 8 (fragment, +20 bytes) whose
// message starts with a signature byte and the message type (0x84 = encrypted event).
public sealed class EncryptedEventReader
{
    private const int PacketHeaderLength = 12;
    private const int CommandHeaderLength = 12;
    private const int FragmentHeaderLength = 20;
    private const byte EncryptedEvent = 0x80 | 4;
    private const int MaxPendingFragments = 64;

    private readonly Dictionary<int, Fragmented> _fragments = new();

    private sealed class Fragmented
    {
        public required byte[] Buffer { get; init; }
        public required int Expected { get; init; }
        public int Received { get; set; }
    }

    // Lengths of the encrypted events completed by this payload (signature byte included).
    public List<int> Read(byte[] payload)
    {
        var lengths = new List<int>();
        if (payload.Length < PacketHeaderLength)
        {
            return lengths;
        }

        var commandCount = payload[3];
        var offset = PacketHeaderLength;
        for (var index = 0; index < commandCount && offset + CommandHeaderLength <= payload.Length; index++)
        {
            var type = payload[offset];
            var length = BinaryPrimitives.ReadInt32BigEndian(payload.AsSpan(offset + 4, 4));
            if (length < CommandHeaderLength || offset + length > payload.Length)
            {
                break;
            }

            var body = payload.AsSpan(offset + CommandHeaderLength, length - CommandHeaderLength);
            switch (type)
            {
                case 6:
                    AddIfEncrypted(body, lengths);
                    break;
                case 7 when body.Length >= 4:
                    AddIfEncrypted(body[4..], lengths);
                    break;
                case 8 when body.Length >= FragmentHeaderLength:
                    ReadFragment(body, lengths);
                    break;
            }

            offset += length;
        }

        return lengths;
    }

    private void ReadFragment(ReadOnlySpan<byte> body, List<int> lengths)
    {
        var start = BinaryPrimitives.ReadInt32BigEndian(body);
        var count = BinaryPrimitives.ReadInt32BigEndian(body[4..]);
        var total = BinaryPrimitives.ReadInt32BigEndian(body[12..]);
        var fragmentOffset = BinaryPrimitives.ReadInt32BigEndian(body[16..]);
        var chunk = body[FragmentHeaderLength..];
        if (count <= 0 || total <= 0 || total > 1 << 20 || fragmentOffset < 0 || fragmentOffset + chunk.Length > total)
        {
            return;
        }

        if (!_fragments.TryGetValue(start, out var message))
        {
            if (_fragments.Count >= MaxPendingFragments)
            {
                // Lost fragments never complete; start over rather than grow.
                _fragments.Clear();
            }

            message = new Fragmented { Buffer = new byte[total], Expected = count };
            _fragments[start] = message;
        }

        chunk.CopyTo(message.Buffer.AsSpan(fragmentOffset));
        if (++message.Received == message.Expected)
        {
            _fragments.Remove(start);
            AddIfEncrypted(message.Buffer, lengths);
        }
    }

    private static void AddIfEncrypted(ReadOnlySpan<byte> message, List<int> lengths)
    {
        if (message.Length >= 2 && message[1] == EncryptedEvent)
        {
            lengths.Add(message.Length);
        }
    }
}
