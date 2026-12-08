using static Diligent.Core.Math;

namespace Diligent.Render;

/// The draw list's sort keys.
///
/// A sixty four bit key with its fields ordered by SIGNIFICANCE, so one ascending sort puts the
/// draws in the order the frame wants: the category groups draws by the renderer that draws them,
/// the state bits cluster identical pipelines together so the state changes between them are few,
/// and the depth orders within that, front to back for opaque work and back to front for blended,
/// which the producer inverts before packing.
public static class SortKeys
{
    public const uint DepthBits = 24;
    public const uint StateBits = 24;

    private const ulong Prime = 1099511628211UL;

    /// Folds two borrowed resource identities into the clustering key.
    ///
    /// Pointer derived, which is fine for a key that lives one frame: the renderer checks exact
    /// equality again before it fuses two draws, so a collision costs a fusion that did not happen
    /// rather than a draw that was wrong.
    ///
    /// Still takes raw pointers, as the Beef did: nothing is dereferenced, and its own test feeds
    /// it two made up addresses. The Beef has one real caller, in Render.Backend.Tests, which takes
    /// the addresses of two managed objects; a C# object has no stable address, so when that caller
    /// is ported this will want an identity based overload beside it.
    public static unsafe uint BatchKey(void* first, void* second)
    {
        ulong a = (ulong)(nint)first;
        ulong b = (ulong)(nint)second;
        ulong mixed = unchecked((a >> 4) * Prime + (b >> 4));
        return (uint)(mixed & ((1UL << (int)StateBits) - 1));
    }

    public static ulong MakeSortKey(ushort category, uint stateBits, uint depthBits)
    {
        ulong categoryPart = category;
        ulong statePart = stateBits & ((1UL << (int)StateBits) - 1);
        ulong depthPart = depthBits & ((1UL << (int)DepthBits) - 1);
        return (categoryPart << (int)(StateBits + DepthBits)) | (statePart << (int)DepthBits)
            | depthPart;
    }

    /// Quantises a normalised depth into the key's depth field, inverting it for the back to front
    /// categories.
    public static uint QuantizeDepth(float depth01, bool invert)
    {
        float depth = Clamp(depth01, 0.0f, 1.0f);
        if (invert)
        {
            depth = 1.0f - depth;
        }

        const uint MaxDepth = (1U << (int)DepthBits) - 1;
        return (uint)(depth * MaxDepth);
    }
}
