using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.VG;

/// A stack of stencil clip paths, emitting the geometry that writes them.
///
/// Each push takes the next stencil value, so nesting depth IS the value a draw tests against:
/// geometry inside two clips must pass both, which one comparison against the deeper value
/// achieves.
public sealed class ClipPathManager
{
    private readonly List<int> m_stencilRefStack = [];

    public int CurrentStencilRef { get; private set; }

    public int Depth => m_stencilRefStack.Count;

    /// Pushes a clip path, emitting the geometry the renderer draws into the stencil buffer.
    ///
    /// Tessellated WITHOUT antialiasing: a clip is a hard test, and a fringe of partial coverage
    /// would write stencil values for pixels only partly inside.
    public void PushClipPath(Path path, FillRule fillRule, VGBatch batch, float tolerance = 0.25f)
    {
        m_stencilRefStack.Add(CurrentStencilRef);
        CurrentStencilRef++;

        int startIndex = batch.Indices.Count;
        FillTessellator.Tessellate(path, fillRule, Color.White, false, batch.Vertices,
            batch.Indices, tolerance);
        int indexCount = batch.Indices.Count - startIndex;

        // A clip path that tessellated to nothing still counts as pushed, so its pop balances; it
        // simply has no geometry to write.
        if (indexCount <= 0)
        {
            return;
        }

        VGCommand command = new VGCommand
        {
            StartIndex = startIndex,
            IndexCount = indexCount,
            ClipMode = VGClipMode.Stencil,
            StencilRef = CurrentStencilRef,
        };

        batch.Commands.Add(command);
    }

    /// Pops back to the enclosing clip. An unbalanced pop resets to no clip rather than going
    /// negative.
    public void PopClip()
    {
        if (m_stencilRefStack.Count == 0)
        {
            CurrentStencilRef = 0;
            return;
        }

        CurrentStencilRef = m_stencilRefStack[^1];
        m_stencilRefStack.RemoveAt(m_stencilRefStack.Count - 1);
    }

    public void Clear()
    {
        m_stencilRefStack.Clear();
        CurrentStencilRef = 0;
    }
}
