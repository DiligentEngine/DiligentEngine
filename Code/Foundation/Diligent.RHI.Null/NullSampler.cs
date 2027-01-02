namespace Diligent.RHI.Null;

using Diligent.RHI;

public sealed class NullSampler : ISampler
{
    public SamplerDesc Desc { get; private set; }

    public void Initialize(SamplerDesc desc) => Desc = desc;
}
