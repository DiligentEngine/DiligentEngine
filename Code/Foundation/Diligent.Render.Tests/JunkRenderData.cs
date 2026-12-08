using System;
using System.Runtime.CompilerServices;

namespace Diligent.Render.Tests;

/// An external renderer's Opaque data: the base fields, and a payload that is NOT mesh data.
///
/// Every byte past the base is 0xFF, so a blind narrowing to MeshRenderData reads a non null
/// BoneMatrices with an enormous BoneCount and files it as an animated caster.
internal sealed class JunkRenderData : RenderData
{
    /// An [InlineArray], as the Beef's `uint8[512]` was, so the junk really sits in the object
    /// rather than behind a reference.
    public JunkArray Junk;

    public JunkRenderData()
    {
        Span<byte> junk = Junk;
        junk.Fill(0xFF);
    }

    [InlineArray(512)]
    public struct JunkArray
    {
        private byte m_element;
    }
}
