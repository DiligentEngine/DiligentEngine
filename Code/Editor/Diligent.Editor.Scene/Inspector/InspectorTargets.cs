using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

/// What an inspector section edits: a component on an entity, or a system's settings block. The
/// rows read through Instance and write through the undoable verbs here, so one reflected source
/// (FieldPropertySource) serves both.
///
/// THE BEEF HANDED OUT AN ADDRESS (`void* Address`) and wrote fields through pointer arithmetic.
/// A C# component lives in a managed array, so the live value is handed out BOXED: the rows read
/// that box, and a write goes back through the manager (see ComponentFieldAccess). With the
/// addresses go the raw integer writes: an enum row carries the enum's own boxed value, which is
/// what a reflected write wants anyway.
public abstract class InspectorTarget
{
    protected InspectorTarget(SceneEditContext edit) => Edit = edit;

    public SceneEditContext Edit { get; }

    /// The type the rows were made for.
    public abstract Type TargetType { get; }

    /// The LIVE instance, re-resolved on every call: a class as itself, a value type as the box the
    /// owner keeps. Null when it is gone.
    public abstract object? Instance { get; }

    public abstract void SetProperty(string field, object? value);

    public abstract void SetEntityRef(string field, Guid target);

    /// An in place edit that does not fit a property command, as one undo step: the instance is
    /// snapshotted, mutated, restored, and the mutated form re-applied through the undoable path.
    ///
    /// A non empty `mergeKey` collapses consecutive edits carrying the same key into one step,
    /// which is what makes a slider drag over a nested value a single undo.
    public abstract void Mutate(Action<object> mutate, string mergeKey);

    /// The common case: its own undo step, merging with nothing.
    public void Mutate(Action<object> mutate) => Mutate(mutate, string.Empty);

    /// The target a [SceneOnly] field's rows read: a settings block's own values while the rest
    /// show a profile's. Itself for a component; null where there is no scene block (a profile
    /// asset's values), which leaves those rows out.
    public virtual InspectorTarget? SceneOnlyTarget => this;

    /// Points a Ref&lt;T&gt; field at another asset, for a target the typed component and settings
    /// paths do not cover. Nothing by default.
    public virtual void SetReference(string field, Guid id)
    {
    }

    /// The entity whose data this is, for a row that reads around it (a bone name lists its
    /// animator's bones). Nil where the target is no entity's.
    public virtual Guid EntityId => Guid.Empty;
}

/// A component on an entity, both named so the target survives the pool moving.
public sealed class ComponentTarget : InspectorTarget
{
    public ComponentTarget(SceneEditContext edit, Guid id, Type type)
        : base(edit)
    {
        Id = id;
        Type = type;
    }

    public Guid Id { get; }

    public Type Type { get; }

    public override Type TargetType => Type;

    public override Guid EntityId => Id;

    public override object? Instance =>
        ComponentFieldAccess.Box(Edit.FindManager(Type), Edit.Resolve(Id));

    public override void SetProperty(string field, object? value) =>
        Edit.SetComponentProperty(Id, Type, field, value);

    public override void SetEntityRef(string field, Guid target) =>
        Edit.SetComponentEntityRef(Id, Type, field, target);

    /// Only a serializable component can be snapshotted; anything else is left alone.
    public override void Mutate(Action<object> mutate, string mergeKey)
    {
        ArgumentNullException.ThrowIfNull(mutate);

        EntityHandle e = Edit.Resolve(Id);
        ComponentManagerBase? manager = Edit.FindManager(Type);
        if ((manager == null) || !e.IsAssigned || !manager.HasComponent(e))
        {
            return;
        }

        // Snapshot A, the current state.
        List<byte> before = [];
        Edit.CopyComponent(Id, Type, before);
        if (before.Count == 0)
        {
            return;
        }

        object? live = manager.GetComponentBoxed(e);
        if (live == null)
        {
            return;
        }

        // The box is now B, and storing it writes the live component.
        mutate(live);
        if (!manager.SetComponentBoxed(e, live))
        {
            return;
        }

        // Snapshot B, then back to A, so the paste below is the one undoable step.
        List<byte> after = [];
        Edit.CopyComponent(Id, Type, after);
        RestoreBlob(manager, e, before);
        if (after.Count > 0)
        {
            _ = Edit.PasteComponent(Id, [.. after], mergeKey);
        }
    }

    /// Reads a copied component blob (its manager id, then the component) straight back in.
    private static void RestoreBlob(ComponentManagerBase manager, EntityHandle e, List<byte> blob)
    {
        MemoryStream buffer = new MemoryStream();
        _ = buffer.Write([.. blob]);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        BinarySerializer ar = new BinarySerializer(buffer, SerializeMode.Read);
        string typeId = string.Empty;
        Serializing.Serialize(ar, "type", ref typeId);
        manager.ReadComponent(ar, e);
    }
}

/// A scene system's settings block, named by its type.
///
/// The values a row shows are the ones in effect: a profile's while the block's source is a
/// profile, the scene's own otherwise. A [SceneOnly] field's rows read the scene's own block
/// through SceneOnlyTarget. An edit is routed by the edit context, field by field.
public sealed class SettingsTarget : InspectorTarget
{
    private SettingsTarget? m_sceneOnlyTarget;

    public SettingsTarget(SceneEditContext edit, Type settingsType, bool sceneOnly = false)
        : base(edit)
    {
        Type = settingsType;
        SceneOnly = sceneOnly;
    }

    public Type Type { get; }

    public bool SceneOnly { get; }

    public override Type TargetType => Type;

    public override object? Instance => Edit.SettingsValues(Type, SceneOnly);

    public override InspectorTarget SceneOnlyTarget
    {
        get
        {
            if (SceneOnly)
            {
                return this;
            }

            m_sceneOnlyTarget ??= new SettingsTarget(Edit, Type, true);
            return m_sceneOnlyTarget;
        }
    }

    public override void SetProperty(string field, object? value) =>
        Edit.SetSceneSettingProperty(Type, field, value);

    /// A settings block holds no entity references.
    public override void SetEntityRef(string field, Guid target)
    {
    }

    /// Mutates the scene's own block: the blocks that take a profile's values have no field edited
    /// this way.
    public override void Mutate(Action<object> mutate, string mergeKey)
    {
        ArgumentNullException.ThrowIfNull(mutate);

        SceneSystem? system = Edit.FindSystemBySettingsType(Type);
        object? live = system?.Settings;
        if ((system == null) || (live == null))
        {
            return;
        }

        List<byte> before = [];
        SceneSettingsBlock.Capture(system, before);
        mutate(live);

        List<byte> after = [];
        SceneSettingsBlock.Capture(system, after);
        _ = SceneSettingsBlock.Apply(system, before);
        _ = Edit.ApplySceneSettingsBlock(Type, after);
    }
}

/// How a script property row reaches its value. THE BEEF'S `BehaviorPropertyValue` is this port's
/// `BehaviorValue`, the one form a behaviour value takes.
///
/// How a script property row reaches its value: the effective value (the override, else the class
/// default), and the undoable set and remove of the override. Held by the row's closures through
/// the view.
public sealed class ScriptPropertyAccess
{
    public Func<Diligent.Behavior.BehaviorValue>? Effective;

    public Action<Diligent.Behavior.BehaviorValue>? SetOverride;

    public Action? RemoveOverride;
}

/// What an inspector source showed at its last look, as the bytes its data serializes to. A source
/// the inspector looks at every frame (its data may change under it: an undo, a simulation) tells
/// the grid only when Take finds the bytes moved, so a frame where nothing moved costs the grid no
/// layout.
public sealed class ShownState
{
    private readonly List<byte> m_seen = [];
    private bool m_looked;

    /// Whether what `write` serializes differs from the last look, remembering it. The first look
    /// returns true.
    public bool Take(Action<ISerializer> write)
    {
        ArgumentNullException.ThrowIfNull(write);

        MemoryStream buffer = new MemoryStream();
        BinarySerializer ar = new BinarySerializer(buffer, SerializeMode.Write);
        write(ar);

        ReadOnlySpan<byte> now = buffer.Bytes;
        bool same = m_looked && (now.Length == m_seen.Count);
        for (int i = 0; same && (i < now.Length); i++)
        {
            same = now[i] == m_seen[i];
        }

        if (same)
        {
            return false;
        }

        m_seen.Clear();
        m_seen.AddRange(now);
        m_looked = true;
        return true;
    }
}
