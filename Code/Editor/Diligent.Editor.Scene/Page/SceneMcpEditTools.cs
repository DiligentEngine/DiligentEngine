using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Editor.Mcp;
using Diligent.Engine.Behavior;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// The scene editor's live EDITING tools: what an agent builds a level with on an open scene or
/// prefab page, each call one undo step through the page's command stack, the page dirty after and
/// nothing saved (as component_set). entity_create, entity_update, entity_delete, component_add,
/// component_remove, prefab_spawn, behavior_add and behavior_set. An entity is named by guid, by
/// name, or by slash path; every result carries the entity as entity_inspect shows it. Refused
/// while the page simulates, since Simulate's stop would discard the edit.
public static class SceneMcpEditTools
{
    /// How many tools Register registers; SceneMcpTools counts them in its own tripwire.
    public const int EditToolCount = 8;

    private const string PageArgument =
        "the scene or prefab page's asset guid (default: the active page)";

    private const string EntityArgument = "the entity: its guid, its name, or a slash path";

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A scene's components are read and written by reflection; the editor is not trimmed.")]
    public static void Register(McpServer server, EditorContext context)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(context);

        SchemaBuilder create = new SchemaBuilder();
        _ = create.Str("page", PageArgument);
        _ = create.Str("name", "the new entity's name", true);
        _ = create.Str("parent", "the entity to create it under (default: a scene root)");
        TransformArgs(create);
        server.RegisterTool("entity_create",
            "Create an empty entity on a scene page, under `parent` or at the root, placed by "
            + "`position`, `rotation` ([x, y, z, w]) or `yawDegrees`, and `scale`: one undo step. "
            + "Add components with component_add and behaviours with behavior_add; place a prefab "
            + "with prefab_spawn instead. Returns the entity as entity_inspect shows it.",
            create.Build(), ToolAnnotations.Creates,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Create(context, arguments, outResult, out outError)));

        SchemaBuilder update = new SchemaBuilder();
        _ = update.Str("page", PageArgument);
        _ = update.Str("entity", EntityArgument, true);
        _ = update.Str("name", "a new name");
        _ = update.Str("parent",
            "a new parent (\"\" moves it to the root); its local transform is kept");
        _ = update.Boolean("active", "switch it on or off");
        TransformArgs(update);
        server.RegisterTool("entity_update",
            "Change an entity on a scene page: its name, parent, active flag and local transform "
            + "(`position`, `rotation` [x, y, z, w] or `yawDegrees`, `scale`; what is given, the "
            + "rest kept). All of it one undo step. Returns the entity as entity_inspect shows it.",
            update.Build(), ToolAnnotations.Adjusts,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Update(context, arguments, outResult, out outError)));

        SchemaBuilder delete = new SchemaBuilder();
        _ = delete.Str("page", PageArgument);
        _ = delete.Str("entity", EntityArgument, true);
        server.RegisterTool("entity_delete",
            "Delete an entity and everything under it from a scene page: one undo step. Returns "
            + "the deleted entity's guid.",
            delete.Build(), ToolAnnotations.Overwrites,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Delete(context, arguments, outResult, out outError)));

        SchemaBuilder add = new SchemaBuilder();
        _ = add.Str("page", PageArgument);
        _ = add.Str("entity", EntityArgument, true);
        _ = add.Str("component",
            "the component's wire name (\"physics.RigidBody\", \"light\"; component_schema lists "
            + "them) or type name", true);
        server.RegisterTool("component_add",
            "Add a component, at its defaults, to an entity on a scene page: one undo step; "
            + "component_set then writes its fields. Refused when the entity already has one. "
            + "Returns the entity as entity_inspect shows it.",
            add.Build(), ToolAnnotations.Creates,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(AddComponent(context, arguments, outResult, out outError)));

        SchemaBuilder remove = new SchemaBuilder();
        _ = remove.Str("page", PageArgument);
        _ = remove.Str("entity", EntityArgument, true);
        _ = remove.Str("component", "the component, as entity_inspect names it", true);
        server.RegisterTool("component_remove",
            "Remove a component from an entity on a scene page: one undo step. Returns the entity "
            + "as entity_inspect shows it.",
            remove.Build(), ToolAnnotations.Overwrites,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(RemoveComponent(context, arguments, outResult, out outError)));

        SchemaBuilder spawn = new SchemaBuilder();
        _ = spawn.Str("page", PageArgument);
        _ = spawn.Str("prefab",
            "the prefab's guid (asset_list: type PrefabDocument; an imported model's is the "
            + "`Prefab` beside its manifest)", true);
        _ = spawn.Str("parent", "the entity to place it under (default: a scene root)");
        TransformArgs(spawn);
        server.RegisterTool("prefab_spawn",
            "Place an instance of a prefab on a scene page, under `parent` or at the root, its "
            + "root at `position`, `rotation` ([x, y, z, w]) or `yawDegrees`, and `scale`: one "
            + "undo step, the instance linked to its prefab as the editor's own spawn links it. "
            + "Returns the instance's root as entity_inspect shows it.",
            spawn.Build(), ToolAnnotations.Creates,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(SpawnPrefab(context, arguments, outResult, out outError)));

        SchemaBuilder behaviorAdd = new SchemaBuilder();
        _ = behaviorAdd.Str("page", PageArgument);
        _ = behaviorAdd.Str("entity", EntityArgument, true);
        _ = behaviorAdd.Str("class",
            "the behaviour's class asset guid (asset_list: type BehaviorClassAsset), an entity "
            + "behaviour; it must be cooked", true);
        PropertiesArg(behaviorAdd);
        server.RegisterTool("behavior_add",
            "Attach a behaviour (an entity behaviour class) to an entity on a scene page, adding "
            + "its Behavior component when it has none, with `properties` set over the class's "
            + "defaults: one undo step. The class must be cooked (asset_cook): its properties and "
            + "their types come from the cooked class, an enum's value by its enumerator. Returns "
            + "the entity as entity_inspect shows it and the behaviour's index.",
            behaviorAdd.Build(), ToolAnnotations.Creates,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(AddBehavior(context, arguments, outResult, out outError)));

        SchemaBuilder behaviorSet = new SchemaBuilder();
        _ = behaviorSet.Str("page", PageArgument);
        _ = behaviorSet.Str("entity", EntityArgument, true);
        _ = behaviorSet.Integer("index",
            "which of the entity's behaviours (default 0, the first)");
        PropertiesArg(behaviorSet);
        _ = behaviorSet.Boolean("enabled", "switch the behaviour on or off");
        server.RegisterTool("behavior_set",
            "Set properties of a behaviour on an entity of a scene page (its `index`, default the "
            + "first), and its enabled flag: one undo step. `properties` as behavior_add takes "
            + "them. Returns the entity as entity_inspect shows it.",
            behaviorSet.Build(), ToolAnnotations.Adjusts,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(SetBehavior(context, arguments, outResult, out outError)));
    }

    private static void TransformArgs(SchemaBuilder schema)
    {
        _ = schema.Arr("position", "number", "the local position [x, y, z]");
        _ = schema.Arr("rotation", "number",
            "the local rotation as a quaternion [x, y, z, w]");
        _ = schema.Number("yawDegrees",
            "or the local rotation as a turn about +Y, in degrees");
        _ = schema.Arr("scale", "number", "the local scale [x, y, z]");
    }

    private static void PropertiesArg(SchemaBuilder schema) =>
        _ = schema.Map("properties",
            "the behaviour's properties by name: a number for a float or int, true/false, a "
            + "string, [x, y, z] for a vector, [r, g, b, a] for a four-vector, an entity (guid, "
            + "name or path) or null for an entity reference, an asset guid or null for an asset "
            + "reference");

    // ---- the tools ----

    [RequiresUnreferencedCode("A scene's components are read and written by reflection.")]
    private static bool Create(EditorContext context, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        SceneEditContext? edit = EditablePage(context, arguments, out EditorPage? page,
            out outError);
        if (edit == null)
        {
            return false;
        }

        if (!OptionalEntity(edit, arguments, "parent", out Guid parent, out outError))
        {
            return false;
        }

        if (!ReadTransform(arguments, new Transform(), out Transform transform,
            out bool hasTransform, out outError))
        {
            return false;
        }

        string name = McpTools.ArgString(arguments, "name");
        BeginStep(edit);

        Guid id = edit.CreateEntity(name, parent);
        if ((id != Guid.Empty) && hasTransform)
        {
            edit.SetLocalTransform(id, transform);
        }

        EndStep(edit);
        if (id == Guid.Empty)
        {
            outError = "the entity was not created (a parent that is gone?)";
            return false;
        }

        return Answer(context, page!, edit, id, outResult);
    }

    [RequiresUnreferencedCode("A scene's components are read and written by reflection.")]
    private static bool Update(EditorContext context, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        SceneEditContext? edit = EditablePage(context, arguments, out EditorPage? page,
            out outError);
        if (edit == null)
        {
            return false;
        }

        if (!RequiredEntity(edit, arguments, "entity", out Guid id, out outError))
        {
            return false;
        }

        EntityHandle handle = edit.Resolve(id);
        Guid parent = Guid.Empty;
        JsonValue? parentArg = arguments.Get("parent");
        bool moving = parentArg != null;
        if (moving && (parentArg!.AsString().Length > 0))
        {
            if (!OptionalEntity(edit, arguments, "parent", out parent, out outError))
            {
                return false;
            }

            if ((parent == id) || edit.IsSelfOrAncestor(parent, id))
            {
                outError = "an entity cannot move under itself or its own descendant";
                return false;
            }
        }

        if (!ReadTransform(arguments, edit.Scene.GetLocalTransform(handle),
            out Transform transform, out bool hasTransform, out outError))
        {
            return false;
        }

        BeginStep(edit);

        JsonValue? nameArg = arguments.Get("name");
        if (nameArg != null)
        {
            edit.RenameEntity(id, nameArg.AsString());
        }

        if (moving)
        {
            edit.ReparentEntity(id, parent);
        }

        JsonValue? active = arguments.Get("active");
        if (active != null)
        {
            edit.SetEntityActive(id, active.AsBool());
        }

        if (hasTransform)
        {
            edit.SetLocalTransform(id, transform);
        }

        EndStep(edit);
        return Answer(context, page!, edit, id, outResult);
    }

    [RequiresUnreferencedCode("A scene's components are read and written by reflection.")]
    private static bool Delete(EditorContext context, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        SceneEditContext? edit = EditablePage(context, arguments, out EditorPage? page,
            out outError);
        if (edit == null)
        {
            return false;
        }

        if (!RequiredEntity(edit, arguments, "entity", out Guid id, out outError))
        {
            return false;
        }

        BeginStep(edit);
        edit.DestroyEntity(id);
        EndStep(edit);
        outResult.Set("page", SceneMcpTools.PageJson(page!));
        outResult.Set("deleted", FieldJson.GuidJson(id));
        return true;
    }

    [RequiresUnreferencedCode("A scene's components are read and written by reflection.")]
    private static bool AddComponent(EditorContext context, JsonValue arguments,
        JsonValue outResult, out string outError)
    {
        SceneEditContext? edit = EditablePage(context, arguments, out EditorPage? page,
            out outError);
        if (edit == null)
        {
            return false;
        }

        if (!RequiredEntity(edit, arguments, "entity", out Guid id, out outError))
        {
            return false;
        }

        string name = McpTools.ArgString(arguments, "component");
        ComponentManagerBase? manager = ManagerByName(edit.Scene, name);
        if (manager?.ComponentType == null)
        {
            outError = $"no component '{name}' in this build (component_schema lists them by "
                + "wire name)";
            return false;
        }

        if (manager.HasComponent(edit.Resolve(id)))
        {
            outError = $"'{edit.Scene.GetEntityName(edit.Resolve(id))}' already has a {name}";
            return false;
        }

        BeginStep(edit);
        edit.AddComponent(id, manager.ComponentType);
        EndStep(edit);
        return Answer(context, page!, edit, id, outResult);
    }

    [RequiresUnreferencedCode("A scene's components are read and written by reflection.")]
    private static bool RemoveComponent(EditorContext context, JsonValue arguments,
        JsonValue outResult, out string outError)
    {
        SceneEditContext? edit = EditablePage(context, arguments, out EditorPage? page,
            out outError);
        if (edit == null)
        {
            return false;
        }

        if (!RequiredEntity(edit, arguments, "entity", out Guid id, out outError))
        {
            return false;
        }

        string name = McpTools.ArgString(arguments, "component");
        ComponentManagerBase? manager = SceneMcpTools.FindComponentManager(edit.Scene,
            edit.Resolve(id), name);
        if (manager?.ComponentType == null)
        {
            outError = $"'{edit.Scene.GetEntityName(edit.Resolve(id))}' has no component "
                + $"'{name}' (entity_inspect lists its components)";
            return false;
        }

        BeginStep(edit);
        edit.RemoveComponent(id, manager.ComponentType);
        EndStep(edit);
        return Answer(context, page!, edit, id, outResult);
    }

    [RequiresUnreferencedCode("A scene's components are read and written by reflection.")]
    private static bool SpawnPrefab(EditorContext context, JsonValue arguments,
        JsonValue outResult, out string outError)
    {
        SceneEditContext? edit = EditablePage(context, arguments, out EditorPage? page,
            out outError);
        if (edit == null)
        {
            return false;
        }

        if (!McpGuid(arguments, "prefab", out Guid prefab, out outError))
        {
            return false;
        }

        if (prefab == page!.InstanceId)
        {
            outError = "a prefab cannot contain an instance of itself";
            return false;
        }

        if (!OptionalEntity(edit, arguments, "parent", out Guid parent, out outError))
        {
            return false;
        }

        if (!ReadTransform(arguments, new Transform(), out Transform transform,
            out bool hasTransform, out outError))
        {
            return false;
        }

        Diligent.Core.IO.IStream? payload = edit.PrefabResolver?.Invoke(prefab);
        if (payload == null)
        {
            outError = $"no prefab {prefab} with content in the project (asset_list: type "
                + "PrefabDocument; a new prefab has content once written)";
            return false;
        }

        List<byte> bytes = [];
        PrefabFlows.ReadAll(payload, bytes);
        (payload as IDisposable)?.Dispose();

        BeginStep(edit);
        Guid root = edit.SpawnPrefabInstance(prefab, bytes, parent,
            hasTransform ? transform : null);
        EndStep(edit);
        if (root == Guid.Empty)
        {
            outError = $"prefab {prefab} did not spawn (log_read, category Prefab, says why)";
            return false;
        }

        return Answer(context, page, edit, root, outResult);
    }

    [RequiresUnreferencedCode("A scene's components are read and written by reflection.")]
    private static bool AddBehavior(EditorContext context, JsonValue arguments,
        JsonValue outResult, out string outError)
    {
        SceneEditContext? edit = EditablePage(context, arguments, out EditorPage? page,
            out outError);
        if (edit == null)
        {
            return false;
        }

        if (!RequiredEntity(edit, arguments, "entity", out Guid id, out outError))
        {
            return false;
        }

        if (!McpGuid(arguments, "class", out Guid behaviorClass, out outError))
        {
            return false;
        }

        BehaviorClass? cooked = CookedClass(context, behaviorClass, out outError);
        if (cooked == null)
        {
            return false;
        }

        // Every property checked before anything changes.
        List<(ulong Hash, BehaviorValue Value)> values = [];
        if (!ReadProperties(edit, cooked, arguments.Get("properties"), values, out outError))
        {
            return false;
        }

        EntityHandle handle = edit.Resolve(id);
        ComponentManagerBase? behaviors = edit.FindManager(typeof(BehaviorComponent));
        if (behaviors == null)
        {
            outError = "this scene has no behavior components";
            return false;
        }

        BeginStep(edit);
        if (!behaviors.HasComponent(handle))
        {
            edit.AddComponent(id, typeof(BehaviorComponent));
        }

        int index = -1;
        ComponentTarget target = new ComponentTarget(edit, id, typeof(BehaviorComponent));
        target.Mutate(instance =>
        {
            if (((BehaviorComponent)instance).Behaviors is not List<AttachedBehavior> list)
            {
                return;
            }

            AttachedBehavior behavior = new AttachedBehavior
            {
                BehaviorClass = new Ref<BehaviorClass>(behaviorClass),
            };

            foreach ((ulong Hash, BehaviorValue Value) v in values)
            {
                behavior.SetOverride(v.Hash, v.Value);
            }

            list.Add(behavior);
            index = list.Count - 1;
        }, string.Empty);

        EndStep(edit);
        if (index < 0)
        {
            outError = "the behaviour was not added (the Behavior component would not take it)";
            return false;
        }

        _ = Answer(context, page!, edit, id, outResult);
        outResult.Set("index", JsonValue.MakeNumber(index));
        return true;
    }

    [RequiresUnreferencedCode("A scene's components are read and written by reflection.")]
    private static bool SetBehavior(EditorContext context, JsonValue arguments,
        JsonValue outResult, out string outError)
    {
        SceneEditContext? edit = EditablePage(context, arguments, out EditorPage? page,
            out outError);
        if (edit == null)
        {
            return false;
        }

        if (!RequiredEntity(edit, arguments, "entity", out Guid id, out outError))
        {
            return false;
        }

        EntityHandle handle = edit.Resolve(id);
        ComponentManagerBase? behaviors = edit.FindManager(typeof(BehaviorComponent));
        List<AttachedBehavior>? list =
            (ComponentFieldAccess.Box(behaviors, handle) is BehaviorComponent component)
                ? component.Behaviors
                : null;
        int index = (int)(arguments.Get("index")?.AsInt() ?? 0);
        if ((list == null) || (index < 0) || (index >= list.Count))
        {
            outError = $"'{edit.Scene.GetEntityName(handle)}' has no behaviour {index} "
                + "(entity_inspect lists its Behavior component's)";
            return false;
        }

        BehaviorClass? cooked = CookedClass(context, list[index].BehaviorClass.Id, out outError);
        if (cooked == null)
        {
            return false;
        }

        List<(ulong Hash, BehaviorValue Value)> values = [];
        if (!ReadProperties(edit, cooked, arguments.Get("properties"), values, out outError))
        {
            return false;
        }

        JsonValue? enabledArg = arguments.Get("enabled");
        BeginStep(edit);

        ComponentTarget target = new ComponentTarget(edit, id, typeof(BehaviorComponent));
        target.Mutate(instance =>
        {
            if ((((BehaviorComponent)instance).Behaviors is not List<AttachedBehavior> live)
                || (index >= live.Count))
            {
                return;
            }

            foreach ((ulong Hash, BehaviorValue Value) v in values)
            {
                live[index].SetOverride(v.Hash, v.Value);
            }

            if (enabledArg != null)
            {
                live[index].Enabled = enabledArg.AsBool();
            }
        }, string.Empty);

        EndStep(edit);
        return Answer(context, page!, edit, id, outResult);
    }

    // ---- helpers ----

    /// One call is one undo step: its commands in a group, the group locked when it closes so the
    /// next call's group (the same type) does not coalesce into it.
    private static void BeginStep(SceneEditContext edit) => edit.Commands.BeginGroup("mcp");

    private static void EndStep(SceneEditContext edit)
    {
        edit.Commands.EndGroup();
        edit.Commands.LockGroup();
    }

    /// The page's edit context, when it is a scene page not simulating; null with the reason.
    private static SceneEditContext? EditablePage(EditorContext context, JsonValue arguments,
        out EditorPage? outPage, out string outError)
    {
        outPage = SceneMcpTools.ResolveScenePage(context, arguments, out outError);
        if (outPage == null)
        {
            return null;
        }

        ISceneEditorPage scenePage = (ISceneEditorPage)outPage;
        if (scenePage.IsSimulating)
        {
            outError = $"page '{outPage.Title}' is simulating - edits are locked until "
                + "simulate_stop";
            return null;
        }

        return scenePage.EditContext;
    }

    [RequiresUnreferencedCode("An entity's components are read by reflection.")]
    private static bool Answer(EditorContext context, EditorPage page, SceneEditContext edit,
        Guid id, JsonValue outResult)
    {
        outResult.Set("page", SceneMcpTools.PageJson(page));
        outResult.Set("entity", SceneMcpTools.EntityJson(edit.Scene, edit.Resolve(id),
            context.Resources));
        return true;
    }

    private static bool McpGuid(JsonValue arguments, string key, out Guid outId,
        out string outError)
    {
        outError = string.Empty;
        string text = McpTools.ArgString(arguments, key);
        if (Guid.TryParse(text, out outId))
        {
            return true;
        }

        outError = $"`{key}` takes a guid; '{text}' is not one";
        return false;
    }

    /// An entity of the page's scene by guid, name or slash path.
    private static bool FindEntity(SceneEditContext edit, string text, out Guid outId,
        out string outError)
    {
        outError = string.Empty;
        outId = Guid.Empty;

        EntityHandle handle = ComponentJson.FindEntity(edit.Scene, text);
        if (!edit.Scene.IsValid(handle))
        {
            outError = $"no entity '{text}' in scene '{edit.Scene.Name}'";
            return false;
        }

        outId = edit.Scene.GetEntityId(handle);
        return true;
    }

    private static bool RequiredEntity(SceneEditContext edit, JsonValue arguments, string key,
        out Guid outId, out string outError)
    {
        outError = string.Empty;
        outId = Guid.Empty;

        string text = McpTools.ArgString(arguments, key);
        if (text.Length == 0)
        {
            outError = $"`{key}` names the entity (guid, name or path)";
            return false;
        }

        return FindEntity(edit, text, out outId, out outError);
    }

    /// Nil when absent or empty.
    private static bool OptionalEntity(SceneEditContext edit, JsonValue arguments, string key,
        out Guid outId, out string outError)
    {
        outError = string.Empty;
        outId = Guid.Empty;

        string text = McpTools.ArgString(arguments, key);
        return (text.Length == 0) || FindEntity(edit, text, out outId, out outError);
    }

    /// The transform arguments over `current`; `outGiven` when any was.
    private static bool ReadTransform(JsonValue arguments, Transform current,
        out Transform outTransform, out bool outGiven, out string outError)
    {
        outError = string.Empty;
        outTransform = current;
        outGiven = false;

        JsonValue? position = arguments.Get("position");
        if (position != null)
        {
            if (!SceneMcpTools.ReadFloat3(position, out Float3 read))
            {
                outError = "`position` takes [x, y, z]";
                return false;
            }

            outTransform.Position = read;
            outGiven = true;
        }

        JsonValue? rotation = arguments.Get("rotation");
        JsonValue? yaw = arguments.Get("yawDegrees");
        if (rotation != null)
        {
            if (!rotation.IsArray || (rotation.Count != 4))
            {
                outError = "`rotation` takes a quaternion [x, y, z, w]";
                return false;
            }

            outTransform.Rotation = new Quaternion((float)rotation.At(0)!.AsNumber(),
                (float)rotation.At(1)!.AsNumber(), (float)rotation.At(2)!.AsNumber(),
                (float)rotation.At(3)!.AsNumber());
            outGiven = true;
        }
        else if (yaw != null)
        {
            if (!yaw.IsNumber)
            {
                outError = "`yawDegrees` takes a number";
                return false;
            }

            outTransform.Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0),
                DegreesToRadians((float)yaw.AsNumber()));
            outGiven = true;
        }

        JsonValue? scale = arguments.Get("scale");
        if (scale != null)
        {
            if (!SceneMcpTools.ReadFloat3(scale, out Float3 read))
            {
                outError = "`scale` takes [x, y, z]";
                return false;
            }

            outTransform.Scale = read;
            outGiven = true;
        }

        return true;
    }

    /// A manager for a component name, whether or not any entity has one: by wire name or by the
    /// component type's name.
    private static ComponentManagerBase? ManagerByName(Diligent.Scenes.Scene scene, string name)
    {
        ComponentManagerBase? found = null;
        scene.ForEachManager(manager =>
        {
            if (found != null)
            {
                return;
            }

            Type? type = manager.ComponentType;
            if ((manager.SerializationTypeId == name)
                || ((type != null) && (type.Name == name)))
            {
                found = manager;
            }
        });

        return found;
    }

    /// The cooked class, its properties the source of truth for a behaviour's.
    private static BehaviorClass? CookedClass(EditorContext context, Guid id, out string outError)
    {
        outError = string.Empty;

        BehaviorClass? cooked = context.Resources?.Bind<BehaviorClass>(id).Get;
        if ((cooked == null) || (cooked.ClassName.Length == 0))
        {
            outError = $"{id} is not a cooked behaviour class (its asset must be cooked: "
                + "asset_cook)";
            return null;
        }

        return cooked;
    }

    /// Each named property's value, typed by the class's description of it.
    ///
    /// THE BEEF OWNED ITS TEXTS, copying a string into the override it made; a BehaviorValue holds
    /// its text here, so the value is simply the value.
    private static bool ReadProperties(SceneEditContext edit, BehaviorClass behaviorClass,
        JsonValue? properties, List<(ulong Hash, BehaviorValue Value)> outValues,
        out string outError)
    {
        outError = string.Empty;
        if (properties == null)
        {
            return true;
        }

        if (!properties.IsObject)
        {
            outError = "`properties` takes an object: {\"speed\": 4}";
            return false;
        }

        foreach (string name in properties.Keys)
        {
            JsonValue? value = properties.Get(name);
            BehaviorPropertyDescriptor? desc = behaviorClass.FindProperty(name);
            if (desc == null)
            {
                System.Text.StringBuilder known = new System.Text.StringBuilder();
                for (int p = 0; p < behaviorClass.Properties.Count; p++)
                {
                    _ = known.Append((p > 0) ? ", " : string.Empty)
                        .Append(behaviorClass.Properties[p].Name);
                }

                outError = $"{behaviorClass.ClassName} has no property '{name}'; its properties "
                    + $"are: {known}";
                return false;
            }

            if (desc.Display.ReadOnly || desc.Display.Hidden)
            {
                outError = $"{behaviorClass.ClassName}.{name} is not edited: its code marks it "
                    + (desc.Display.Hidden ? "hidden" : "read only");
                return false;
            }

            BehaviorValue parsed = BehaviorValue.None;
            bool ok = false;
            switch (desc.Kind)
            {
                case BehaviorValueKind.Float:
                    ok = (value != null) && value.IsNumber;
                    if (ok)
                    {
                        parsed = BehaviorValue.FromFloat((float)value!.AsNumber());
                    }

                    break;

                case BehaviorValueKind.Int:
                    ok = (value != null) && value.IsNumber;
                    if (ok)
                    {
                        parsed = BehaviorValue.FromInt(value!.AsInt());
                    }
                    else if ((desc.Display.ChoiceNames.Count != 0) && (value != null)
                        && value.IsString)
                    {
                        // An enumerator, by its name.
                        int choice = desc.Display.ChoiceNames.IndexOf(value.AsString());
                        if (choice < 0)
                        {
                            outError = $"{behaviorClass.ClassName}.{name} takes one of: "
                                + string.Join(", ", desc.Display.ChoiceNames);
                            return false;
                        }

                        ok = true;
                        parsed = BehaviorValue.FromInt(desc.Display.ChoiceValues[choice]);
                    }

                    break;

                case BehaviorValueKind.Bool:
                    ok = (value != null) && value.IsBool;
                    if (ok)
                    {
                        parsed = BehaviorValue.FromBool(value!.AsBool());
                    }

                    break;

                case BehaviorValueKind.Text:
                    ok = (value != null) && value.IsString;
                    if (ok)
                    {
                        parsed = BehaviorValue.FromText(value!.AsString());
                    }

                    break;

                case BehaviorValueKind.Float3:
                    ok = SceneMcpTools.ReadFloat3(value, out Float3 vector);
                    if (ok)
                    {
                        parsed = BehaviorValue.FromFloat3(vector);
                    }

                    break;

                case BehaviorValueKind.Float4:
                    ok = (value != null) && value.IsArray && (value.Count == 4);
                    if (ok)
                    {
                        parsed = BehaviorValue.FromFloat4(new Float4(
                            (float)value!.At(0)!.AsNumber(), (float)value.At(1)!.AsNumber(),
                            (float)value.At(2)!.AsNumber(), (float)value.At(3)!.AsNumber()));
                    }

                    break;

                case BehaviorValueKind.Entity:

                    // The AUTHORED form, by guid: a live handle is nothing once the page is
                    // saved, and the apply resolves the guid against the scene it loads into.
                    if ((value == null) || value.IsNull)
                    {
                        ok = true;
                        parsed = BehaviorValue.FromEntityId(Guid.Empty);
                    }
                    else if (value.IsString)
                    {
                        if (!FindEntity(edit, value.AsString(), out Guid target, out outError))
                        {
                            return false;
                        }

                        ok = true;
                        parsed = BehaviorValue.FromEntityId(target);
                    }

                    break;

                case BehaviorValueKind.Asset:
                    if ((value == null) || value.IsNull)
                    {
                        ok = true;
                        parsed = BehaviorValue.FromAsset(Guid.Empty);
                    }
                    else if (value.IsString && Guid.TryParse(value.AsString(), out Guid asset))
                    {
                        ok = true;
                        parsed = BehaviorValue.FromAsset(asset);
                    }

                    break;

                default:
                    break;
            }

            if (!ok)
            {
                outError = $"{behaviorClass.ClassName}.{name} is of type {desc.Kind}: the value "
                    + "does not fit (a number, true/false, a string, [x, y, z], [x, y, z, w], an "
                    + "entity or null, an asset guid or null)";
                return false;
            }

            outValues.Add((desc.Hash, parsed));
        }

        return true;
    }
}
