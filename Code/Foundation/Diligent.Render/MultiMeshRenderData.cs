using System;
using Diligent.Core;

namespace Diligent.Render;

/// An instanced SET: one mesh and material drawn many times, whose per instance transforms live in a
/// persistent GPU buffer the renderer keys by this set's own id and uploads only when the version
/// changes.
///
/// Extraction emits ONE of these per instanced component rather than one per instance, so the per
/// frame cost does not grow with the crowd. The base carries the shared mesh, material and MERGED
/// bounds, so the set culls as a single volume; the base's world transform is unused, since each
/// instance has its own.
///
/// The borrowed arrays are `ReadOnlyMemory&lt;T&gt;` for the reason MeshRenderData's are.
public class MultiMeshRenderData : MeshRenderData
{
    /// A stable tag of the set's scene and entity, which is the renderer's persistent buffer slot.
    public ulong Key;

    /// The per instance world transforms, borrowed and valid this frame.
    public ReadOnlyMemory<Float4x4> Transforms;

    /// Optional per instance tints. Empty uses the shared colour.
    public ReadOnlyMemory<Color> Tints;

    public uint InstanceCount;

    /// The per instance distance fade in metres, nought or below at the end meaning none: full
    /// density inside the start and a smoothstep to nothing at the end, evaluated PER INSTANCE in
    /// the vertex shaders against its own camera distance and its rank, which is its place in the
    /// set's random order and which the renderer writes into its tint's alpha at upload.
    ///
    /// The draw count prefix stays the coarse bound; this is what removes the SEAM between
    /// neighbouring chunks, a vegetation layer's window being what fills it in.
    ///
    /// NAMED APART from the base's Fade, which is the single mesh screen door dither.
    public float FadeStart;
    public float FadeEnd;

    /// Instances to UPLOAD when more than InstanceCount are borrowed; nought means the instance
    /// count.
    ///
    /// A distance faded set uploads its whole list ONCE and then draws a prefix that moves with the
    /// camera without re-uploading, so Transforms and Tints hold this many entries.
    public uint UploadCount;

    /// Bumped when the transforms change, so the renderer re-uploads only then.
    public uint Version;

    /// A shared pool of skinning palettes, borrowed for the frame. With these the set draws skinned,
    /// each instance taking one of the palettes.
    public ReadOnlyMemory<Float4x4> PosePool;

    /// Last frame's palettes, for per bone motion vectors. Empty reuses the current ones.
    public ReadOnlyMemory<Float4x4> PreviousPosePool;

    /// How many distinct phases there are.
    public uint PoseCount;

    /// Bones per palette.
    ///
    /// NAMED APART from the base's BoneCount, which belongs to the single mesh path and stays nought
    /// for a crowd. Reading the base field here compiles and silently disables skinning.
    public uint PoseBoneCount;

    public PoseAssignment PoseAssignment = PoseAssignment.Hashed;

    /// Consumed only under the explicit policy, and borrowed. Empty there means the caller's array
    /// was absent or the wrong size, which falls back to hashing.
    public ReadOnlyMemory<uint> PoseIndices;

    /// A pool of several clips: each instance's clip index, borrowed, InstanceCount entries; empty
    /// puts every instance on clip nought. The clip picks the block, the policy the phase.
    public ReadOnlyMemory<uint> InstanceClips;

    /// Palettes per clip, a block per clip in order; nought is one clip, the whole pool.
    public uint PosesPerClip;
}
