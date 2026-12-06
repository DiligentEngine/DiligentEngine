using Diligent.RHI;

namespace Diligent.RHI.Null;

public sealed class NullCommandBuffer : ICommandBuffer
{
    /// From its encoder's Finish; ended when it is submitted. A `ulong`, which is what the C#
    /// SubmissionTracker's Begin hands back where Beef had a Recording type.
    public ulong Recording;
}
