using N2kSim.Core.Pgns;

namespace N2kSim.Core.Transport;

/// <summary>Encodes a fully-formed NMEA 2000 message for a gateway or network receiver.</summary>
public interface IFrameEncoder
{
    byte[] Encode(N2kMessage message);
    byte[] Encode(N2kMessage message, DateTime utc) => Encode(message);
}

/// <summary>Default encoder: wraps the N2K_MSG_SEND (0x94) payload in a BST binary frame.</summary>
public sealed class BstFrameEncoder : IFrameEncoder
{
    public byte[] Encode(N2kMessage message)
        => BstFramer.Frame(BstFramer.N2kMsgSend, message.ToActisenseSendPayload());
}

/// <summary>
/// Actisense N2K ASCII encoder: <c>A&lt;DDHHMMSS.mmm&gt; &lt;src&gt;&lt;dst&gt;&lt;P&gt; &lt;PGN&gt; &lt;data-hex&gt;\r\n</c>.
/// A simpler, human-readable bring-up/debug alternative to BST.
/// </summary>
public sealed class AsciiFrameEncoder : IFrameEncoder
{
    private readonly byte _source;

    public AsciiFrameEncoder(byte source = 0x00) => _source = source;

    public byte[] Encode(N2kMessage message)
    {
        var data = Convert.ToHexString(message.Data);
        var line = $"A000000.000 {_source:X2}{message.Destination:X2}{message.Priority:X1} {message.Pgn:X} {data}\r\n";
        return System.Text.Encoding.ASCII.GetBytes(line);
    }
}
