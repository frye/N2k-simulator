using N2kSim.Core.Devices;

namespace N2kSim.Tests;

public class DeviceDiscoveryTests
{
    private static SerialPortInfo Actisense(string port) =>
        new(port, "Actisense NGX-1 USB Gateway", 0x0403, 0x6015);

    [Fact]
    public void Single_Actisense_Is_Found()
    {
        var result = DeviceDiscovery.Detect(new[] { Actisense("COM5") });
        Assert.Equal(DiscoveryStatus.Found, result.Status);
        Assert.NotNull(result.Selected);
        Assert.Equal("COM5", result.Selected!.PortName);
    }

    [Fact]
    public void Multiple_Strong_Candidates_Are_Ambiguous()
    {
        var result = DeviceDiscovery.Detect(new[] { Actisense("COM5"), Actisense("COM6") });
        Assert.Equal(DiscoveryStatus.Ambiguous, result.Status);
        Assert.Null(result.Selected);
        Assert.Equal(2, result.Candidates.Count);
    }

    [Fact]
    public void No_Actisense_Is_NotFound()
    {
        var ports = new[]
        {
            new SerialPortInfo("COM1", "Communications Port", null, null),
            new SerialPortInfo("COM3", "USB Serial Port", 0x0403, 0x6001),
            new SerialPortInfo("COM4", "Prolific USB-to-Serial", 0x067B, 0x2303),
        };
        var result = DeviceDiscovery.Detect(ports);
        Assert.Equal(DiscoveryStatus.NotFound, result.Status);
        Assert.Null(result.Selected);
    }

    [Theory]
    [InlineData("Actisense NGX-1 USB Gateway", true)]
    [InlineData("NGX-1", true)]
    [InlineData("Actisense NGT-1", true)]
    [InlineData("USB Serial Port", false)]
    [InlineData("Communications Port", false)]
    public void IsLikelyActisense_Matches_By_Description(string description, bool expected)
    {
        var port = new SerialPortInfo("COM9", description, 0x0403, 0x6015);
        Assert.Equal(expected, DeviceDiscovery.IsLikelyActisense(port));
    }
}
