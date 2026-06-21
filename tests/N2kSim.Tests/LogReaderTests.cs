using N2kSim.Core.Logs;

namespace N2kSim.Tests;

public class LogReaderTests
{
    [Fact]
    public void ParseHeader_Builds_Channel_Registry()
    {
        var registry = ChannelRegistry.Parse(
            "!Boat,Utc,BSP,AWA,AWS,TWA,TWS,TWD",
            "!boat,0,1,2,3,4,5,6");

        Assert.Equal("Utc", registry.NameFor(0));
        Assert.Equal("BSP", registry.NameFor(1));
        Assert.Equal("TWA", registry.NameFor(4));
        Assert.Equal("TWS", registry.NameFor(5));
        Assert.Null(registry.NameFor(999));
    }

    [Fact]
    public void TryParseRecord_Parses_Sparse_Pairs_Keyed_By_Channel()
    {
        Assert.True(LogReader.TryParseRecord("0,46177.0,1,5.0,4,-30,5,12.0", out var record));
        Assert.True(record.TryGet(1, out var bsp));
        Assert.Equal(5.0, bsp, 6);
        Assert.True(record.TryGet(4, out var twa));
        Assert.Equal(-30.0, twa, 6);
        Assert.True(record.TryGet(5, out var tws));
        Assert.Equal(12.0, tws, 6);
        Assert.Equal(OleDate.ToUtc(46177.0), record.Utc);
    }

    [Fact]
    public void TryParseRecord_Is_Order_Independent()
    {
        Assert.True(LogReader.TryParseRecord("0,46177.0,5,12.0,1,5.0,4,-30", out var record));
        Assert.True(record.TryGet(1, out var bsp));
        Assert.Equal(5.0, bsp, 6);
        Assert.True(record.TryGet(5, out var tws));
        Assert.Equal(12.0, tws, 6);
    }

    [Theory]
    [InlineData("!v12.7.16")]
    [InlineData("!Boat,Utc,BSP")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("0,46177.0,1")]      // odd token count
    [InlineData("1,5.0,4,-30")]      // missing channel 0 (no Utc)
    public void TryParseRecord_Rejects_NonData_Lines(string line)
    {
        Assert.False(LogReader.TryParseRecord(line, out _));
    }

    [Fact]
    public void TryParseRecord_Tolerates_Unknown_Channels()
    {
        Assert.True(LogReader.TryParseRecord("0,46177.0,999,1.23", out var record));
        Assert.True(record.TryGet(999, out var v));
        Assert.Equal(1.23, v, 6);
    }

    [Fact]
    public void ReadRecords_Skips_Headers_And_Blank_Lines()
    {
        var lines = new[]
        {
            "!Boat,Utc,BSP",
            "!boat,0,1",
            "!v12.7.16",
            "0,46177.0,1,5.0",
            "",
            "0,46177.1,1,6.0",
        };

        var records = LogReader.ReadRecords(lines).ToList();
        Assert.Equal(2, records.Count);
        Assert.True(records[0].TryGet(1, out var first));
        Assert.Equal(5.0, first, 6);
    }
}
