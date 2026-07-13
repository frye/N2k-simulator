using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json;

namespace N2kSim.Demo;

public sealed class WebSocketClients
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ConcurrentDictionary<Guid, ClientConnection> _clients = new();

    public int Count => _clients.Count;

    public async Task HandleAsync(
        WebSocket socket,
        InstrumentState state,
        GatewayStatusState status,
        CancellationToken cancellationToken)
    {
        var id = Guid.NewGuid();
        var client = new ClientConnection(socket);
        _clients[id] = client;
        try
        {
            await client.SendAsync(
                new { type = "snapshot", readings = state.Snapshot(), status = status.Snapshot(Count) },
                cancellationToken);
            await BroadcastStatusAsync(status, cancellationToken);

            var buffer = new byte[256];
            while (socket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
            {
                var result = await socket.ReceiveAsync(buffer, cancellationToken);
                if (result.MessageType == WebSocketMessageType.Close)
                    break;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (OperationCanceledException)
        {
        }
        catch (WebSocketException)
        {
        }
        finally
        {
            _clients.TryRemove(id, out _);
            await client.DisposeAsync();
        }
    }

    public Task BroadcastReadingsAsync(
        IReadOnlyList<Core.Instruments.InstrumentReading> readings,
        GatewayStatusState status,
        CancellationToken cancellationToken)
        => BroadcastAsync(new { type = "update", readings, status = status.Snapshot(Count) }, cancellationToken);

    public Task BroadcastStatusAsync(GatewayStatusState status, CancellationToken cancellationToken)
        => BroadcastAsync(new { type = "status", status = status.Snapshot(Count) }, cancellationToken);

    private async Task BroadcastAsync(object payload, CancellationToken cancellationToken)
    {
        foreach (var pair in _clients)
        {
            try
            {
                await pair.Value.SendAsync(payload, cancellationToken);
            }
            catch (WebSocketException)
            {
                await RemoveAsync(pair.Key);
            }
            catch (ObjectDisposedException)
            {
                await RemoveAsync(pair.Key);
            }
            catch (InvalidOperationException)
            {
                await RemoveAsync(pair.Key);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                await RemoveAsync(pair.Key);
            }
        }
    }

    private async Task RemoveAsync(Guid id)
    {
        if (_clients.TryRemove(id, out var removed))
            await removed.DisposeAsync();
    }

    private sealed class ClientConnection : IAsyncDisposable
    {
        private readonly WebSocket _socket;
        private readonly SemaphoreSlim _sendLock = new(1, 1);
        private int _disposeStarted;

        public ClientConnection(WebSocket socket) => _socket = socket;

        public async Task SendAsync(object payload, CancellationToken cancellationToken)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            await _sendLock.WaitAsync(timeout.Token);
            try
            {
                if (Volatile.Read(ref _disposeStarted) == 0 && _socket.State == WebSocketState.Open)
                    await _socket.SendAsync(bytes, WebSocketMessageType.Text, true, timeout.Token);
            }
            finally
            {
                _sendLock.Release();
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposeStarted, 1) != 0)
                return;

            await _sendLock.WaitAsync();
            try
            {
                if (_socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                    await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "Closing", timeout.Token);
                }
            }
            catch (WebSocketException)
            {
            }
            catch (OperationCanceledException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            finally
            {
                _socket.Dispose();
                _sendLock.Release();
            }
        }
    }
}
