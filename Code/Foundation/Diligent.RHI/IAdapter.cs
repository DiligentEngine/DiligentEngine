using Diligent.Core;

namespace Diligent.RHI;

/// One physical GPU: ask what it can do, then make a device from it.
public interface IAdapter
{
    /// Fills in the name, vendor, features and limits. The caller supplies the object, so one can
    /// be reused across adapters.
    void GetInfo(AdapterInfo outInfo);

    Result<IDevice> CreateDevice(DeviceDesc desc);
}
