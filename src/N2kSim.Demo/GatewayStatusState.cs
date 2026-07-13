namespace N2kSim.Demo;

public sealed record GatewayStatus(
    bool ProducerConnected,
    DateTime? ProducerConnectedAtUtc,
    long FramesReceived,
    long FramesRejected,
    DateTime? LastFrameAtUtc,
    int BrowserClients);

public sealed class GatewayStatusState
{
    private readonly object _gate = new();
    private bool _producerConnected;
    private DateTime? _producerConnectedAtUtc;
    private long _framesReceived;
    private long _framesRejected;
    private DateTime? _lastFrameAtUtc;

    public void SetProducerConnected(bool connected, DateTime utcNow)
    {
        lock (_gate)
        {
            _producerConnected = connected;
            _producerConnectedAtUtc = connected ? utcNow : null;
        }
    }

    public void RecordAcceptedFrame(DateTime utcNow)
    {
        lock (_gate)
        {
            _framesReceived++;
            _lastFrameAtUtc = utcNow;
        }
    }

    public void RecordRejectedFrame()
    {
        lock (_gate)
            _framesRejected++;
    }

    public GatewayStatus Snapshot(int browserClients)
    {
        lock (_gate)
        {
            return new GatewayStatus(
                _producerConnected,
                _producerConnectedAtUtc,
                _framesReceived,
                _framesRejected,
                _lastFrameAtUtc,
                browserClients);
        }
    }
}
