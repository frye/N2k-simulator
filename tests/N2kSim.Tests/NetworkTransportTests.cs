using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using N2kSim.Core.Transport;

namespace N2kSim.Tests;

public class NetworkTransportTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Udp_Delivers_One_Complete_Record_Per_Datagram(bool nmea0183)
    {
        using var receiver = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var port = ((IPEndPoint)receiver.Client.LocalEndPoint!).Port;
        using var sender = new UdpTransport(IPAddress.Loopback, port, IPAddress.Loopback);
        sender.Open();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        IFrameEncoder encoder = nmea0183 ? new Nmea0183FrameEncoder() : new CanAsciiFrameEncoder();
        foreach (var message in CanAsciiFrameEncoderTests.FullMessages())
        {
            var frame = encoder.Encode(message);
            sender.Write(frame);
            var packet = await receiver.ReceiveAsync(deadline.Token);
            Assert.Equal(frame, packet.Buffer);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Tcp_Broadcasts_To_Two_Clients_And_Drains_On_Close(bool nmea0183)
    {
        var reports = new ConcurrentQueue<string>();
        using var sender = new TcpBroadcastTransport(IPAddress.Loopback, 0, reports.Enqueue);
        sender.Open();
        using var first = new TcpClient();
        using var second = new TcpClient();
        await first.ConnectAsync(IPAddress.Loopback, sender.Port);
        await second.ConnectAsync(IPAddress.Loopback, sender.Port);
        await Until(() => sender.ConnectedClients == 2);
        IFrameEncoder encoder = nmea0183 ? new Nmea0183FrameEncoder() : new CanAsciiFrameEncoder();
        var expected = CanAsciiFrameEncoderTests.FullMessages().Select(message => encoder.Encode(message)).ToArray();
        foreach (var frame in expected) sender.Write(frame);
        sender.Close();

        foreach (var client in new[] { first, second })
        {
            var stream = client.GetStream();
            foreach (var frame in expected)
            {
                // Tiny consumer reads exercise records across arbitrary stream boundaries.
                var actual = new byte[frame.Length];
                for (var offset = 0; offset < actual.Length; offset++)
                    await stream.ReadExactlyAsync(actual.AsMemory(offset, 1)).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
                Assert.Equal(frame, actual);
            }
        }
        Assert.Equal(expected.Length * 2, sender.DeliveredFrames);
        Assert.DoesNotContain(reports, report => report.Contains("failed") || report.Contains("timed out"));
    }

    [Fact]
    public async Task Tcp_Starts_Without_Clients_And_Reconnect_Does_Not_Restart_Wait()
    {
        var reports = new ConcurrentQueue<string>();
        using var sender = new TcpBroadcastTransport(IPAddress.Loopback, 0, reports.Enqueue);
        sender.Open();
        await sender.WaitForReadyAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(1));
        sender.Write(Encoding.ASCII.GetBytes("before connection\r\n"));
        Assert.Equal(0, sender.DeliveredFrames);

        using (var first = new TcpClient())
        {
            await first.ConnectAsync(IPAddress.Loopback, sender.Port);
            await Until(() => sender.ConnectedClients == 1);
            var frame = Encoding.ASCII.GetBytes("first connection\r\n");
            sender.Write(frame);
            var actual = new byte[frame.Length];
            await first.GetStream().ReadExactlyAsync(actual).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(frame, actual);
            first.Client.LingerState = new LingerOption(true, 0);
        }
        // A subsequent send observes the reset; the sender remains open.
        await Until(() =>
        {
            sender.Write(Encoding.ASCII.GetBytes("after disconnect\r\n"));
            return sender.ConnectedClients == 0;
        });
        using var second = new TcpClient();
        await second.ConnectAsync(IPAddress.Loopback, sender.Port);
        await Until(() => sender.ConnectedClients == 1);
        var next = Encoding.ASCII.GetBytes("reconnected\r\n");
        sender.Write(next);
        var received = new byte[next.Length];
        await second.GetStream().ReadExactlyAsync(received).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(next, received);
        Assert.Contains(reports, report => report.Contains("disconnected"));
    }

    [Fact]
    public async Task Tcp_Wait_Is_Cancellable_And_Only_Applies_To_First_Connection()
    {
        using var sender = new TcpBroadcastTransport(IPAddress.Loopback, 0, _ => { }, waitForClient: true);
        sender.Open();
        using (var cancel = new CancellationTokenSource())
        {
            var wait = sender.WaitForReadyAsync(cancel.Token);
            Assert.False(wait.IsCompleted);
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);
        }
        using var client = new TcpClient();
        var firstWait = sender.WaitForReadyAsync(CancellationToken.None);
        await client.ConnectAsync(IPAddress.Loopback, sender.Port);
        await firstWait.WaitAsync(TimeSpan.FromSeconds(5));
        client.Dispose();
        await sender.WaitForReadyAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void Writes_Before_Open_Are_Rejected()
    {
        using var udp = new UdpTransport(IPAddress.Loopback, 10110);
        using var tcp = new TcpBroadcastTransport(IPAddress.Loopback, 0, _ => { });
        Assert.Throws<InvalidOperationException>(() => udp.Write([1]));
        Assert.Throws<InvalidOperationException>(() => tcp.Write([1]));
    }

    private static async Task Until(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition())
            await Task.Delay(10, timeout.Token);
    }
}
