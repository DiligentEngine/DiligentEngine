using System;

namespace Diligent.RHI;

public struct FragmentState
{
    public ProgrammableStage Shader = new ProgrammableStage();

    /// One per colour attachment, in attachment order.
    public ReadOnlyMemory<ColorTargetState> Targets = default;

    public FragmentState()
    {
    }
}
