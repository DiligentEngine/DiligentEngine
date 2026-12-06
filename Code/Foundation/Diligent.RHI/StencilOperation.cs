namespace Diligent.RHI;

/// What happens to the stored stencil value at each outcome of the test.
public enum StencilOperation : uint
{
    Keep,
    Zero,
    Replace,
    IncrementClamp,
    DecrementClamp,
    Invert,
    IncrementWrap,
    DecrementWrap,
}
