using System.Net.Sockets;

namespace N2kSim.Core.Transport;

/// <summary>Writes framed gateway bytes to a TCP endpoint, primarily for the local demo gateway.</summary>
public sealed class TcpTransport : ITransport
{
    private readonly string _host;
    private readonly int _port;
    private readonly TimeSpan _connectTimeout;
    private TcpClient? _client;
    private NetworkStream? _stream;

    public TcpTransport(string host, int port, TimeSpan? connectTimeout = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        if (port is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(port));

        _host = host;
        _port = port;
        _connectTimeout = connectTimeout ?? TimeSpan.FromSeconds(5);
    }

    public void Open()
    {
        if (_client is not null)
            throw new InvalidOperationException("TCP transport is already open.");

        var client = new TcpClient { NoDelay = true };
        using var timeout = new CancellationTokenSource(_connectTimeout);
        try
        {
            client.ConnectAsync(_host, _port, timeout.Token).AsTask().GetAwaiter().GetResult();
            _stream = client.GetStream();
            _stream.WriteTimeout = 2000;
            _client = client;
        }
        catch (OperationCanceledException ex)
        {
            client.Dispose();
            throw new TimeoutException($"Timed out connecting to gateway at {_host}:{_port}.", ex);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public void Write(ReadOnlySpan<byte> bytes)
    {
        if (_stream is null)
            throw new InvalidOperationException("TCP transport is not open.");
        _stream.Write(bytes);
    }

    public void Close()
    {
        _stream?.Dispose();
        _stream = null;
        _client?.Dispose();
        _client = null;
    }

    public void Dispose() => Close();
}
