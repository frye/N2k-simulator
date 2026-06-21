using N2kSim.Core.Devices;
using N2kSim.Core.Playback;
using N2kSim.Core.Transport;

namespace N2kSim.Tests;

/// <summary>In-memory transport that records every framed write.</summary>
public sealed class FakeTransport : ISerialTransport
{
    public List<byte[]> Frames { get; } = new();
    public bool IsOpen { get; private set; }

    public void Open() => IsOpen = true;
    public void Write(ReadOnlySpan<byte> bytes) => Frames.Add(bytes.ToArray());
    public void Close() => IsOpen = false;
    public void Dispose() => Close();
}

/// <summary>Clock that records requested delays without ever sleeping.</summary>
public sealed class FakeClock : IClock
{
    public List<TimeSpan> Delays { get; } = new();

    public Task Delay(TimeSpan duration, CancellationToken cancellationToken)
    {
        Delays.Add(duration);
        return Task.CompletedTask;
    }
}

/// <summary>Port enumerator returning a fixed list for discovery tests.</summary>
public sealed class FakePortEnumerator : IPortEnumerator
{
    private readonly IReadOnlyList<SerialPortInfo> _ports;
    public FakePortEnumerator(params SerialPortInfo[] ports) => _ports = ports;
    public IReadOnlyList<SerialPortInfo> Enumerate() => _ports;
}
