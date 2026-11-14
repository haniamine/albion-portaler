using System.Text;

namespace AlbionPortaler.Client.Tests;

// Builds minimal Photon UDP payloads (one reliable command, Protocol18 body) so
// the parser can be tested without real captures, which contain player data.
internal static class PhotonPacketBuilder
{
    private const byte OperationRequest = 2;
    private const byte OperationResponse = 3;
    private const byte Event = 4;

    public static byte[] AlbionEvent(short albionEventCode, params (byte Key, object Value)[] parameters)
    {
        var body = new List<byte> { 1 };
        AppendParameters(body, parameters.Append(((byte)252, (object)albionEventCode)));
        return Packet(Event, body);
    }

    public static byte[] Request(short albionOperationCode, params (byte Key, object Value)[] parameters)
    {
        var body = new List<byte> { 1 };
        AppendParameters(body, parameters.Append(((byte)253, (object)albionOperationCode)));
        return Packet(OperationRequest, body);
    }

    public static byte[] Response(short albionOperationCode, params (byte Key, object Value)[] parameters)
    {
        // Photon opcode, return code (int16), debug message typed as null.
        var body = new List<byte> { 1, 0, 0, 8 };
        AppendParameters(body, parameters.Append(((byte)253, (object)albionOperationCode)));
        return Packet(OperationResponse, body);
    }

    private static void AppendParameters(List<byte> body, IEnumerable<(byte Key, object Value)> parameters)
    {
        var list = parameters.ToList();
        body.Add((byte)list.Count);
        foreach (var (key, value) in list)
        {
            body.Add(key);
            AppendValue(body, value);
        }
    }

    private static void AppendValue(List<byte> body, object value)
    {
        switch (value)
        {
            case string text:
                var bytes = Encoding.UTF8.GetBytes(text);
                body.Add(7);
                AppendCompressedUInt(body, (uint)bytes.Length);
                body.AddRange(bytes);
                break;
            case short number:
                body.Add(4);
                body.Add((byte)number);
                body.Add((byte)(number >> 8));
                break;
            case int number and >= 0 and <= byte.MaxValue:
                body.Add(11);
                body.Add((byte)number);
                break;
            case long number:
                // Compressed long: zigzag-encoded varint.
                body.Add(10);
                var zigzag = (ulong)((number << 1) ^ (number >> 63));
                while (zigzag >= 0x80)
                {
                    body.Add((byte)(zigzag | 0x80));
                    zigzag >>= 7;
                }

                body.Add((byte)zigzag);
                break;
            default:
                throw new ArgumentException($"Unsupported value type {value.GetType().Name}.");
        }
    }

    private static void AppendCompressedUInt(List<byte> body, uint value)
    {
        while (value >= 0x80)
        {
            body.Add((byte)(value | 0x80));
            value >>= 7;
        }

        body.Add((byte)value);
    }

    private static byte[] Packet(byte messageType, List<byte> body)
    {
        const int commandHeaderLength = 12;
        var packet = new List<byte>
        {
            0, 1, // peer id
            0, // flags: not encrypted, no CRC
            1, // command count
            0, 0, 0, 0, // timestamp
            0, 0, 0, 0, // challenge
            6, 0, 1, 0 // reliable command, channel 0, flags, reserved
        };

        packet.AddRange(BigEndian(commandHeaderLength + 2 + body.Count));
        packet.AddRange(BigEndian(1)); // sequence number
        packet.Add(0xF3);
        packet.Add(messageType);
        packet.AddRange(body);
        return packet.ToArray();
    }

    // One payload with an encrypted event (0xF3, 0x84, filler) of each given length.
    public static byte[] EncryptedEvents(params int[] lengths)
    {
        var packet = new List<byte> { 0, 1, 0, (byte)lengths.Length, 0, 0, 0, 0, 0, 0, 0, 0 };
        foreach (var length in lengths)
        {
            packet.AddRange(new byte[] { 6, 0, 1, 0 });
            packet.AddRange(BigEndian(12 + length));
            packet.AddRange(BigEndian(1));
            packet.AddRange(EncryptedMessage(length));
        }

        return packet.ToArray();
    }

    // An encrypted event of `length` bytes split into fragment commands, one per payload.
    public static IEnumerable<byte[]> FragmentedEncryptedEvent(int length, int fragmentSize, int startSequence)
    {
        var message = EncryptedMessage(length);
        var count = (length + fragmentSize - 1) / fragmentSize;
        for (var index = 0; index < count; index++)
        {
            var chunk = message.Skip(index * fragmentSize).Take(fragmentSize).ToArray();
            var packet = new List<byte> { 0, 1, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 8, 0, 1, 0 };
            packet.AddRange(BigEndian(12 + 20 + chunk.Length));
            packet.AddRange(BigEndian(startSequence + index));
            packet.AddRange(BigEndian(startSequence));
            packet.AddRange(BigEndian(count));
            packet.AddRange(BigEndian(index));
            packet.AddRange(BigEndian(length));
            packet.AddRange(BigEndian(index * fragmentSize));
            packet.AddRange(chunk);
            yield return packet.ToArray();
        }
    }

    private static byte[] EncryptedMessage(int length)
    {
        var message = Enumerable.Repeat((byte)0x5A, length).ToArray();
        message[0] = 0xF3;
        message[1] = 0x80 | Event;
        return message;
    }

    private static byte[] BigEndian(int value)
    {
        return new[] { (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value };
    }
}
