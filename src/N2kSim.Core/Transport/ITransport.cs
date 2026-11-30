namespace N2kSim.Core.Transport;

/// <summary>Abstraction over a byte sink for independently framed gateway or network output.</summary>
public interface ITransport : IDisposable
{
    void Open();
    /// <summary>Optionally wait for a receiver before the playback timeline starts.</summary>
    Task WaitForReadyAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    void Write(ReadOnlySpan<byte> bytes);
    void Close();
}
