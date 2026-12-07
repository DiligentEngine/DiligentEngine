using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Models;

/// A bone, which is also a node: a model's hierarchy and its skeleton are the same tree.
public sealed class ModelBone
{
    /// Children, NOT owned. The model owns every bone; this is the shape of the tree.
    private readonly List<ModelBone> m_children = [];

    public string Name = string.Empty;

    /// This bone's index in the model's bone list.
    public int Index;

    /// The parent's index, or -1 for a root.
    public int ParentIndex = -1;

    public Float4x4 LocalTransform = Float4x4.Identity();

    /// Mesh space to bone space, for skinning.
    public Float4x4 InverseBindMatrix = Float4x4.Identity();

    public Float3 Translation = Float3.Zero;
    public Quaternion Rotation = Quaternion.Identity;
    public Float3 Scale = Float3.One;

    /// The mesh this node draws, or -1 for none.
    public int MeshIndex = -1;

    /// The skin this node is bound to, or -1 for none.
    public int SkinIndex = -1;

    /// Whether the file makes this node a bone of its skeleton (an FBX limb or root node), so a
    /// helper bone the skin's joints hang from (3ds Max's Dummy, animated with the pose) joins the
    /// skeleton, where an empty or null node they hang from (Blender's armature object) does not.
    public bool IsSkeletonBone;

    public ReadOnlySpan<ModelBone> Children => CollectionsMarshal.AsSpan(m_children);

    /// Adds a child. NOT owned: the model owns every bone.
    public void AddChild(ModelBone child) => m_children.Add(child);

    /// Drops the child list without releasing anything, since the children belong to the model
    /// rather than to this bone.
    public void ClearChildren() => m_children.Clear();

    /// Rebuilds LocalTransform from the translation, rotation and scale.
    ///
    /// Delegated to Core's Transform, which composes S * R with the translation in the LAST ROW:
    /// the engine's row vector convention, where a point transforms as p * M. Composing it here by
    /// hand would be a second definition of that convention, free to drift from the one in
    /// Transform, which is exactly what happened once.
    public void UpdateLocalTransform() =>
        LocalTransform = new Transform(Translation, Rotation, Scale).ToMatrix();
}
