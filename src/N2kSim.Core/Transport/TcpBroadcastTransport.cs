using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;

namespace N2kSim.Core.Transport;

/// <summary>Broadcasts to TCP clients without letting a missing or slow receiver hold up playback.</summary>
public sealed class TcpBroadcastTransport : ITransport
{
    private const int QueueCapacity = 256;
    private readonly IPAddress _address;
    private readonly int _port;
    private readonly bool _waitForClient;
    private readonly TaskCompletionSource? _sharedFirstClient;
    private readonly Action<string> _report;
    private readonly object _sync = new();
    private readonly List<Client> _clients = [];
    private readonly List<Task> _sendTasks = [];
    private TcpListener? _listener;
    private CancellationTokenSource? _acceptShutdown;
    private CancellationTokenSource? _shutdown;
    private Task? _acceptTask;
    private TaskCompletionSource _firstClient = NewSignal();
    private long _deliveredFrames;

    public TcpBroadcastTransport(IPAddress address, int port, Action<string> report, bool waitForClient = false,
        TaskCompletionSource? firstClientSignal = null)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork)
            throw new ArgumentException("TCP network output requires an IPv4 bind address.", nameof(address));
        if (port is < 0 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(port));
        _address = address;
        _port = port;
        _waitForClient = waitForClient;
        _sharedFirstClient = firstClientSignal;
        _report = report ?? throw new ArgumentNullException(nameof(report));
    }

    public int Port => (_listener?.LocalEndpoint as IPEndPoint)?.Port ?? _port;
    public int ConnectedClients { get { lock (_sync) return _clients.Count; } }
    public long DeliveredFrames => Interlocked.Read(ref _deliveredFrames);

    public void Open()
    {
        if (_listener is not null)
            throw new InvalidOperationException("TCP broadcast transport is already open.");
        var listener = new TcpListener(_address, _port);
        try { listener.Start(); }
        catch
        {
            listener.Stop();
            throw;
        }
        _listener = listener;
        _acceptShutdown = new CancellationTokenSource();
        _shutdown = new CancellationTokenSource();
        _firstClient = _sharedFirstClient ?? NewSignal();
        _deliveredFrames = 0;
        _acceptTask = AcceptClientsAsync(listener, _acceptShutdown.Token);
    }

    public async Task WaitForReadyAsync(CancellationToken cancellationToken)
    {
        if (_acceptTask is null)
            throw new InvalidOperationException("TCP broadcast transport is not open.");
        if (!_waitForClient)
            return;
        var completed = await Task.WhenAny(_firstClient.Task, _acceptTask).WaitAsync(cancellationToken).ConfigureAwait(false);
        await completed.ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
    }

    public void Write(ReadOnlySpan<byte> bytes)
    {
        if (_acceptTask is null)
            throw new InvalidOperationException("TCP broadcast transport is not open.");
        if (_acceptTask.IsFaulted)
            _acceptTask.GetAwaiter().GetResult();
        var frame = bytes.ToArray();
        lock (_sync)
        {
            foreach (var client in _clients.ToArray())
            {
                if (!client.Queue.Writer.TryWrite(frame))
                {
                    _report($"TCP client {client.Endpoint} disconnected: output queue is full.");
                    _clients.Remove(client);
                    client.Queue.Writer.TryComplete();
                    client.Connection.Dispose();
                }
            }
        }
    }

    private async Task AcceptClientsAsync(TcpListener listener, CancellationToken token)
    {
        try
        {
            while (true)
            {
                var connection = await listener.AcceptTcpClientAsync(token).ConfigureAwait(false);
                connection.NoDelay = true;
                var client = new Client(connection);
                lock (_sync)
                {
                    _clients.Add(client);
                    _sendTasks.RemoveAll(task => task.IsCompletedSuccessfully);
                    _sendTasks.Add(SendToClientAsync(client, _shutdown!.Token));
                }
                _report($"TCP client connected: {client.Endpoint}.");
                _firstClient.TrySetResult();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (SocketException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _report($"TCP listener failed: {ex.Message}");
            throw;
        }
    }

    private async Task SendToClientAsync(Client client, CancellationToken token)
    {
        try
        {
            var stream = client.Connection.GetStream();
            await foreach (var frame in client.Queue.Reader.ReadAllAsync(token).ConfigureAwait(false))
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(2));
                await stream.WriteAsync(frame, timeout.Token).ConfigureAwait(false);
                Interlocked.Increment(ref _deliveredFrames);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (OperationCanceledException)
        {
            _report($"TCP client {client.Endpoint} disconnected: write timed out.");
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            if (!token.IsCancellationRequested)
                _report($"TCP client {client.Endpoint} disconnected: {ex.Message}");
        }
        finally
        {
            lock (_sync) _clients.Remove(client);
            client.Connection.Dispose();
        }
    }

    public void Close()
    {
        if (_listener is null)
            return;
        _acceptShutdown!.Cancel();
        _listener.Stop();
        try
        {
            _acceptTask!.GetAwaiter().GetResult();
        }
        finally
        {
            Task[] sendTasks;
            lock (_sync)
            {
                foreach (var client in _clients)
                    client.Queue.Writer.TryComplete();
                sendTasks = _sendTasks.ToArray();
            }

            // Drain already-queued records before closing a finite replay.
            try
            {
                Task.WhenAll(sendTasks).WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
            }
            catch (TimeoutException)
            {
                _report("TCP shutdown timed out draining queued output; remaining frames were not delivered.");
            }
            finally
            {
                _shutdown!.Cancel();
                lock (_sync)
                {
                    foreach (var client in _clients)
                        client.Connection.Dispose();
                }
                try
                {
                    Task.WhenAll(sendTasks).GetAwaiter().GetResult();
                }
                finally
                {
                    lock (_sync)
                    {
                        _clients.Clear();
                        _sendTasks.Clear();
                    }
                    _shutdown.Dispose();
                    _shutdown = null;
                    _acceptShutdown.Dispose();
                    _acceptShutdown = null;
                    _listener = null;
                    _acceptTask = null;
                }
            }
        }
    }

    public void Dispose() => Close();

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private sealed class Client(TcpClient connection)
    {
        public TcpClient Connection { get; } = connection;
        public string Endpoint { get; } = connection.Client.RemoteEndPoint!.ToString()!;
        public Channel<byte[]> Queue { get; } = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(QueueCapacity)
        {
            SingleReader = true,
            SingleWriter = true,
            FullMode = BoundedChannelFullMode.Wait,
            AllowSynchronousContinuations = false,
        });
    }
}
