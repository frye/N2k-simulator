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

    /// <summary>When set, records before this UTC instant are pre-rolled into state but not emitted.</summary>
    public DateTime? StartUtc { get; init; }

    /// <summary>Repeat the log from the (re-applied) start once the end is reached.</summary>
    public bool Loop { get; init; }

    /// <summary>Emit PGN 126992 System Time on each timestamped record.</summary>
    public bool IncludeSystemTime { get; init; }

    /// <summary>When set, override every emitted PGN's priority with this value.</summary>
    public byte? PriorityOverride { get; init; }
}
