using N2kSim.Core.Transport;

namespace N2kSim.Core.Playback;

public sealed record PlaybackOutput(ITransport Transport, IFrameEncoder Encoder);
