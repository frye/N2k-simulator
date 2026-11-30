using System.Net;
using System.Net.Sockets;

namespace N2kSim.Core.Transport;

public sealed class UdpTransport : ITransport
{
    private readonly IPEndPoint _destination;
    private readonly IPAddress _localAddress;
    private UdpClient? _client;

    public UdpTransport(IPAddress destination, int port, IPAddress? localAddress = null)
    {
        if (destination.AddressFamily != AddressFamily.InterNetwork ||
            (localAddress is not null && localAddress.AddressFamily != AddressFamily.InterNetwork))
            throw new ArgumentException("UDP network output requires IPv4 addresses.");
        if (port is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(port));
        _destination = new IPEndPoint(destination, port);
        _localAddress = localAddress ?? IPAddress.Any;
    }

    public void Open()
    {
        if (_client is not null)
            throw new InvalidOperationException("UDP transport is already open.");
        var client = new UdpClient(new IPEndPoint(_localAddress, 0));
        try
        {
            client.EnableBroadcast = true;
            client.Client.SendTimeout = 2000;
            _client = client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public void Write(ReadOnlySpan<byte> bytes)
    {
        if (_client is null)
            throw new InvalidOperationException("UDP transport is not open.");
        _client.Send(bytes, _destination);
    }

    public void Close()
    {
        _client?.Dispose();
        _client = null;
    }

    public void Dispose() => Close();
}
