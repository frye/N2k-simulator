namespace N2kSim.Core.Devices;

/// <summary>Describes a serial port and (when known) its USB identity.</summary>
public sealed record SerialPortInfo(string PortName, string? Description, ushort? Vid, ushort? Pid);
