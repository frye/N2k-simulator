using N2kSim.Core.Transport;

namespace N2kSim.Tests;

public class BstFramerTests
{
    // Worked example from the protocol reference §3.4 (PGN 127250 placeholder).
    private static readonly byte[] WorkedPayload =
        { 0x02, 0x12, 0xF1, 0x01, 0xFF, 0x08, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF };

    private static readonly byte[] WorkedFrame =
    {
        0x10, 0x02, 0x94, 0x0E, 0x02, 0x12, 0xF1, 0x01, 0xFF, 0x08,
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x59, 0x10, 0x03,
    };

    [Fact]
    public void Frame_Matches_Protocol_Worked_Example()
    {
        var frame = BstFramer.Frame(BstFramer.N2kMsgSend, WorkedPayload);
        Assert.Equal(WorkedFrame, frame);
    }

    [Fact]
    public void Checksum_Makes_Sum_Zero_Mod_256()
    {
        var cksum = BstFramer.ChecksumOf(BstFramer.N2kMsgSend, WorkedPayload);
        Assert.Equal(0x59, cksum);

        int sum = BstFramer.N2kMsgSend + WorkedPayload.Length + cksum;
        foreach (var b in WorkedPayload) sum += b;
        Assert.Equal(0, sum % 256);
    }

    [Fact]
    public void Dle_Bytes_In_Payload_Are_Doubled()
    {
        // payload {0x10, 0x10}, len 2; checksum = (256 - (0x94+2+0x10+0x10) % 256) % 256 = 0x4A
        var frame = BstFramer.Frame(BstFramer.N2kMsgSend, new byte[] { 0x10, 0x10 });
        Assert.Equal(
            new byte[] { 0x10, 0x02, 0x94, 0x02, 0x10, 0x10, 0x10, 0x10, 0x4A, 0x10, 0x03 },
            frame);
    }

    [Fact]
    public void ParseFrame_Recovers_Command_And_Payload()
    {
        var parsed = BstFramer.ParseFrame(WorkedFrame);
        Assert.Equal(BstFramer.N2kMsgSend, parsed.Command);
        Assert.Equal(WorkedPayload, parsed.Payload);
    }

    [Fact]
    public void Frame_Then_Parse_RoundTrips_With_Escaped_Bytes()
    {
        var payload = new byte[] { 0x01, 0x10, 0x02, 0x10, 0x10, 0x99 };
        var frame = BstFramer.Frame(BstFramer.N2kMsgSend, payload);
        var parsed = BstFramer.ParseFrame(frame);
        Assert.Equal(BstFramer.N2kMsgSend, parsed.Command);
        Assert.Equal(payload, parsed.Payload);
    }

    [Fact]
    public void Parser_Feed_Yields_Frames_From_Stream()
    {
        var stream = new List<byte>();
        stream.AddRange(BstFramer.Frame(BstFramer.N2kMsgSend, WorkedPayload));
        stream.AddRange(BstFramer.Frame(BstFramer.N2kMsgSend, new byte[] { 0x10, 0x10 }));

        var parser = new BstParser();
        var frames = parser.Feed(stream.ToArray());

        Assert.Equal(2, frames.Count);
        Assert.Equal(WorkedPayload, frames[0].Payload);
        Assert.Equal(new byte[] { 0x10, 0x10 }, frames[1].Payload);
    }

    [Fact]
    public void Parser_Buffers_Fragmented_Frame()
    {
        var parser = new BstParser();

        Assert.Empty(parser.Feed(WorkedFrame[..7]));
        var frames = parser.Feed(WorkedFrame[7..]);

        Assert.Single(frames);
        Assert.Equal(WorkedPayload, frames[0].Payload);
    }

    [Fact]
    public void Parser_Rejects_Bad_Checksum()
    {
        var corrupted = WorkedFrame.ToArray();
        corrupted[^3] ^= 0x01;

        Assert.Empty(BstFramer.ParseAll(corrupted));
    }

    [Fact]
    public void Parser_Discards_Oversized_Incomplete_Frame_And_Recovers()
    {
        var parser = new BstParser();
        var malformed = new byte[2048];
        malformed[0] = BstFramer.Dle;
        malformed[1] = BstFramer.Stx;
        Array.Fill(malformed, (byte)0x01, 2, malformed.Length - 2);

        Assert.Empty(parser.Feed(malformed));
        var frames = parser.Feed(WorkedFrame);

        Assert.Single(frames);
        Assert.Equal(WorkedPayload, frames[0].Payload);
    }

    [Fact]
    public void Parser_Discards_Unframed_Noise_And_Recovers()
    {
        var parser = new BstParser();

        Assert.Empty(parser.Feed(new byte[4096]));
        var frames = parser.Feed(WorkedFrame);

        Assert.Single(frames);
        Assert.Equal(WorkedPayload, frames[0].Payload);
    }
}
