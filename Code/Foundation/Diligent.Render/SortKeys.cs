using System;
using System.Runtime.CompilerServices;
using Diligent.Materials;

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
    /// it two made up addresses. A caller holding managed objects takes the identity overloads
    /// below instead, a C# object having no stable address.
    public static unsafe uint BatchKey(void* first, void* second)
    {
        ulong a = (ulong)(nint)first;
        ulong b = (ulong)(nint)second;
        ulong mixed = unchecked((a >> 4) * Prime + (b >> 4));
        return (uint)(mixed & ((1UL << (int)StateBits) - 1));
    }

    /// The same key from two OBJECTS rather than two addresses, which is what a C# caller has.
    ///
    /// The runtime's identity hash stands in for the address the Beef shifted: it is stable for
    /// an object's lifetime and distinct for distinct live objects. A collision merges two runs
    /// that would have been separate, which is exactly what the Beef risked by dropping a
    /// pointer's low four bits, and costs a state change rather than a wrong draw.
    public static uint BatchKey(object? first, object? second)
    {
        ulong mixed = unchecked((Identity(first) * Prime) + Identity(second));
        return (uint)(mixed & ((1UL << (int)StateBits) - 1));
    }

    /// The same, telling meshes apart by their per submesh materials too: two instances of one
    /// mesh whose second slot differs must not sort into (and be drawn as) one run.
    public static uint BatchKey(object? mesh, object? material,
        ReadOnlyMemory<Material?> submesh)
    {
        ulong mixed = unchecked((Identity(mesh) * Prime) + Identity(material));
        ReadOnlySpan<Material?> slots = submesh.Span;
        for (int i = 0; i < slots.Length; i++)
        {
            mixed = unchecked((mixed * Prime) + Identity(slots[i]));
        }

        return (uint)(mixed & ((1UL << (int)StateBits) - 1));
    }

    /// An object's identity as a number; nought for none, which is what a null slot was.
    private static ulong Identity(object? value) =>
        (value == null) ? 0UL : (ulong)(uint)RuntimeHelpers.GetHashCode(value);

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
