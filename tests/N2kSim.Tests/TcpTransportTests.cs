using System.Net;
using System.Net.Sockets;
using N2kSim.Core.Transport;

namespace N2kSim.Tests;

public class TcpTransportTests
{
    [Fact]
    public async Task Writes_Bytes_To_Loopback_Endpoint()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var acceptTask = listener.AcceptTcpClientAsync();

        using var transport = new TcpTransport("127.0.0.1", port);
        transport.Open();
        using var client = await acceptTask;
        var expected = new byte[] { 0x10, 0x02, 0x94, 0x10, 0x03 };

        transport.Write(expected);

        var actual = new byte[expected.Length];
        await client.GetStream().ReadExactlyAsync(actual);
        Assert.Equal(expected, actual);
        listener.Stop();
    }

    [Fact]
    public void Write_Before_Open_Is_Rejected()
    {
        using var transport = new TcpTransport("127.0.0.1", 2597);

        Assert.Throws<InvalidOperationException>(() => transport.Write(new byte[] { 1 }));
    }
}
