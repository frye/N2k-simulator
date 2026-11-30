using System.Globalization;
using System.Text;
using N2kSim.Core.Logs;
using N2kSim.Core.Pgns;
using N2kSim.Core.Transport;

namespace N2kSim.Tests;

public class CanAsciiFrameEncoderTests
{
    private static readonly DateTime Timestamp = new(2026, 1, 2, 17, 33, 21, 107, DateTimeKind.Utc);

    [Fact]
    public void Matches_Actisense_Ascii_Raw_Example_With_Invariant_Formatting()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fi-FI");
            var message = new N2kMessage(6, 0x1F513, 0xFF, [1, 0x2F, 0x30, 0x70, 0, 0x2F, 0x30, 0x70]);
            var actual = new CanAsciiFrameEncoder(0x23, () => Timestamp).Encode(message);
            Assert.Equal("17:33:21.107 R 19F51323 01 2F 30 70 00 2F 30 70\r\n", Encoding.ASCII.GetString(actual));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Preserves_All_Current_Pgns_And_Both_Wind_References()
    {
        var messages = FullMessages();
        Assert.Equal(12, messages.Count);
        Assert.Equal(11, messages.Select(message => message.Pgn).Distinct().Count());
        var encoder = new CanAsciiFrameEncoder(0x23, () => Timestamp);
        foreach (var message in messages)
        {
            var decoded = Decode(encoder.Encode(message));
            Assert.Equal(message.Pgn, decoded.Pgn);
            Assert.Equal(message.Priority, decoded.Priority);
            Assert.Equal(message.Destination, decoded.Destination);
            Assert.Equal(message.Data, decoded.Data);
        }
    }

    [Fact]
    public void Encodes_Destination_In_Pdu1_Header()
    {
        var message = new N2kMessage(3, 59904, 42, [0x14, 0xF0, 1]);
        var line = Encoding.ASCII.GetString(new CanAsciiFrameEncoder(0x23, () => Timestamp).Encode(message));
        Assert.Contains(" R 0CEA2A23 ", line);
        var decoded = Decode(Encoding.ASCII.GetBytes(line));
        Assert.Equal(message.Pgn, decoded.Pgn);
        Assert.Equal(message.Destination, decoded.Destination);
        Assert.Equal(message.Data, decoded.Data);
    }

    [Fact]
    public void Rejects_Payloads_That_Require_Fast_Packet_Support()
    {
        var message = new N2kMessage(3, 129029, 0xFF, new byte[43]);
        Assert.Throws<ArgumentException>(() => new CanAsciiFrameEncoder().Encode(message));
    }

    internal static IReadOnlyList<N2kMessage> FullMessages()
    {
        var values = new Dictionary<int, double>
        {
            [0] = 46177, [1] = 5, [2] = 30, [3] = 14, [4] = -30, [5] = 12,
            [13] = 90, [15] = 18, [17] = 25, [18] = -10, [19] = 5, [20] = 3,
            [32] = 6, [48] = 47.5, [49] = -122.4, [50] = 90, [51] = 5,
        };
        var record = new LogRecord(values[0], values);
        var state = new ChannelState();
        state.Apply(record);
        return PgnMapper.Map(record, state, includeSystemTime: true).ToArray();
    }

    internal static N2kMessage Decode(byte[] bytes)
    {
        var text = Encoding.ASCII.GetString(bytes);
        Assert.EndsWith("\r\n", text);
        var fields = text.TrimEnd('\r', '\n').Split(' ');
        Assert.Equal("R", fields[1]);
        var id = uint.Parse(fields[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var pgn = (int)((id >> 8) & 0x3FFFF);
        byte destination = 0xFF;
        if (((pgn >> 8) & 0xFF) < 240)
        {
            destination = (byte)pgn;
            pgn &= 0x3FF00;
        }
        var data = fields.Skip(3).Select(field => byte.Parse(field, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray();
        return new N2kMessage((byte)((id >> 26) & 7), pgn, destination, data);
    }
}
