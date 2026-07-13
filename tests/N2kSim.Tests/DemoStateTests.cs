using N2kSim.Core.Instruments;
using N2kSim.Demo;

namespace N2kSim.Tests;

public class DemoStateTests
{
    [Fact]
    public void Instrument_State_Replaces_Reading_By_Key()
    {
        var state = new InstrumentState();
        var first = Reading("boatSpeed", 5.2, DateTime.UtcNow.AddSeconds(-1));
        var second = Reading("boatSpeed", 6.8, DateTime.UtcNow);

        state.Apply([first]);
        state.Apply([second]);

        var reading = Assert.Single(state.Snapshot());
        Assert.Equal(6.8, reading.Value);
        Assert.Equal(second.UpdatedAtUtc, reading.UpdatedAtUtc);
    }

    [Fact]
    public void Gateway_Status_Tracks_Lifecycle_And_Counters()
    {
        var state = new GatewayStatusState();
        var connectedAt = DateTime.UtcNow;
        var frameAt = connectedAt.AddSeconds(1);

        state.SetProducerConnected(true, connectedAt);
        state.RecordAcceptedFrame(frameAt);
        state.RecordRejectedFrame();

        var connected = state.Snapshot(2);
        Assert.True(connected.ProducerConnected);
        Assert.Equal(connectedAt, connected.ProducerConnectedAtUtc);
        Assert.Equal(frameAt, connected.LastFrameAtUtc);
        Assert.Equal(1, connected.FramesReceived);
        Assert.Equal(1, connected.FramesRejected);
        Assert.Equal(2, connected.BrowserClients);

        state.SetProducerConnected(false, frameAt.AddSeconds(1));
        Assert.False(state.Snapshot(0).ProducerConnected);
    }

    private static InstrumentReading Reading(string key, double value, DateTime updatedAtUtc)
        => new(key, key, "kn", 1, value, null, updatedAtUtc);
}
