using System.Collections.Generic;
using Diligent.Core;
using Diligent.RHI;

namespace Diligent.RHI.Null;

/// The single adapter the null backend offers, reporting itself as a CPU device.
///
/// Cpu rather than Unknown so it sorts LAST: a process that also has a real GPU backend should
/// never pick this one by taking element zero.
public sealed class NullAdapter : IAdapter
{
    private readonly List<NullDevice> m_devices = [];

    public void GetInfo(AdapterInfo outInfo)
    {
        outInfo.Name = "Null Device";
        outInfo.VendorId = 0;
        outInfo.DeviceId = 0;
        outInfo.Type = AdapterType.Cpu;
    }

    /// The adapter OWNS the devices it makes, so a caller may drop one without leaking.
    /// IDevice.Destroy is a no op for the same reason.
    public Result<IDevice> CreateDevice(DeviceDesc desc)
    {
        NullDevice device = new NullDevice
        {
            Features = desc.RequiredFeatures,
        };

        m_devices.Add(device);
        return Result<IDevice>.Ok(device);
    }

    /// Frees the devices it owns, which the backend's Destroy reaches: the Beef freed them in its
    /// destructor, and a C# finalizer may not touch the tables they hold.
    public void Release()
    {
        foreach (NullDevice device in m_devices)
        {
            device.Dispose();
        }

        m_devices.Clear();
    }
}
