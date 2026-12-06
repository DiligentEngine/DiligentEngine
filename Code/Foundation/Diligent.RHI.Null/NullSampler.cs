using Diligent.RHI;

namespace Diligent.RHI.Null;

public sealed class NullSampler : ISampler
{
    public SamplerDesc Desc { get; private set; }

    public void Initialize(SamplerDesc desc) => Desc = desc;
}
