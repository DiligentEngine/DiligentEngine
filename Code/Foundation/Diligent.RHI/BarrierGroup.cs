using System;

namespace Diligent.RHI;

/// Barriers submitted TOGETHER.
///
/// Together because a backend merges them into one pipeline barrier: issuing them separately
/// serialises what could have been a single stall.
///
/// This is the one descriptor that keeps the Beef's SPANS, which makes it a ref struct. The rest
/// hold ReadOnlyMemory, because a descriptor has to be storable (the capture and validation
/// layers keep them) and because a ref struct cannot be Nullable, which FragmentState? is. A
/// barrier group is neither stored nor nullable, and it IS built once per transition on the frame
/// path, where ICommandEncoder's TransitionTexture puts one barrier on the stack and hands it
/// over: with memory instead of a span that convenience would allocate every call.
public ref struct BarrierGroup
{
    public ReadOnlySpan<BufferBarrier> BufferBarriers = default;
    public ReadOnlySpan<TextureBarrier> TextureBarriers = default;
    public ReadOnlySpan<MemoryBarrier> MemoryBarriers = default;

    public BarrierGroup()
    {
    }
}
