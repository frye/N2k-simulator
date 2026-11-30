using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using N2kSim.Cli;

namespace N2kSim.Tests;

public class NetworkOptionsTests
{
    [Theory]
    [InlineData(null, false, null)]
    [InlineData(null, true, "udp")]
    [InlineData("udp", false, "udp")]
    [InlineData("TCP", true, "tcp")]
    public void Enables_Network_Only_When_Requested(string? protocol, bool networkOnly, string? expected)
    {
        Assert.True(NetworkOptions.TryCreate(protocol, networkOnly, null, null, null, false, out var options, out var error));
        Assert.Null(error);
        Assert.Equal(expected, options?.Protocol);
        if (options is not null)
        {
            Assert.Equal(10110, options.Port);
            Assert.Equal("n2k", options.Format);
            Assert.Null(options.Nmea0183Port);
            Assert.IsType<N2kSim.Core.Transport.CanAsciiFrameEncoder>(options.CreateEncoder());
            Assert.Equal(expected == "udp" ? IPAddress.Broadcast : IPAddress.Any, options.Address);
        }
    }

    [Theory]
    [InlineData("udp", null, 0, null, false)]
    [InlineData("udp", null, 65536, null, false)]
    [InlineData("http", null, null, null, false)]
    [InlineData("udp", "0.0.0.0", null, null, false)]
    [InlineData("udp", "::1", null, null, false)]
    [InlineData("udp", null, null, "not-an-ip", false)]
    [InlineData("tcp", null, null, "127.0.0.1", false)]
    [InlineData("udp", null, null, null, true)]
    [InlineData(null, "127.0.0.1", null, null, false)]
    [InlineData(null, null, null, null, true)]
    public void Rejects_Invalid_Endpoints_And_Modifiers(string? protocol, string? address, int? port, string? localInterface, bool wait)
    {
        Assert.False(NetworkOptions.TryCreate(protocol, false, address, port, localInterface, wait, out var options, out var error));
        Assert.Null(options);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void Supports_Explicit_Lan_Destination_And_Interface()
    {
        Assert.True(NetworkOptions.TryCreate("udp", true, "192.168.1.255", 2000, "192.168.1.42",
            false, out var options, out _));
        Assert.Equal(IPAddress.Parse("192.168.1.255"), options!.Address);
        Assert.Equal(IPAddress.Parse("192.168.1.42"), options.LocalInterface);
        Assert.Equal(2000, options.Port);
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(false, "nmea0183")]
    [InlineData(true, "nmea0183")]
    public async Task Cli_Always_Sends_N2K_And_Optionally_Nmea0183_On_Separate_Udp_Ports(bool includeNetworkOption, string? format)
    {
        var log = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(log, "!boat,0,1\n0,46177,1,5\n");
            using var receiver = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            var port = ((IPEndPoint)receiver.Client.LocalEndPoint!).Port;
            using var nmeaReceiver = format is not null
                ? new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)) : null;
            var nmeaPort = (nmeaReceiver?.Client.LocalEndPoint as IPEndPoint)?.Port;
            var info = new ProcessStartInfo("dotnet")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            info.ArgumentList.Add(typeof(NetworkOptions).Assembly.Location);
            info.ArgumentList.Add(log);
            info.ArgumentList.Add("--network-only");
            if (includeNetworkOption) info.ArgumentList.Add("--network");
            if (format is not null)
            {
                info.ArgumentList.Add("--network-format");
                info.ArgumentList.Add(format);
                info.ArgumentList.Add("--nmea0183-port");
                info.ArgumentList.Add(nmeaPort!.Value.ToString());
            }
            foreach (var argument in new[] { "--network-address", "127.0.0.1", "--network-port", port.ToString(), "--speed", "0" })
                info.ArgumentList.Add(argument);
            using var process = Process.Start(info)!;
            var errors = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEndAsync();
            try
            {
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
                var startup = await errors;
                Assert.True(process.ExitCode == 0, startup);
                Assert.Empty(await output);
                var packet = await receiver.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(5));
                var message = CanAsciiFrameEncoderTests.Decode(packet.Buffer);
                Assert.Equal(128259, message.Pgn);
                Assert.Equal(N2kSim.Core.Pgns.Pgn128259Speed.Create(5).Data, message.Data);
                Assert.Contains($"N2K (Actisense ASCII RAW): UDP destination 127.0.0.1:{port}", startup);
                if (nmeaReceiver is not null)
                {
                    var sentence = await nmeaReceiver.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(5));
                    Assert.Equal("IIVHW", Nmea0183FrameEncoderTests.Fields(sentence.Buffer)[0]);
                    Assert.Contains($"NMEA 0183: UDP destination 127.0.0.1:{nmeaPort}", startup);
                }
                else
                {
                    Assert.DoesNotContain("NMEA 0183:", startup);
                }
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync();
                }
            }

        }
        finally
        {
            File.Delete(log);
        }
    }

    [Theory]
    [InlineData("udp")]
    [InlineData("tcp")]
    public void Adds_Nmea0183_Without_Replacing_N2K_For_Either_Transport(string protocol)
    {
        Assert.True(NetworkOptions.TryCreate(protocol, false, null, null, null, false,
            out var options, out _, format: "NMEA0183"));
        Assert.Equal("nmea0183", options!.Format);
        Assert.Equal(10110, options.Port);
        Assert.Equal(10111, options.Nmea0183Port);
        Assert.IsType<N2kSim.Core.Transport.CanAsciiFrameEncoder>(options.CreateEncoder());
    }

    [Theory]
    [InlineData(null, null, null, 2000)]
    [InlineData("udp", null, null, 2000)]
    [InlineData("udp", "nmea0183", null, 0)]
    [InlineData("tcp", "nmea0183", null, 65536)]
    [InlineData("udp", "nmea0183", 2000, 2000)]
    [InlineData("tcp", "nmea0183", 10111, null)]
    [InlineData("udp", "nmea0183", null, 10110)]
    public void Rejects_Invalid_Or_Colliding_Nmea0183_Ports(string? protocol, string? format, int? port, int? nmeaPort)
    {
        Assert.False(NetworkOptions.TryCreate(protocol, false, null, port, null, false,
            out var options, out var error, format, nmeaPort));
        Assert.Null(options);
        Assert.NotNull(error);
    }

    [Theory]
    [InlineData("udp")]
    [InlineData("tcp")]
    public void Supports_Independent_Port_Overrides(string protocol)
    {
        Assert.True(NetworkOptions.TryCreate(protocol, true, null, 2000, null, false,
            out var options, out var error, "nmea0183", 65535));
        Assert.Null(error);
        Assert.Equal(2000, options!.Port);
        Assert.Equal(65535, options.Nmea0183Port);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public async Task Cli_Tcp_Transmits_Both_Formats_And_Wait_Accepts_Either_Port(bool connectNmeaFirst, bool connectBoth)
    {
        var log = Path.GetTempFileName();
        var n2kReservation = new TcpListener(IPAddress.Loopback, 0);
        var nmeaReservation = new TcpListener(IPAddress.Loopback, 0);
        try
        {
            // The first record starts the timeline; a later speed record allows both clients to connect.
            await File.WriteAllTextAsync(log, "!boat,0,1\n0,46177\n0,46177.00002314815,1,5\n");
            n2kReservation.Start();
            nmeaReservation.Start();
            var n2kPort = ((IPEndPoint)n2kReservation.LocalEndpoint).Port;
            var nmeaPort = ((IPEndPoint)nmeaReservation.LocalEndpoint).Port;
            var info = new ProcessStartInfo("dotnet")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (var argument in new[]
            {
                typeof(NetworkOptions).Assembly.Location, log, "--network-only", "--network", "tcp",
                "--network-format", "nmea0183", "--network-address", "127.0.0.1",
                "--network-port", n2kPort.ToString(), "--nmea0183-port", nmeaPort.ToString(), "--wait",
            })
                info.ArgumentList.Add(argument);
            n2kReservation.Stop();
            nmeaReservation.Stop();
            using var process = Process.Start(info)!;
            var errors = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEndAsync();
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try
            {
                using var first = await ConnectAsync(connectNmeaFirst ? nmeaPort : n2kPort, deadline.Token);
                using var second = connectBoth
                    ? await ConnectAsync(connectNmeaFirst ? n2kPort : nmeaPort, deadline.Token) : null;
                using var firstReader = new StreamReader(first.GetStream());
                var firstLine = await firstReader.ReadLineAsync(deadline.Token);
                AssertWireFormat(firstLine, connectNmeaFirst);
                if (second is not null)
                {
                    using var secondReader = new StreamReader(second.GetStream());
                    AssertWireFormat(await secondReader.ReadLineAsync(deadline.Token), !connectNmeaFirst);
                }
                await process.WaitForExitAsync(deadline.Token);
                var startup = await errors;
                Assert.True(process.ExitCode == 0, startup);
                Assert.Empty(await output);
                Assert.Contains($"N2K (Actisense ASCII RAW): TCP listener 127.0.0.1:{n2kPort}", startup);
                Assert.Contains($"NMEA 0183: TCP listener 127.0.0.1:{nmeaPort}", startup);
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync();
                }
            }
        }
        finally
        {
            n2kReservation.Stop();
            nmeaReservation.Stop();
            File.Delete(log);
        }
    }

    private static void AssertWireFormat(string? line, bool nmea0183)
    {
        Assert.NotNull(line);
        var bytes = System.Text.Encoding.ASCII.GetBytes(line + "\r\n");
        if (nmea0183)
            Assert.Equal("IIVHW", Nmea0183FrameEncoderTests.Fields(bytes)[0]);
        else
        {
            var message = CanAsciiFrameEncoderTests.Decode(bytes);
            Assert.Equal(128259, message.Pgn);
            Assert.Equal(N2kSim.Core.Pgns.Pgn128259Speed.Create(5).Data, message.Data);
        }
    }

    private static async Task<TcpClient> ConnectAsync(int port, CancellationToken token)
    {
        while (true)
        {
            var client = new TcpClient();
            try
            {
                await client.ConnectAsync(IPAddress.Loopback, port, token);
                return client;
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionRefused)
            {
                client.Dispose();
                await Task.Delay(20, token);
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }
    }

    [Theory]
    [InlineData(null, "nmea0183")]
    [InlineData("udp", "invalid")]
    public void Rejects_Format_Without_Network_And_Unknown_Formats(string? protocol, string format)
    {
        Assert.False(NetworkOptions.TryCreate(protocol, false, null, null, null, false,
            out var options, out var error, format: format));
        Assert.Null(options);
        Assert.NotNull(error);
    }
}
