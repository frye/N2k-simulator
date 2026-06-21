namespace N2kSim.Core.Transport;

/// <summary>
/// A transport that opens no port: it captures every framed write and prints it as hex.
/// Used for <c>--dry-run</c> and tests.
/// </summary>
public sealed class DryRunTransport : ISerialTransport
{
    private readonly TextWriter _output;
    private readonly List<byte[]> _written = new();

    public DryRunTransport(TextWriter? output = null) => _output = output ?? Console.Out;

    public IReadOnlyList<byte[]> Written => _written;

    public void Open()
    {
    }

    public void Write(ReadOnlySpan<byte> bytes)
    {
        var copy = bytes.ToArray();
        _written.Add(copy);
        _output.WriteLine(ToHex(copy));
    }

    public void Close()
    {
    }

    public void Dispose()
    {
    }

    public static string ToHex(ReadOnlySpan<byte> bytes)
    {
        var parts = new string[bytes.Length];
        for (var i = 0; i < bytes.Length; i++)
            parts[i] = bytes[i].ToString("X2");
        return string.Join(' ', parts);
    }
}
