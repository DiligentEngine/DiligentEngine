using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Models;

/// A skin: the joints a mesh is bound to, and the bind pose those joints were bound in.
///
/// The two lists are PARALLEL, one inverse bind matrix per joint, which is why they are added
/// together rather than separately.
public sealed class ModelSkin
{
    private readonly List<int> m_joints = [];
    private readonly List<Float4x4> m_inverseBindMatrices = [];

    public string Name = string.Empty;

    /// The skeleton root this skin hangs from, or -1 when the file did not say.
    public int SkeletonRootIndex = -1;

    public ReadOnlySpan<int> Joints => CollectionsMarshal.AsSpan(m_joints);

    public ReadOnlySpan<Float4x4> InverseBindMatrices =>
        CollectionsMarshal.AsSpan(m_inverseBindMatrices);

    public int JointCount => m_joints.Count;

    public void AddJoint(int boneIndex, Float4x4 inverseBindMatrix)
    {
        m_joints.Add(boneIndex);
        m_inverseBindMatrices.Add(inverseBindMatrix);
    }
}
