using N2kSim.Core.Pgns;

namespace N2kSim.Tests;

public class Pgn128259SpeedTests
{
    [Fact]
    public void Packs_Boat_Speed_With_Ground_Speed_NA()
    {
        // 5.00 kn = 2.57222 m/s -> /0.01 = 257 = 0x0101 (LE 01 01)
        var data = Pgn128259Speed.PackData(5.00, sid: 0x2A);
        Assert.Equal(
            new byte[] { 0x2A, 0x01, 0x01, 0xFF, 0xFF, 0x00, 0xF0, 0xFF },
            data);
    }

    [Fact]
    public void Zero_Speed_Packs_Zero_Field()
    {
        var data = Pgn128259Speed.PackData(0.0, sid: 0x2A);
        Assert.Equal(0x00, data[1]);
        Assert.Equal(0x00, data[2]);
    }

    [Fact]
    public void Create_Sets_Pgn_And_Broadcast()
    {
        var msg = Pgn128259Speed.Create(5.00);
        Assert.Equal(128259, msg.Pgn);
        Assert.Equal(N2kMessage.Broadcast, msg.Destination);
        Assert.Equal(8, msg.Data.Length);
    }
}
