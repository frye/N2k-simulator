namespace N2kSim.Core.Devices;

/// <summary>Enumerates the serial ports available on the host.</summary>
public interface IPortEnumerator
{
    IReadOnlyList<SerialPortInfo> Enumerate();
}
