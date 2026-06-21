using N2kSim.Core.Transport;

namespace N2kSim.Tests;

public class DryRunTransportTests
{
    [Fact]
    public void ToHex_Formats_Space_Separated_Uppercase()
    {
        Assert.Equal("10 02 94", DryRunTransport.ToHex(new byte[] { 0x10, 0x02, 0x94 }));
    }

    [Fact]
    public void Write_Captures_Frames_And_Emits_Hex()
    {
        var sw = new StringWriter();
        using var transport = new DryRunTransport(sw);
        transport.Open();
        transport.Write(new byte[] { 0x10, 0x02, 0x94 });

        Assert.Single(transport.Written);
        Assert.Equal(new byte[] { 0x10, 0x02, 0x94 }, transport.Written[0]);
        Assert.Contains("10 02 94", sw.ToString());
    }
}
