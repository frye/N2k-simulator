using N2kSim.Core.Pgns;

namespace N2kSim.Tests;

public class Pgn130306WindTests
{
    [Fact]
    public void Packs_True_Boat_Referenced_Wind()
    {
        // TWS 12.00 kn -> 6.173328 m/s -> /0.01 = 617 = 0x0269 (LE 69 02)
        // TWA -30° -> 330° -> 5.759586 rad -> /0.0001 = 57596 = 0xE0FC (LE FC E0)
        // Reference = 3 (True boat referenced); reserved bits = 1
        var data = Pgn130306Wind.PackData(12.00, -30.0, WindReference.TrueBoatReferenced, sid: 0x2A);
        Assert.Equal(
            new byte[] { 0x2A, 0x69, 0x02, 0xFC, 0xE0, 0xFB, 0xFF, 0xFF },
            data);
    }

    [Fact]
    public void Reference_Occupies_Low_Three_Bits()
    {
        var data = Pgn130306Wind.PackData(0.0, 45.0, WindReference.Apparent, sid: 0x00);
        Assert.Equal((byte)WindReference.Apparent, (byte)(data[5] & 0x07));
        Assert.Equal(0x00, data[1]); // zero speed
        Assert.Equal(0x00, data[2]);
    }

    [Fact]
    public void Create_Sets_Pgn_And_Broadcast()
    {
        var msg = Pgn130306Wind.Create(12.00, -30.0, WindReference.TrueBoatReferenced);
        Assert.Equal(130306, msg.Pgn);
        Assert.Equal(N2kMessage.Broadcast, msg.Destination);
        Assert.Equal(8, msg.Data.Length);
    }
}
