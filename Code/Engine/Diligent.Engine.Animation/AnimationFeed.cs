using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;
using Diligent.Engine.Render;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Animation;

/// What the animation managers share: naming the meshes a player poses.
///
/// Both the clip and the graph managers do exactly this, and the instanced one does its own
/// version over the instanced pool, so the target list lives here rather than being written
/// out twice.
public static class AnimationFeed
{
    /// The target list, by stable id. The same shape for every animation component, so a
    /// scene written by one reads the same as a scene written by the other; the instanced one
    /// keys it "targets", as its field is named.
    public static void SerializeTargets(ISerializer ar, List<EntityRef> targets,
        string key = "meshEntities")
    {
        ArgumentNullException.ThrowIfNull(ar);
        ArgumentNullException.ThrowIfNull(targets);

        ar.Key(key);
        uint count = (uint)targets.Count;
        ar.BeginArray(ref count);
        if (ar.Mode == SerializeMode.Read)
        {
            targets.Clear();
            targets.EnsureCapacity((int)count);
            for (uint i = 0; i < count; i++)
            {
                Guid id = Guid.Empty;
                SerializeValue(ar, ref id);
                targets.Add(new EntityRef(id));
            }
        }
        else
        {
            for (int i = 0; i < targets.Count; i++)
            {
                Guid id = targets[i].Id;
                SerializeValue(ar, ref id);
            }
        }

        ar.EndArray();
    }
}

/// Which animator posed each mesh at its last update: what an animator manager answers
/// ISkinningPaletteSource from, so a mesh holds no pointer into the animator's player.
/// Recorded afresh each frame (Begin, Record, End); its Version changes when the meshes posed
/// differ from the last frame's, or a posed mesh's palette comes or goes with its animator's
/// player evaluating (ISkinningPaletteSource.PosedVersion).
public sealed class PosedMeshes
{
    /// By the mesh's entity index; the whole handle kept, so a reused slot reads as unposed.
    private Dictionary<uint, Posed> m_byMesh = [];

    /// Last frame's, while this frame's are recorded.
    private Dictionary<uint, Posed> m_previous = [];

    /// This frame's that last frame posed too.
    private int m_kept;
    private ulong m_version;

    /// Changes whenever a mesh starts or stops being posed, or its palette comes or goes; the
    /// same meshes posed again (by whichever animator) leave it.
    public ulong Version => m_version;

    /// Starts a frame's recording: last frame's meshes are kept aside to compare with.
    public void Begin()
    {
        (m_byMesh, m_previous) = (m_previous, m_byMesh);
        m_byMesh.Clear();
        m_kept = 0;
    }

    /// `evaluated`: the animator's player has matrices to give (Posed.Evaluated).
    public void Record(EntityHandle mesh, EntityHandle animator, bool evaluated = true)
    {
        // A second animator naming it this frame.
        bool again = m_byMesh.TryGetValue(mesh.Index, out Posed now) && (now.Mesh == mesh);
        m_byMesh[mesh.Index] = new Posed(mesh, animator, evaluated);
        if (again)
        {
            return;
        }

        if (m_previous.TryGetValue(mesh.Index, out Posed was) && (was.Mesh == mesh))
        {
            m_kept++;
            if (was.Evaluated != evaluated)
            {
                // Its palette arrived (or went) with no mesh starting or stopping.
                m_version++;
            }
        }
        else
        {
            // Starts being posed.
            m_version++;
        }
    }

    /// Ends the frame's recording.
    public void End()
    {
        if (m_kept < m_previous.Count)
        {
            // One of last frame's is posed no longer.
            m_version++;
        }
    }

    /// The animator that posed `mesh` at its last update, or Invalid.
    public EntityHandle AnimatorOf(EntityHandle mesh) =>
        (m_byMesh.TryGetValue(mesh.Index, out Posed posed) && (posed.Mesh == mesh))
            ? posed.Animator
            : EntityHandle.Invalid;

    /// Records the meshes the animator on `owner` poses: its own entity's when it names none,
    /// otherwise every named target resolved afresh (an id becomes a live handle each frame, so
    /// a target destroyed and respawned is picked up).
    /// `evaluated`: the animator's player has matrices to give.
    public void RecordAll(Scene scene, MeshComponentManager meshes, EntityHandle owner,
        List<EntityRef>? targets, bool evaluated)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(meshes);

        if ((targets == null) || (targets.Count == 0))
        {
            RecordOne(meshes, owner, owner, evaluated);
            return;
        }

        foreach (EntityRef target in targets)
        {
            RecordOne(meshes, scene.FindEntity(target.Id), owner, evaluated);
        }
    }

    private void RecordOne(MeshComponentManager meshes, EntityHandle mesh, EntityHandle owner,
        bool evaluated)
    {
        if (mesh.IsAssigned && meshes.Has(mesh))
        {
            Record(mesh, owner, evaluated);
        }
    }

    private readonly struct Posed
    {
        public Posed(EntityHandle mesh, EntityHandle animator, bool evaluated)
        {
            Mesh = mesh;
            Animator = animator;
            Evaluated = evaluated;
        }

        public EntityHandle Mesh { get; }

        public EntityHandle Animator { get; }

        /// Its animator's player has matrices to give: until it first evaluates (its skeleton or
        /// clips still loading) the mesh is posed with no palette, which reads as not posed.
        public bool Evaluated { get; }
    }
}
