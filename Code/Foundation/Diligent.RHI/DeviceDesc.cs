namespace Diligent.RHI;

/// What to create a logical device with.
///
/// The queue counts are REQUESTS. A device may hand back fewer, or map several onto one hardware
/// queue, so a caller checks GetQueueCount afterwards rather than assuming it got what it asked
/// for.
public struct DeviceDesc
{
    public DeviceFeatures RequiredFeatures = new DeviceFeatures();
    public uint GraphicsQueueCount = 1;

    /// Zero means "no dedicated compute queue": work still runs, on the graphics queue.
    public uint ComputeQueueCount = 0;

    public uint TransferQueueCount = 0;
    public string? Label = null;

    public DeviceDesc()
    {
    }
}
