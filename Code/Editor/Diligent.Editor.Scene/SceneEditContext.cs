using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Editor.Scene;

/// Every edit the scene editor makes to a scene, as undoable commands over a command stack.
///
/// The scene and the stack are BORROWED: the page owns both and this outlives neither. The entity
/// selection lives here because commands touch it: a destroy deselects the doomed subtree, and a
/// create selects what it made.
///
/// Entities are named by Guid rather than by handle throughout. A handle dies with its entity and a
/// redo recreates the entity under the SAME Guid, so the Guid is the identity that survives an undo
/// cycle; every command re-resolves it on each Execute and Undo.
///
/// WHERE THE BEEF HAD THREE FILES, an `extension SceneEditContext` each for the clipboard and the
/// prefab verbs: C# has no extension of a type from another file but a partial class, and these are
/// all one class's own methods, so they are here together.
public sealed class SceneEditContext
{
    private readonly Diligent.Scenes.Scene m_scene;
    private readonly EditorCommandStack m_commands;
    private readonly Selection<Guid> m_selection = new Selection<Guid>();
    private ResourceManager? m_resources;

    /// Reaches the payloads of the prefabs a spawned one nests; optional.
    private ScenePrefabs.PayloadResolver? m_prefabResolver;

    public SceneEditContext(Diligent.Scenes.Scene scene, EditorCommandStack commands)
    {
        m_scene = scene;
        m_commands = commands;
    }

    /// The page's persistence of a profile edit: an asset edit for the save flow.
    public System.Action<Type, Guid>? OnSettingsProfileEdited { get; set; }

    public Diligent.Scenes.Scene Scene => m_scene;

    public EditorCommandStack Commands => m_commands;

    public Selection<Guid> EntitySelection => m_selection;

    public ScenePrefabs.PayloadResolver? PrefabResolver => m_prefabResolver;

    /// Runs `change` as one undoable step over snapshots of the whole scene (SnapshotCommand): Undo
    /// puts the scene back as it was before, Redo as it was after, guids kept. `change` is called
    /// now, during this call, and not kept; `undone` and `redone` run after a restore, to put back
    /// what lives outside the scene. False, with nothing pushed, when `change` did nothing.
    public bool RunSnapshotCommand(string typeId, Func<bool> change, System.Action? undone = null,
        System.Action? redone = null) =>
        m_commands.Execute(new SnapshotCommand(this, typeId, change, undone, redone));

    /// The selection's roots, into `outRoots`: each selected entity that is alive and has no
    /// selected ancestor (moving, deleting or copying an ancestor takes it along), the primary
    /// first.
    public void SelectionRoots(List<Guid> outRoots)
    {
        ArgumentNullException.ThrowIfNull(outRoots);

        foreach (Guid id in m_selection.Items)
        {
            EntityHandle e = Resolve(id);
            if (!e.IsAssigned)
            {
                continue;
            }

            bool underSelected = false;
            for (EntityHandle up = m_scene.GetParent(e); up.IsAssigned && !underSelected;
                up = m_scene.GetParent(up))
            {
                underSelected = m_selection.Contains(m_scene.GetEntityId(up));
            }

            if (!underSelected)
            {
                outRoots.Add(id);
            }
        }
    }

    /// Duplicates every selection root, as one undo step; the copies become the selection.
    public void DuplicateSelection()
    {
        List<Guid> roots = [];
        SelectionRoots(roots);
        if (roots.Count == 0)
        {
            return;
        }

        List<Guid> copies = [];
        m_commands.BeginGroup("entity.duplicate");
        foreach (Guid root in roots)
        {
            Guid copy = DuplicateEntity(root);
            if (copy != Guid.Empty)
            {
                copies.Add(copy);
            }
        }

        m_commands.EndGroup();
        m_commands.LockGroup();
        m_selection.Set([.. copies]);
    }

    /// Destroys every selection root and its subtree, as one undo step.
    public void DestroySelection()
    {
        List<Guid> roots = [];
        SelectionRoots(roots);
        if (roots.Count == 0)
        {
            return;
        }

        m_commands.BeginGroup("entity.delete");
        foreach (Guid root in roots)
        {
            DestroyEntity(root);
        }

        m_commands.EndGroup();
        m_commands.LockGroup();
    }

    /// The manager a restored reference rebinds through. Borrowed; null leaves restored references
    /// unbound until the next load.
    public void SetResources(ResourceManager? resources) => m_resources = resources;

    /// Re-binds every reference in the scene, so a pasted or undo-restored component renders this
    /// frame rather than after the next load.
    public void ResolveRestoredResources()
    {
        if (m_resources != null)
        {
            SceneResolve.ResolveSceneResources(m_scene, m_resources);
        }
    }

    public void SetPrefabResolver(ScenePrefabs.PayloadResolver? resolver) =>
        m_prefabResolver = resolver;

    public EntityHandle Resolve(Guid id) => m_scene.FindEntity(id);

    // ---- entity verbs ----

    /// Creates an entity under `parent` (nil for a root), selects it and answers its Guid; nil when
    /// the parent is gone.
    public Guid CreateEntity(string name, Guid parent = default)
    {
        CreateEntityCommand command = new CreateEntityCommand(this, name, parent);

        // A create never merges, so the command is on the stack and readable after Execute.
        if (!m_commands.Execute(command))
        {
            return Guid.Empty;
        }

        Guid created = command.CreatedId;
        m_selection.Set(created);
        return created;
    }

    /// Destroys the whole subtree, deselecting it first. A missing entity is a no-op.
    public void DestroyEntity(Guid entity)
    {
        EntityHandle root = Resolve(entity);
        if (!root.IsAssigned)
        {
            return;
        }

        m_selection.Remove(entity);
        CollectSubtree(root, e => m_selection.Remove(m_scene.GetEntityId(e)));
        _ = m_commands.Execute(new DestroyEntityCommand(this, entity));
    }

    /// Renames; consecutive renames of one entity merge into a single undo step.
    public void RenameEntity(Guid entity, string newName) =>
        _ = m_commands.Execute(new RenameEntityCommand(this, entity, newName));

    /// Reparents, keeping the world transform. A cycle, a missing parent or a no-op is refused and
    /// leaves the stack untouched.
    public void ReparentEntity(Guid entity, Guid newParent) =>
        _ = m_commands.Execute(new ReparentEntityCommand(this, entity, newParent));

    /// Moves `entity` immediately before `sibling`, or to the end of the root list when the sibling
    /// is nil. An unchanged position is dropped.
    public void MoveEntityBefore(Guid entity, Guid sibling) =>
        _ = m_commands.Execute(new MoveEntityCommand(this, entity, sibling));

    public void SetEntityActive(Guid entity, bool active) =>
        _ = m_commands.Execute(new SetActiveCommand(this, entity, active));

    /// Sets the local transform; consecutive sets on one entity merge, so a gizmo drag is one undo
    /// step.
    public void SetLocalTransform(Guid entity, Transform transform) =>
        _ = m_commands.Execute(new SetTransformCommand(this, entity, transform));

    // ---- component verbs ----

    /// Sets a reflected field of a component, by the field's own boxed value. Consecutive sets of
    /// one field merge.
    public void SetComponentProperty(Guid entity, Type componentType, string property,
        object? value) =>
        _ = m_commands.Execute(new SetComponentPropertyCommand(this, entity, componentType,
            property, value));

    /// Points a component's Ref&lt;T&gt; field at another resource and rebinds it. THE BEEF NAMED T
    /// here (`SetComponentResourceRef&lt;T&gt;`); the port's reference shape needs no T, so the
    /// verb is one method and keeps the page's own undo name.
    public void SetComponentResourceRef(Guid entity, Type componentType, string property,
        Guid value, ResourceManager? resources) =>
        _ = m_commands.Execute(new SetReferenceCommand(this, entity, componentType, property,
            value, resources, "set_resource_ref"));

    /// The same for a reference-shaped field known only by its type (an agent's component_set).
    /// `resources` is nullable; the reference then binds on the next resolve.
    public void SetComponentReference(Guid entity, Type componentType, string property, Guid value,
        ResourceManager? resources) =>
        _ = m_commands.Execute(new SetReferenceCommand(this, entity, componentType, property,
            value, resources));

    /// Sets a component's string field; refused when the field holds no string.
    public void SetComponentString(Guid entity, Type componentType, string property, string text) =>
        _ = m_commands.Execute(new SetComponentStringCommand(this, entity, componentType, property,
            text));

    /// Points a component's EntityRef field at another entity.
    public void SetComponentEntityRef(Guid entity, Type componentType, string property,
        Guid target) =>
        _ = m_commands.Execute(new SetEntityRefCommand(this, entity, componentType, property,
            target));

    /// Adds a default component; dropped when the entity already has one.
    public void AddComponent(Guid entity, Type componentType) =>
        _ = m_commands.Execute(new AddComponentCommand(this, entity, componentType));

    /// Removes a component, remembering it in full so undo brings it back as it was.
    public void RemoveComponent(Guid entity, Type componentType) =>
        _ = m_commands.Execute(new RemoveComponentCommand(this, entity, componentType));

    public ComponentManagerBase? FindManager(Type componentType) =>
        m_scene.FindManagerByComponentType(componentType);

    // ---- scene settings verbs ----

    /// Sets a reflected field of a system's settings block. Merges like a scrub.
    public void SetSceneSettingProperty(Type settingsType, string property, object? value) =>
        _ = m_commands.Execute(new SetSceneSettingCommand(this, settingsType, property, value));

    public void SetSceneSettingResourceRef(Type settingsType, string property, Guid value,
        ResourceManager? resources) =>
        _ = m_commands.Execute(new SetSceneSettingRefCommand(this, settingsType, property, value,
            resources));

    /// Replaces a whole settings block from its serialized form, as one undo step. TAKES
    /// `newBlob`. What a settings editor that rebuilt the block wholesale applies.
    public bool ApplySceneSettingsBlock(Type settingsType, List<byte> newBlob) =>
        m_commands.Execute(new SetSceneSettingsBlockCommand(this, settingsType, newBlob));

    public SceneSystem? FindSystemBySettingsType(Type settingsType)
    {
        foreach (SceneSystem system in m_scene.Systems)
        {
            if ((system.SettingsType != null) && (system.SettingsType == settingsType))
            {
                return system;
            }
        }

        return null;
    }

    // ---- a settings block whose source is a profile ----
    // Its values in effect are the profile's, so an edit of a value field lands there, where every
    // scene sharing the profile sees it, and the page persists it to the profile's asset. The
    // block's own fields ([SceneOnly]: the source, the profile reference) stay the scene's.

    /// The profile an edit of `property` lands in: nil when it lands in the scene's block.
    [RequiresUnreferencedCode("Reads a settings field's attributes by reflection.")]
    public Guid SettingsEditProfile(Type settingsType, string property)
    {
        SceneSystem? system = FindSystemBySettingsType(settingsType);
        if ((system == null) || (system.SettingsProfileType == null))
        {
            return Guid.Empty;
        }

        FieldInfo? field = ComponentFieldAccess.FindField(settingsType, property);
        if (field == null)
        {
            return Guid.Empty;
        }

        return (field.GetCustomAttribute<SceneOnlyAttribute>() != null)
            ? Guid.Empty
            : system.SettingsProfile;
    }

    /// The values an edit for `profile` (from SettingsEditProfile) writes: the scene's block for
    /// nil, the profile's values while the block still uses it, else null. An undo after the source
    /// moved on reaches the profile again once that move is undone first.
    public object? SettingsEditTarget(Type settingsType, Guid profile)
    {
        SceneSystem? system = FindSystemBySettingsType(settingsType);
        if (system == null)
        {
            return null;
        }

        if (profile == Guid.Empty)
        {
            return system.Settings;
        }

        return (system.SettingsProfile == profile) ? system.EffectiveSettings : null;
    }

    /// The values a row shows and edits now: the scene's block for a [SceneOnly] field, the values
    /// in effect for the rest.
    public object? SettingsValues(Type settingsType, bool sceneOnly)
    {
        SceneSystem? system = FindSystemBySettingsType(settingsType);
        if (system == null)
        {
            return null;
        }

        return sceneOnly ? system.Settings : system.EffectiveSettings;
    }

    /// What the settings commands call after they write a profile's values; nil does nothing.
    public void NoteSettingsProfileEdited(Type settingsType, Guid profile)
    {
        if (profile != Guid.Empty)
        {
            OnSettingsProfileEdited?.Invoke(settingsType, profile);
        }
    }

    /// One undoable mutation of a settings block, whatever it touches (its source, a copy of a
    /// profile's values into it): the live block mutated, captured, restored, then applied through
    /// the block command, which keeps the block before. False when there is none.
    public bool MutateSceneSettings(Type settingsType, System.Action<SceneSystem> mutate)
    {
        ArgumentNullException.ThrowIfNull(mutate);

        SceneSystem? system = FindSystemBySettingsType(settingsType);
        if (system == null)
        {
            return false;
        }

        List<byte> before = [];
        SceneSettingsBlock.Capture(system, before);
        mutate(system);

        List<byte> after = [];
        SceneSettingsBlock.Capture(system, after);
        _ = SceneSettingsBlock.Apply(system, before);
        return ApplySceneSettingsBlock(settingsType, after);
    }

    // ---- hierarchy queries ----

    /// Whether `possibleAncestor` is `entity` itself or somewhere above it.
    public bool IsSelfOrAncestor(Guid entity, Guid possibleAncestor)
    {
        EntityHandle ancestor = Resolve(possibleAncestor);
        if (!ancestor.IsAssigned)
        {
            return false;
        }

        for (EntityHandle e = Resolve(entity); e.IsAssigned; e = m_scene.GetParent(e))
        {
            if (e == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    /// Visits `root` and every descendant, parents before children.
    public void CollectSubtree(EntityHandle root, System.Action<EntityHandle> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);

        if (!root.IsAssigned)
        {
            return;
        }

        fn(root);
        for (EntityHandle c = m_scene.GetFirstChild(root); c.IsAssigned;
            c = m_scene.GetNextSibling(c))
        {
            CollectSubtree(c, fn);
        }
    }

    // ---- the clipboard verbs ----
    // Entities and components as byte blobs that survive a trip through another scene, and the
    // duplicate that is a copy-paste onto the same parent.

    /// A subtree as clipboard bytes; empty when the entity is gone.
    public void CopyEntity(Guid entity, List<byte> outBlob)
    {
        ArgumentNullException.ThrowIfNull(outBlob);

        outBlob.Clear();
        EntityHandle root = Resolve(entity);
        if (!root.IsAssigned)
        {
            return;
        }

        List<SubtreeRecord> records = [];
        SubtreeRecords.Capture(m_scene, root, records, true);
        SubtreeRecords.Write(records, outBlob);
    }

    /// Pastes a copied subtree under `parent` (nil for a root) with fresh guids, selecting and
    /// answering the new root; nil for a malformed blob.
    public Guid PasteEntities(ReadOnlySpan<byte> blob, Guid parent = default)
    {
        List<SubtreeRecord> records = [];
        SubtreeRecords.Parse(blob, records);
        return (records.Count == 0) ? Guid.Empty : RunPasteCommand(records, parent);
    }

    /// A copy pasted beside the original, named apart from it, as one undo step.
    public Guid DuplicateEntity(Guid entity)
    {
        EntityHandle root = Resolve(entity);
        if (!root.IsAssigned)
        {
            return Guid.Empty;
        }

        List<SubtreeRecord> records = [];
        SubtreeRecords.Capture(m_scene, root, records, true);
        if (records.Count == 0)
        {
            return Guid.Empty;
        }

        EntityHandle parentHandle = m_scene.GetParent(root);
        Guid parent = m_scene.GetEntityId(parentHandle);
        records[0].Name = UniqueSiblingName(records[0].Name, parentHandle);
        return RunPasteCommand(records, parent);
    }

    /// "Name (2)", "Name (3)", ... whichever is first free among `parent`'s children. A base that
    /// already carries a " (n)" suffix has it stripped first, so a copy of a copy is "Name (3)"
    /// rather than "Name (2) (2)".
    public string UniqueSiblingName(string baseName, EntityHandle parent)
    {
        ArgumentNullException.ThrowIfNull(baseName);

        string stem = baseName;
        if ((stem.Length != 0) && (stem[^1] == ')'))
        {
            int open = stem.Length;
            for (int i = stem.Length; i > 0; i--)
            {
                if (stem[i - 1] == '(')
                {
                    open = i - 1;
                    break;
                }
            }

            if ((open >= 2) && (stem[open - 1] == ' '))
            {
                stem = stem[..(open - 1)];
            }
        }

        for (uint counter = 2; ; counter++)
        {
            string name = string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{stem} ({counter})");
            bool taken = false;
            m_scene.ForEachEntity(e =>
            {
                if ((m_scene.GetParent(e) == parent) && (m_scene.GetEntityName(e) == name))
                {
                    taken = true;
                }
            });

            if (!taken)
            {
                return name;
            }
        }
    }

    /// A component as clipboard bytes: its manager's id, then the component. Empty for an entity
    /// without one, or a manager that does not serialize.
    public void CopyComponent(Guid entity, Type componentType, List<byte> outBlob)
    {
        ArgumentNullException.ThrowIfNull(outBlob);

        outBlob.Clear();
        EntityHandle e = Resolve(entity);
        ComponentManagerBase? manager = FindManager(componentType);
        if (!e.IsAssigned || (manager == null) || !manager.IsSerializable
            || !manager.HasComponent(e))
        {
            return;
        }

        MemoryStream buffer = new MemoryStream();
        BinarySerializer ar = new BinarySerializer(buffer, SerializeMode.Write);
        string typeId = manager.SerializationTypeId;
        Serialize(ar, "type", ref typeId);
        manager.WriteComponent(ar, e);
        if (ar.IsPayloadOk)
        {
            outBlob.AddRange(buffer.Bytes);
        }
    }

    /// The manager id a component blob was copied from, which is what a paste menu greys out
    /// against; empty for a malformed blob.
    public static string PeekComponentTypeId(ReadOnlySpan<byte> blob)
    {
        MemoryStream buffer = new MemoryStream();
        _ = buffer.Write(blob);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        BinarySerializer ar = new BinarySerializer(buffer, SerializeMode.Read);
        string typeId = string.Empty;
        Serialize(ar, "type", ref typeId);
        return ar.IsPayloadOk ? typeId : string.Empty;
    }

    /// Pastes a component blob onto an entity, adding or overwriting; false when the blob names a
    /// manager this scene lacks.
    public bool PasteComponent(Guid entity, ReadOnlySpan<byte> blob, string mergeKey = "") =>
        m_commands.Execute(new PasteComponentCommand(this, entity, blob, mergeKey));

    // ---- the prefab verbs ----
    // Placing an instance, swapping an entity for one, and putting a member's component back to
    // what the template gave it.

    /// Spawns an instance of `prefabId` from `payload` under `parent`, at `rootTransform` when
    /// given, in the slot before `placeBefore` when given. Selects and answers the root; nil when
    /// the payload would not spawn. TAKES `payload`.
    public Guid SpawnPrefabInstance(Guid prefabId, List<byte> payload, Guid parent = default,
        Transform? rootTransform = null, Guid placeBefore = default)
    {
        SpawnPrefabCommand command = new SpawnPrefabCommand(this, prefabId, payload, parent,
            rootTransform, placeBefore);
        if (!m_commands.Execute(command))
        {
            return Guid.Empty;
        }

        Guid created = command.RootGuid;
        m_selection.Set(created);
        return created;
    }

    /// Swaps `entity` for an instance in its place: same parent, same slot, same placement. ONE
    /// undo step. TAKES `payload`.
    public Guid ReplaceWithPrefabInstance(Guid entity, Guid prefabId, List<byte> payload)
    {
        EntityHandle live = Resolve(entity);
        if (!live.IsAssigned)
        {
            return Guid.Empty;
        }

        EntityHandle parentHandle = m_scene.GetParent(live);
        Guid parent = parentHandle.IsAssigned ? m_scene.GetEntityId(parentHandle) : Guid.Empty;
        Transform placement = m_scene.GetLocalTransform(live);

        m_commands.BeginGroup("prefab_replace");
        Guid root = SpawnPrefabInstance(prefabId, payload, parent, placement, entity);
        if (root != Guid.Empty)
        {
            DestroyEntity(entity);
        }

        m_commands.EndGroup();
        if (root != Guid.Empty)
        {
            m_selection.Set(root);
        }

        return root;
    }

    /// Puts a member's component back to the template's baseline, or removes it when the template
    /// never gave the member one. False for an entity that is not a member.
    public bool RevertComponentToBaseline(Guid entity, Type componentType)
    {
        if (!PrefabOverrides.FindMember(m_scene, entity, out PrefabMemberInfo member))
        {
            return false;
        }

        ComponentManagerBase? manager = FindManager(componentType);
        if (manager == null)
        {
            return false;
        }

        Guid sourceId = member.State!.SourceIds[member.MemberIndex];
        PrefabComponentBaseline? baseline = PrefabOverrides.FindBaseline(member.State, sourceId,
            manager.SerializationTypeId);
        if (baseline == null)
        {
            EntityHandle live = Resolve(entity);
            if (live.IsAssigned && manager.HasComponent(live))
            {
                RemoveComponent(entity, componentType);
            }

            return true;
        }

        // The baseline is the component's bytes; a paste blob is the manager id then those.
        MemoryStream buffer = new MemoryStream();
        BinarySerializer ar = new BinarySerializer(buffer, SerializeMode.Write);
        string typeId = manager.SerializationTypeId;
        Serialize(ar, "type", ref typeId);
        if (!ar.IsPayloadOk)
        {
            return false;
        }

        _ = buffer.Write([.. baseline.Blob]);
        return PasteComponent(entity, buffer.Bytes);
    }

    /// TAKES `records`.
    private Guid RunPasteCommand(List<SubtreeRecord> records, Guid parent)
    {
        PasteEntitiesCommand command = new PasteEntitiesCommand(this, records, parent);
        if (!m_commands.Execute(command))
        {
            return Guid.Empty;
        }

        Guid created = command.RootGuid;
        m_selection.Set(created);
        return created;
    }
}
