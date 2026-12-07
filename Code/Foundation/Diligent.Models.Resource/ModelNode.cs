using Diligent.Core;

namespace Diligent.Models.Resource;

/// One node of an imported hierarchy: where it sits, and what it draws.
public sealed class ModelNode
{
    public string Name { get; set; } = string.Empty;

    /// Minus one is a root.
    public int ParentIndex { get; set; } = -1;

    /// `new`, not `default`: a defaulted Transform has an all-zero rotation and a zero scale,
    /// which collapses whatever it is applied to.
    public Transform LocalTransform { get; set; } = new Transform();

    /// An index into the model's mesh list. Minus one is a node that draws nothing, which is
    /// most of them: a hierarchy carries pivots and attachment points as well as geometry.
    public int MeshIndex { get; set; } = -1;
}
