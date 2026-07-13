using N2kSim.Core.Pgns;

namespace N2kSim.Tests;

public class N2kMessageTests
{
    [Fact]
    public void SendPayload_Layout_Is_Prio_Pgn_Dst_Len_Data()
    {
        var data = new byte[] { 0x2A, 0x01, 0x01, 0xFF, 0xFF, 0x00, 0xF0, 0xFF };
        var msg = new N2kMessage(Priority: 2, Pgn: 128259, Destination: N2kMessage.Broadcast, Data: data);

        var payload = msg.ToActisenseSendPayload();

        // priority | PGN (3, little-endian) | dst | len | data
        Assert.Equal(
            new byte[] { 0x02, 0x03, 0xF5, 0x01, 0xFF, 0x08,
                         0x2A, 0x01, 0x01, 0xFF, 0xFF, 0x00, 0xF0, 0xFF },
            payload);
    }

    [Fact]
    public void Pgn_Is_Encoded_Little_Endian_For_130306()
    {
        var msg = new N2kMessage(2, 130306, N2kMessage.Broadcast, new byte[8]);
        var payload = msg.ToActisenseSendPayload();
        // 130306 = 0x01FD02 -> 02 FD 01
        Assert.Equal(0x02, payload[1]);
        Assert.Equal(0xFD, payload[2]);
        Assert.Equal(0x01, payload[3]);
    }

    [Fact]
    public void SendPayload_RoundTrips()
    {
        var original = new N2kMessage(2, 130306, N2kMessage.Broadcast, new byte[] { 1, 2, 3, 4 });

        var parsed = N2kMessage.FromActisenseSendPayload(original.ToActisenseSendPayload());

        Assert.Equal(original.Priority, parsed.Priority);
        Assert.Equal(original.Pgn, parsed.Pgn);
        Assert.Equal(original.Destination, parsed.Destination);
        Assert.Equal(original.Data, parsed.Data);
    }

    [Theory]
    [InlineData(new byte[] { 1, 2, 3 })]
    [InlineData(new byte[] { 8, 3, 245, 1, 255, 0 })]
    [InlineData(new byte[] { 2, 3, 245, 1, 255, 2, 1 })]
    public void Invalid_SendPayload_Is_Rejected(byte[] payload)
    {
        Assert.False(N2kMessage.TryFromActisenseSendPayload(payload, out _));
        Assert.Throws<FormatException>(() => N2kMessage.FromActisenseSendPayload(payload));
    }
}
