using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Scenes;

/// A component record whose manager was not there when the scene loaded, because its plugin did
/// not load, or has not loaded YET.
///
/// Kept VERBATIM so a save writes it back untouched rather than dropping it, and turned into a
/// real component the moment its manager arrives. Text says which serializer captured the
/// payload, and it is written back through that same encoding only.
public sealed class UnresolvedComponent
{
    public Guid Owner { get; set; }

    /// The manager's serialization id.
    public string TypeId { get; set; } = string.Empty;

    public List<byte> Payload { get; } = [];

    public bool Text { get; set; }

    /// A copy of the record, owned by the caller.
    public UnresolvedComponent Clone()
    {
        UnresolvedComponent copy = new UnresolvedComponent
        {
            Owner = Owner,
            TypeId = TypeId,
            Text = Text,
        };
        copy.Payload.AddRange(Payload);
        return copy;
    }
}

/// A scene SYSTEM's settings block, preserved while the system that owns it is absent and replayed
/// into it when its plugin arrives. The same bargain UnresolvedComponent makes, one level up.
public sealed class UnresolvedSettings
{
    /// The system's settings id.
    public string SystemId { get; set; } = string.Empty;

    public List<byte> Payload { get; } = [];

    public bool Text { get; set; }

    /// A copy of the record, owned by the caller.
    public UnresolvedSettings Clone()
    {
        UnresolvedSettings copy = new UnresolvedSettings
        {
            SystemId = SystemId,
            Text = Text,
        };
        copy.Payload.AddRange(Payload);
        return copy;
    }
}

/// What an instance did to one of its components, kept verbatim while the manager that would apply
/// it is absent.
public sealed class PendingPrefabComponentOp
{
    public enum Kind : byte
    {
        Modify = 0,
        Add = 1,
        Remove = 2,
    }

    public Guid SourceEntity { get; set; }

    public string TypeId { get; set; } = string.Empty;

    public Kind Op { get; set; } = Kind.Modify;

    /// The payload for a modify or an add; empty for a remove.
    public List<byte> Blob { get; } = [];

    /// The payload is the record's data element as text: read from a text scene while the type had
    /// no manager (its plugin absent), so it waits verbatim for that manager.
    public bool Text { get; set; }
}

/// One component's state AS OF SPAWN, captured so an override can be derived rather than tracked.
public sealed class PrefabComponentBaseline
{
    public Guid SourceEntity { get; set; }

    /// The owning manager's serialization id.
    public string TypeId { get; set; } = string.Empty;

    /// The binary capture taken at spawn.
    public List<byte> Blob { get; } = [];
}

/// A prefab instance READ from a scene stream, waiting for its payload.
///
/// The scene serializer cannot resolve a prefab asset itself, having no database, so it parks a
/// descriptor here and the resolve pass respawns it with a caller supplied resolver. The same two
/// phase shape a component's resource reference follows.
public sealed class PendingPrefabInstance
{
    public Guid PrefabId { get; set; }

    /// Nil means a scene root.
    public Guid ParentEntityId { get; set; }

    public Transform RootTransform { get; set; } = new Transform();

    /// Parallel member guid map, as captured.
    public List<Guid> SourceIds { get; } = [];

    public List<Guid> LiveIds { get; } = [];

    /// Source ids the user deleted out of the instance.
    public List<Guid> DestroyedMembers { get; } = [];

    /// Parallel: which members carry a transform override, and what it is.
    public List<Guid> OverrideTransformIds { get; } = [];

    public List<Transform> OverrideTransforms { get; } = [];

    public List<PendingPrefabComponentOp> ComponentOps { get; } = [];

    /// NESTING, mirroring PrefabInstanceState. RootLiveId is the instance root's live id; in a
    /// payload record it is the owner namespace id a nested scene record matches.
    public Guid RootLiveId { get; set; }

    public Guid OwnerRootEntityId { get; set; }

    public Guid NestedRootSourceId { get; set; }

    /// The sibling immediately AFTER the root when it was captured, nil when it was last. A spawn
    /// appends records after the plain members and then restores list order from this link.
    public Guid NextSiblingId { get; set; }

    /// False means the root transform MATCHED its baseline when captured: the scene never moved
    /// this nested instance, so on respawn the owner template's placement wins. A moved root is a
    /// scene override and re-applies. A top level placement always applies, and reverting forces
    /// this false.
    public bool ApplyPlacement { get; set; } = true;
}

/// The runtime record of one spawned prefab instance.
///
/// SourceIds[i] is a member's guid in the PREFAB PAYLOAD, which is the stable key a delta is
/// written against, and LiveIds[i] is the same member's guid in this scene.
///
/// The baselines capture the template's state at spawn, and the scene serializer DIFFS live state
/// against them when saving. So an override is DERIVED: nothing tracks an edit, and undo can never
/// leave the override set disagreeing with what is actually there.
///
/// Never serialized as it stands. A scene persists an instance as a reference plus deltas, or
/// expanded for a snapshot, and rebuilds this on load.
public sealed class PrefabInstanceState
{
    /// The prefab asset, and the live root this instance hangs from.
    public Guid PrefabId { get; set; }

    public Guid RootEntityId { get; set; }

    /// Parallel: payload guid to live guid.
    public List<Guid> SourceIds { get; } = [];

    public List<Guid> LiveIds { get; } = [];

    /// The template's local transforms, parallel to SourceIds.
    public List<Transform> BaselineTransforms { get; } = [];

    public List<PrefabComponentBaseline> ComponentBaselines { get; } = [];

    /// Component operations whose manager was absent when the instance spawned, such as a plugin's
    /// types. Kept so the next save re-emits them, and applied the moment the manager arrives.
    public List<PendingPrefabComponentOp> UnresolvedComponentOps { get; } = [];

    /// NESTING. An instance spawned BY another instance's payload links to its owner, and
    /// NestedRootSourceId is this instance's identity in the OWNER's namespace, which is what a
    /// rebuild matches on. Nil means top level.
    public Guid OwnerRootEntityId { get; set; }

    public Guid NestedRootSourceId { get; set; }

    /// Top level only, and TRANSIENT, recomputed at spawn: every prefab this instance's payload
    /// consumed, its own and its nested ones. A template edit to any of them rebuilds this instance
    /// through its owner.
    public List<Guid> ReferencedPrefabIds { get; } = [];
}
