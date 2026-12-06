using Diligent.RHI;

namespace Diligent.RHI.Null;

public sealed class NullAccelStruct : IAccelStruct
{
    public AccelStructType Type { get; private set; } = AccelStructType.BottomLevel;

    /// Zero: there is no device memory to address. A caller building a top level structure from
    /// this would be pointing at nothing, which is correct for a backend that traces no rays.
    public ulong DeviceAddress => 0;

    public void Initialize(AccelStructDesc desc) => Type = desc.Type;
}
