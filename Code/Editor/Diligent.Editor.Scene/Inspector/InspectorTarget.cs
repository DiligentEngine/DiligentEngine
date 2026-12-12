using System;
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
