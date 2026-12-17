using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Diligent.Imaging;

namespace Diligent.VG;

/// The geometry and draw commands a context produces, for a renderer to consume.
///
/// The lists are exposed because the tessellation and clip code writes straight into them: this is
/// a buffer being filled, not an object with an invariant to protect.
public sealed class VGBatch
{
    /// The revisions handed out so far, over every batch of the process.
    private static ulong s_revisions;

    public List<VGVertex> Vertices { get; } = [];

    public List<uint> Indices { get; } = [];

    public List<VGCommand> Commands { get; } = [];

    /// Analytic boxes' vertices, six to a box, for Box mode commands (no indices).
    public List<VGBoxVertex> BoxVertices { get; } = [];

    /// Offscreen layers, in the order they were pushed (a child after its parent).
    public List<VGLayer> Layers { get; } = [];

    /// The textures commands refer to by index. NOT OWNED: the context manages their lifetime. By
    /// convention index zero is a one by one white texture, which is what lets a solid colour draw
    /// share the textured pipeline.
    public List<ImageData> Textures { get; } = [];

    /// Sources whose renderer side GPU cache entries must be DROPPED before this batch's textures
    /// are considered, such as an evicted gradient ramp.
    ///
    /// Identity keys only. The renderer compares references and never dereferences them, because
    /// by the time it sees this list the object may already be gone.
    public List<ImageData> EvictedTextures { get; } = [];

    /// What a distance field command's shader needs for its screen space antialiasing: the spread
    /// in texels, and the atlas it was baked against.
    public float DistanceFieldPixelRange { get; set; } = 4.0f;

    public float DistanceFieldAtlasWidth { get; set; } = 512.0f;

    public float DistanceFieldAtlasHeight { get; set; } = 512.0f;

    /// Which content this is: unique among every batch, and new at each Clear. With the same
    /// revision and the same counts a batch holds the same geometry, so a renderer that uploaded
    /// it need not upload it again (a window whose GUI did not change draws its last batch again).
    /// Appending changes the counts; a writer that edits geometry in place after it was drawn
    /// calls MarkChanged.
    public ulong Revision { get; private set; } = Interlocked.Increment(ref s_revisions);

    public int CommandCount => Commands.Count;

    public int VertexCount => Vertices.Count;

    public int IndexCount => Indices.Count;

    /// Nothing to draw: no command, or no geometry of either kind. Geometry with no command is
    /// never submitted, and a command with no geometry draws nothing.
    public bool IsEmpty => (Commands.Count == 0)
        || (((Vertices.Count == 0) || (Indices.Count == 0)) && (BoxVertices.Count == 0));

    public ReadOnlySpan<VGVertex> GetVertexData() => CollectionsMarshal.AsSpan(Vertices);

    public ReadOnlySpan<uint> GetIndexData() => CollectionsMarshal.AsSpan(Indices);

    public VGCommand GetCommand(int index) => Commands[index];

    /// The texture a command draws with, or null when it has none or names one that is not there.
    public ImageData? GetTextureForCommand(int index)
    {
        VGCommand command = Commands[index];
        if ((command.TextureIndex >= 0) && (command.TextureIndex < Textures.Count))
        {
            return Textures[command.TextureIndex];
        }

        return null;
    }

    /// Says the geometry is no longer what was uploaded: an edit that leaves the counts alone.
    public void MarkChanged() => Revision = Interlocked.Increment(ref s_revisions);

    /// Empties everything for reuse, the TEXTURE LIST INCLUDED. The caller re-adds what it needs,
    /// starting with the white fallback at index zero.
    public void Clear()
    {
        MarkChanged();
        Vertices.Clear();
        Indices.Clear();
        Commands.Clear();
        BoxVertices.Clear();
        Layers.Clear();
        Textures.Clear();
        EvictedTextures.Clear();
    }

    public void Reserve(int vertexCount, int indexCount, int commandCount)
    {
        Vertices.EnsureCapacity(vertexCount);
        Indices.EnsureCapacity(indexCount);
        Commands.EnsureCapacity(commandCount);
    }
}
