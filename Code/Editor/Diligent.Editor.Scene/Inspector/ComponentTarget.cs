using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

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
