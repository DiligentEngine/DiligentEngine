namespace Diligent.RHI;

/// A backend's texture sampler (filtering, addressing, comparison).
///
/// It lives in its device's table: everything outside the backend names it by SamplerHandle.
public interface ISampler
{
    SamplerDesc Desc { get; }
}
