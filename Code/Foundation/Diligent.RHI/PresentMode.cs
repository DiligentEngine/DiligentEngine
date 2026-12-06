namespace Diligent.RHI;

/// How a swap chain hands finished images to the display.
///
/// Fifo is the only one every backend must support; the rest are requests. Immediate
/// tears, Mailbox replaces an undisplayed image rather than blocking, and FifoRelaxed
/// tears only when a frame arrives late.
public enum PresentMode : uint
{
    Immediate,
    Mailbox,
    Fifo,
    FifoRelaxed,
}
