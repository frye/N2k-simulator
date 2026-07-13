using System.Net;
using System.Net.Sockets;
using N2kSim.Core.Instruments;
using N2kSim.Core.Pgns;
using N2kSim.Core.Transport;

namespace N2kSim.Demo;

public sealed class TcpGatewayService : BackgroundService
{
    private readonly DemoOptions _options;
    private readonly InstrumentState _state;
    private readonly GatewayStatusState _status;
    private readonly WebSocketClients _clients;
    private readonly ILogger<TcpGatewayService> _logger;
    private TcpListener? _listener;

    public TcpGatewayService(
        DemoOptions options,
        InstrumentState state,
        GatewayStatusState status,
        WebSocketClients clients,
        ILogger<TcpGatewayService> logger)
    {
        _options = options;
        _state = state;
        _status = status;
        _clients = clients;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _listener = new TcpListener(IPAddress.Loopback, _options.GatewayPort);
        _listener.Start();
        _logger.LogInformation("Simulated BST gateway listening on 127.0.0.1:{Port}", _options.GatewayPort);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }

                using (client)
                    await ProcessProducerAsync(client, stoppingToken);
            }
        }
        finally
        {
            _listener.Stop();
            _listener = null;
        }
    }

    private async Task ProcessProducerAsync(TcpClient client, CancellationToken cancellationToken)
    {
        client.NoDelay = true;
        var endpoint = client.Client.RemoteEndPoint;
        var connectedAt = DateTime.UtcNow;
        _status.SetProducerConnected(true, connectedAt);
        await _clients.BroadcastStatusAsync(_status, cancellationToken);
        _logger.LogInformation("Playback producer connected from {Endpoint}", endpoint);

        try
        {
            var parser = new BstParser();
            var buffer = new byte[4096];
            var stream = client.GetStream();
            while (!cancellationToken.IsCancellationRequested)
            {
                var count = await stream.ReadAsync(buffer, cancellationToken);
                if (count == 0)
                    break;

                foreach (var frame in parser.Feed(buffer[..count].ToArray()))
                    await ProcessFrameAsync(frame, cancellationToken);
            }
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Playback producer connection ended with an I/O error");
        }
        catch (SocketException ex)
        {
            _logger.LogWarning(ex, "Playback producer connection ended with a socket error");
        }
        finally
        {
            _status.SetProducerConnected(false, DateTime.UtcNow);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            try
            {
                await _clients.BroadcastStatusAsync(_status, timeout.Token);
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("Timed out publishing producer disconnect status");
            }
            _logger.LogInformation("Playback producer disconnected");
        }
    }

    private async Task ProcessFrameAsync(BstFrame frame, CancellationToken cancellationToken)
    {
        if (frame.Command != BstFramer.N2kMsgSend ||
            !N2kMessage.TryFromActisenseSendPayload(frame.Payload, out var message))
        {
            _status.RecordRejectedFrame();
            return;
        }

        var receivedAt = DateTime.UtcNow;
        _status.RecordAcceptedFrame(receivedAt);
        var readings = PgnDecoder.Decode(message, receivedAt);
        if (readings.Count == 0)
            return;

        _state.Apply(readings);
        await _clients.BroadcastReadingsAsync(readings, _status, cancellationToken);
    }
}
