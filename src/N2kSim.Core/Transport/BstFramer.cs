namespace N2kSim.Core.Transport;

/// <summary>A decoded BST frame: the command byte and its unescaped payload.</summary>
public readonly record struct BstFrame(byte Command, byte[] Payload);

/// <summary>
/// Actisense / NGT-1 "BST" binary framing. A frame is
/// <c>DLE STX &lt;command&gt; &lt;len&gt; [data...] &lt;checksum&gt; DLE ETX</c>, where any
/// <c>0x10</c> (DLE) byte inside command/len/data/checksum is doubled, and the checksum makes
/// <c>(command + len + Σdata + checksum) mod 256 == 0</c>.
/// </summary>
public static class BstFramer
{
    public const byte Dle = 0x10;
    public const byte Stx = 0x02;
    public const byte Etx = 0x03;
    public const byte N2kMsgSend = 0x94;
    public const byte N2kMsgReceived = 0x93;

    public static byte ChecksumOf(byte command, ReadOnlySpan<byte> payload)
    {
        var sum = command + payload.Length;
        foreach (var b in payload)
            sum += b;
        return (byte)((256 - (sum % 256)) % 256);
    }

    public static byte[] Frame(byte command, ReadOnlySpan<byte> payload)
    {
        var len = (byte)payload.Length;
        var checksum = ChecksumOf(command, payload);

        var output = new List<byte>(payload.Length + 8) { Dle, Stx };
        AppendEscaped(output, command);
        AppendEscaped(output, len);
        foreach (var b in payload)
            AppendEscaped(output, b);
        AppendEscaped(output, checksum);
        output.Add(Dle);
        output.Add(Etx);
        return output.ToArray();
    }

    private static void AppendEscaped(List<byte> output, byte value)
    {
        output.Add(value);
        if (value == Dle)
            output.Add(Dle);
    }

    /// <summary>Parses the first complete frame in <paramref name="frame"/>.</summary>
    public static BstFrame ParseFrame(ReadOnlySpan<byte> frame) => ParseAll(frame, out _)[0];

    public static List<BstFrame> ParseAll(ReadOnlySpan<byte> data) => ParseAll(data, out _);

    /// <summary>
    /// Parses every complete frame in <paramref name="data"/>. <paramref name="consumed"/> is set
    /// to the index just past the last complete frame, so a streaming caller can retain the tail.
    /// </summary>
    public static List<BstFrame> ParseAll(ReadOnlySpan<byte> data, out int consumed)
    {
        var result = new List<BstFrame>();
        consumed = 0;
        var i = 0;

        while (i < data.Length)
        {
            if (data[i] != Dle || i + 1 >= data.Length)
            {
                i++;
                continue;
            }
            if (data[i + 1] != Stx)
            {
                i++;
                continue;
            }

            i += 2;
            var bytes = new List<byte>();
            var complete = false;

            while (i < data.Length)
            {
                var b = data[i];
                if (b == Dle)
                {
                    if (i + 1 >= data.Length)
                        break;
                    var next = data[i + 1];
                    if (next == Etx)
                    {
                        i += 2;
                        complete = true;
                        break;
                    }
                    if (next == Dle)
                    {
                        bytes.Add(Dle);
                        i += 2;
                        continue;
                    }
                    i++; // stray DLE; skip it
                    continue;
                }

                bytes.Add(b);
                i++;
            }

            if (!complete)
                break;

            consumed = i;
            if (bytes.Count >= 3)
            {
                var command = bytes[0];
                var declaredLength = bytes[1];
                var checksum = bytes[^1];
                var payload = bytes.GetRange(2, bytes.Count - 3).ToArray();
                if (declaredLength == payload.Length && checksum == ChecksumOf(command, payload))
                    result.Add(new BstFrame(command, payload));
            }
        }

        return result;
    }
}

/// <summary>Streaming BST frame parser that buffers across <see cref="Feed"/> calls.</summary>
public sealed class BstParser
{
    private const int MaximumEscapedFrameLength = 520;
    private readonly List<byte> _buffer = new();

    public IReadOnlyList<BstFrame> Feed(byte[] data)
    {
        _buffer.AddRange(data);
        var frames = BstFramer.ParseAll(_buffer.ToArray(), out var consumed);
        if (consumed > 0)
            _buffer.RemoveRange(0, consumed);
        TrimIncompleteBuffer();
        return frames;
    }

    private void TrimIncompleteBuffer()
    {
        var start = FindPotentialFrameStart(0);
        if (start < 0)
        {
            _buffer.Clear();
            return;
        }
        if (start > 0)
            _buffer.RemoveRange(0, start);

        while (_buffer.Count > MaximumEscapedFrameLength)
        {
            var next = FindPotentialFrameStart(2);
            if (next >= 0)
            {
                _buffer.RemoveRange(0, next);
                continue;
            }

            var retainDle = _buffer[^1] == BstFramer.Dle;
            _buffer.Clear();
            if (retainDle)
                _buffer.Add(BstFramer.Dle);
        }
    }

    private int FindPotentialFrameStart(int offset)
    {
        for (var i = offset; i < _buffer.Count; i++)
        {
            if (_buffer[i] == BstFramer.Dle &&
                (i == _buffer.Count - 1 || _buffer[i + 1] == BstFramer.Stx))
                return i;
        }
        return -1;
    }
}
