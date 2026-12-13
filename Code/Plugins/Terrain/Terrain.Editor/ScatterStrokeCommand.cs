using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Scenes;

namespace Terrain;

/// One prop stroke as one undo step: the layer's whole instance list before and after.
///
/// Whole rather than incremental because props are FEW, a few hundred at most over a
/// terrain, and the manager re-buckets on a content hash either way, so a diff would buy
/// nothing and would have to describe an erase as well as a place.
///
/// The component is re-resolved on every write, a component being a value the manager owns,
/// and a layer that has gone leaves a no op behind.
public sealed class ScatterStrokeCommand : EditorCommand
{
    /// BORROWED: the page owns the scene.
    private readonly Scene? m_scene;
    private readonly EntityHandle m_owner;
    private readonly uint m_layer;
    private readonly List<Float4x4> m_before = [];
    private readonly List<Float4x4> m_after = [];

    public ScatterStrokeCommand(Scene? scene, EntityHandle owner, uint layer,
        ReadOnlySpan<Float4x4> before, ReadOnlySpan<Float4x4> after)
    {
        m_scene = scene;
        m_owner = owner;
        m_layer = layer;
        m_before.AddRange(before);
        m_after.AddRange(after);
    }

    public override string TypeId => "vegetation.scatter.stroke";

    public override bool Execute() => Write(m_after);

    public override void Undo() => _ = Write(m_before);

    private bool Write(List<Float4x4> instances)
    {
        TerrainVegetationComponentManager? manager =
            m_scene?.GetSystem<TerrainVegetationComponentManager>();
        if ((manager == null) || !manager.Has(m_owner))
        {
            return false;
        }

        List<PropVegetationLayer>? layers = manager.Edit(m_owner).PropLayers;
        if ((layers == null) || ((int)m_layer >= layers.Count))
        {
            return false;
        }

        List<Float4x4> target = layers[(int)m_layer].Instances;
        target.Clear();
        target.AddRange(instances);
        return true;
    }
}
