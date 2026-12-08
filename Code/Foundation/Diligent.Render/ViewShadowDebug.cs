using System.Runtime.CompilerServices;

namespace Diligent.Render;

/// What one view's shadow composition came to, for the tests and the tools to read back.
public struct ViewShadowDebug
{
    /// Whether this view's own scene had a directional caster and fitted cascades.
    public bool Directional = false;

    /// Whether the cascade map existed at all this frame, which every view must declare a
    /// read of even when its own scene casts nothing.
    public bool MapBound = false;

    /// This view's scene's first entry in the frame's concatenated local shadow buffer.
    public uint LocalEntryBase = 0;

    /// Of the scene's casters, those whose shadow can reach this view
    /// (ShadowMath.CasterShadowReachesView): what its cascades draw from.
    public uint DirectionalCasters = 0;

    /// Of those, the ones each cascade draws: whose shadow can land on what it shades. An
    /// [InlineArray], as the Beef's `uint32[ShadowCascades.Count]` was.
    public CascadeCasterArray CascadeCasters;

    /// Of its cascades, those whose slice holds anything the scene draws (the others draw no
    /// casters).
    public uint CascadesWithReceivers = 0;

    public ViewShadowDebug()
    {
    }

    [InlineArray(ShadowCascades.Count)]
    public struct CascadeCasterArray
    {
        private uint m_element;
    }
}
