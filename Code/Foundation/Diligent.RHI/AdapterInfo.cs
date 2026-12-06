namespace Diligent.RHI;

/// What one physical adapter is, and what it can do.
///
/// The Beef's Name was a String the info OWNED, which is why GetInfo fills an AdapterInfo rather
/// than returning one: the caller supplied the storage. A C# string needs no such arrangement,
/// and GetInfo keeps its shape so a caller can reuse one info across adapters.
public sealed class AdapterInfo
{
    public string Name = string.Empty;
    public uint VendorId;
    public uint DeviceId;
    public AdapterType Type = AdapterType.Unknown;

    /// Read before creating a device, and narrowed into the DeviceDesc that creates it.
    public DeviceFeatures SupportedFeatures = new DeviceFeatures();
}
