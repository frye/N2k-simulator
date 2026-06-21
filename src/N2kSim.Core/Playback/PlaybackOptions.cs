namespace N2kSim.Core.Playback;

/// <summary>Tunable parameters for a playback run.</summary>
public sealed class PlaybackOptions
{
    /// <summary>NMEA 2000 Sequence ID stamped on emitted PGNs (0xFF = unused).</summary>
    public byte Sid { get; init; } = 0xFF;

    /// <summary>Playback speed multiplier; &gt;1 faster, &lt;1 slower, ≤0 = as fast as possible.</summary>
    public double SpeedFactor { get; init; } = 1.0;

    /// <summary>NMEA 2000 priority for emitted PGNs.</summary>
    public byte Priority { get; init; } = 2;
}
