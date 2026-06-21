using System.IO.Ports;

namespace N2kSim.Core.Transport;

/// <summary>Writes framed bytes to a real Actisense NGX-1-USB virtual COM port (115200 8N1).</summary>
public sealed class WindowsSerialTransport : ISerialTransport
{
    private readonly string _portName;
    private readonly int _baudRate;
    private SerialPort? _port;

    public WindowsSerialTransport(string portName, int baudRate = 115200)
    {
        _portName = portName;
        _baudRate = baudRate;
    }

    public void Open()
    {
        _port = new SerialPort(_portName, _baudRate, Parity.None, 8, StopBits.One)
        {
            Handshake = Handshake.None,
            WriteTimeout = 2000,
            ReadTimeout = 500,
        };
        _port.Open();
    }

    public void Write(ReadOnlySpan<byte> bytes)
    {
        if (_port is null)
            throw new InvalidOperationException("Serial port is not open.");
        var buffer = bytes.ToArray();
        _port.Write(buffer, 0, buffer.Length);
    }

    public void Close() => _port?.Close();

    public void Dispose()
    {
        _port?.Dispose();
        _port = null;
    }
}
