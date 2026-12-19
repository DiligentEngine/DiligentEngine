using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;

namespace Diligent.Scenes;

/// A light, copyable reference to an entity: a pool index and a generation counter.
///
/// The GENERATION is what makes a stale handle, one whose slot was destroyed and reused,
/// detectable in O(1) with no lookup table at all. Never keep a raw pointer to entity or component
/// data: the pools move, handles do not. Hold a handle and resolve it through the scene.
///
/// The ZERO value is the invalid handle. A struct's constructor does not run for `default`, an
/// array's elements or a field nobody assigned, so the index is kept plus one: all of those read
/// as InvalidIndex rather than as slot 0, the scene's first entity.
public readonly struct EntityHandle : IEquatable<EntityHandle>
{
    public const uint InvalidIndex = 0xFFFFFFFF;

    /// The slot index plus one; zero is no slot. Index wraps it back, InvalidIndex for zero.
    private readonly uint m_indexPlusOne;

    public EntityHandle(uint index, uint generation)
    {
        m_indexPlusOne = unchecked(index + 1);
        Generation = generation;
    }

    public uint Index => unchecked(m_indexPlusOne - 1);

    public uint Generation { get; }

    public static EntityHandle Invalid => default;

    /// Whether this handle was ever assigned. NOT whether it is still valid in a scene, which is
    /// Scene.IsValid's question.
    public bool IsAssigned => Index != InvalidIndex;

    public bool Equals(EntityHandle other) =>
        (Index == other.Index) && (Generation == other.Generation);

    public override bool Equals(object? obj) =>
        (obj is EntityHandle other) && Equals(other);

    public override int GetHashCode() =>
        unchecked((int)(((ulong)Index << 32) | Generation));

    public static bool operator ==(EntityHandle a, EntityHandle b) => a.Equals(b);

    public static bool operator !=(EntityHandle a, EntityHandle b) => !a.Equals(b);
}

/// A PERSISTENT reference to another entity by its stable id.
///
/// The serialized counterpart to EntityHandle, which is a transient index and generation. A
/// dedicated type rather than a bare Guid so tooling can dispatch on it: an inspector renders an
/// entity picker for an EntityRef field and nothing at all for a Guid, and prefab instancing finds
/// the fields to remap by type.
///
/// A DUMB HOLDER, with no cached handle: resolve it at the point of use through Scene.FindEntity,
/// which is the same "re-resolve, never borrow" rule component access follows.
///
/// [Reflect] because that dispatch is the point: the inspector finds what it names by its id, and
/// prefab instancing finds the fields to remap BY TYPE. The Beef wrote
/// `[Reflect(.NonStaticFields)]` for exactly that, and this is the first type in the port whose
/// Beef reflection attribute has a C# counterpart, now that the descriptor generator exists.
[Reflect]
public struct EntityRef : IEquatable<EntityRef>
{
    public Guid Id;

    public EntityRef(Guid id) => Id = id;

    public readonly bool IsNil => Id == default;

    public readonly bool Equals(EntityRef other) => Id == other.Id;

    public override readonly bool Equals(object? obj) => (obj is EntityRef other) && Equals(other);

    public override readonly int GetHashCode() => Id.GetHashCode();

    public static bool operator ==(EntityRef a, EntityRef b) => a.Equals(b);

    public static bool operator !=(EntityRef a, EntityRef b) => !a.Equals(b);
}

/// Identity only, and byte identical to a bare Guid: a field migrated from Guid to EntityRef
/// leaves the format on disk unchanged.
///
/// The Beef put this in a namespace scope `static {}` block beside the type, "matching how Core
/// serializes its own value types". C# has no such block, so it is a static class named as Core's
/// own serializer class is.
public static class EntityRefSerializing
{
    public static void Serialize(ISerializer ar, ref EntityRef value) =>
        Serializing.Serialize(ar, ref value.Id);
}

/// One slot in the entity table.
///
/// A slot OUTLIVES the entity in it: destroying an entity clears the slot and puts its index on
/// the free list, and the generation counter is what tells a handle to the old occupant from one
/// to the new.
public sealed class EntitySlot
{
    public uint Generation { get; set; }

    public bool Active { get; set; }

    /// CACHED: this entity's own flag and every ancestor's. Recomputed at the choke points that
    /// can change it, so reading it is O(1).
    public bool EffectiveActive { get; set; }

    public bool Alive { get; set; }

    public Guid PersistentId { get; set; }

    public string Name { get; set; } = string.Empty;

    /// Back to the state a fresh slot is in, keeping the generation, which must only ever go
    /// forward.
    public void Reset()
    {
        Active = false;
        EffectiveActive = false;
        Alive = false;
        PersistentId = default;
        Name = string.Empty;
    }
}

/// One entity's place in the hierarchy: its local transform, its cached world matrices, and its
/// links.
///
/// The links are a DOUBLY LINKED tree, with head, tail and back pointers, so a splice costs O(1)
/// rather than a walk to find a predecessor or the end of a sibling list.
///
/// CONSTRUCT IT WITH `new`: the matrices default to the identity and every link to the invalid
/// handle, so a defaulted one has zero matrices and links pointing at entity nought.
public struct TransformData
{
    public Transform Local;
    public Float4x4 WorldMatrix;

    /// Last frame's world matrix, which is what a motion vector needs.
    public Float4x4 PrevWorldMatrix;

    public EntityHandle Parent;
    public EntityHandle FirstChild;
    public EntityHandle LastChild;
    public EntityHandle NextSibling;
    public EntityHandle PrevSibling;

    public bool Dirty;
    public bool UpdatedThisFrame;

    public TransformData()
    {
        Local = new Transform();
        WorldMatrix = Float4x4.Identity();
        PrevWorldMatrix = Float4x4.Identity();
        Parent = EntityHandle.Invalid;
        FirstChild = EntityHandle.Invalid;
        LastChild = EntityHandle.Invalid;
        NextSibling = EntityHandle.Invalid;
        PrevSibling = EntityHandle.Invalid;
    }
}

/// The ONE value carrying the scene lane's time scale chain, host by context by group by scene,
/// plus the lane's configured fixed step.
///
/// It exists so the chain is not hand multiplied in several places independently, which is how the
/// terms drift apart. The fixed step ACCUMULATOR stays per scene, since each scene owns its own;
/// the step here is configuration published alongside the scales.
///
/// "Context" is the application level term, handed down as a plain float. Scene stays runtime free
/// and never sees a runtime type: this is CONSTRUCTED at the engine bridge.
///
/// CONSTRUCT IT WITH `new`: every scale defaults to one and the step to a sixtieth, so a defaulted
/// one scales everything to nothing.
public struct FrameTime
{
    /// The host's delta, unscaled.
    public float RawDelta;

    /// The application wide term.
    public float ContextScale;

    /// The group, or instance, term.
    public float GroupScale;

    /// The per scene term.
    public float SceneScale;

    public float FixedStep;

    /// A frame's catch-up cap (the app's MaxFixedStepsPerFrame).
    public uint MaxFixedSteps;

    public FrameTime()
    {
        ContextScale = 1.0f;
        GroupScale = 1.0f;
        SceneScale = 1.0f;
        FixedStep = 1.0f / 60.0f;
        MaxFixedSteps = 4;
    }

    public FrameTime(float rawDelta, float contextScale = 1.0f, float groupScale = 1.0f,
        float sceneScale = 1.0f, float fixedStep = 1.0f / 60.0f, uint maxFixedSteps = 4)
    {
        RawDelta = rawDelta;
        ContextScale = contextScale;
        GroupScale = groupScale;
        SceneScale = sceneScale;
        FixedStep = fixedStep;
        MaxFixedSteps = maxFixedSteps;
    }

    /// What a context level subsystem sees on the variable lane: host by context.
    public readonly float ContextDelta => RawDelta * ContextScale;

    /// What a scene's variable lane sees: the whole chain.
    public readonly float SceneDelta => RawDelta * ContextScale * GroupScale * SceneScale;
}

/// A scene's registered change list (Scene.AddMovedList, Scene.AddActivityList); the invalid id
/// names none.
public struct ChangeListId : IEquatable<ChangeListId>
{
    public const uint InvalidValue = uint.MaxValue;

    public uint Value;

    public ChangeListId() => Value = InvalidValue;

    public ChangeListId(uint value) => Value = value;

    public readonly bool IsValid => Value != InvalidValue;

    public readonly bool Equals(ChangeListId other) => Value == other.Value;

    public override readonly bool Equals(object? obj) =>
        (obj is ChangeListId other) && Equals(other);

    public override readonly int GetHashCode() => Value.GetHashCode();

    public static bool operator ==(ChangeListId a, ChangeListId b) => a.Equals(b);

    public static bool operator !=(ChangeListId a, ChangeListId b) => !a.Equals(b);
}

/// The explicit, ordered lifecycle a scene walks.
///
/// Assembly does NOT happen through observation any more: a module installs systems, and an
/// observer merely reacts at one of these stages.
///
/// There is deliberately no Started or Stopped stage. Both were declared in the first cut and
/// fired nowhere, since Start and Stop are called on the scene directly and out of the registry's
/// sight, and domain logic already has the system hooks. Ship only the stages that fire.
public enum SceneLifecycleStage : byte
{
    /// A scene object exists and systems are being installed into it.
    Composing = 0,

    /// Every module has installed, so cross system state is now reachable.
    SystemsReady,

    /// The scene is being torn down. Drop references here.
    Destroying,

    Count,
}

/// The ordered slots a scene runs each update.
///
/// The ORDER is the contract, and systems that depend on each other rely on it: input and physics
/// readback before gameplay, gameplay before parallel work, everything before the transform
/// recompute, extraction after it. TransformUpdate is internal, driven by the scene itself; a
/// system registers into the others.
public enum ScenePhase : byte
{
    /// Run the component initialisation deferred from Add.
    Initialize,

    /// Physics readback, input application.
    PreUpdate,

    /// Gameplay and AI. Sequential, so a cross component read is safe.
    Update,

    /// Each system's own work, in order like every phase: a system touches only its own data here,
    /// so the phase could run its systems apart one day; it does not.
    AsyncUpdate,

    /// Animation, constraints, late logic.
    PostUpdate,

    /// Internal: the scene propagates dirty transforms.
    TransformUpdate,

    /// Render extraction and spatial indexing, with final transforms ready.
    PostTransform,

    /// Deferred destruction settles here.
    Cleanup,

    Count,
}
