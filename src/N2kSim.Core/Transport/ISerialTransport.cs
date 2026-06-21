namespace N2kSim.Core.Transport;

/// <summary>Abstraction over the byte sink that carries framed bytes to the gateway.</summary>
public interface ISerialTransport : IDisposable
{
    void Open();
    void Write(ReadOnlySpan<byte> bytes);
    void Close();
}
