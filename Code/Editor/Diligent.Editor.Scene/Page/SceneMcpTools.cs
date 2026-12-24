using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using Diligent.Behavior.Resource;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Camera;
using Diligent.Editor.Core;
using Diligent.Editor.Mcp;
using Diligent.Engine.Behavior;
using Diligent.Input;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Math;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Scene;

/// The scene editor's live MCP tools, served by the editor's MCP host through the scene editor's
/// tool contribution: selection_get and selection_set, simulate_start and simulate_stop,
/// entity_inspect over an entity's reflected components and component_set writing one of them
/// through the page's undo path (one locked, labelled step per call), over whichever scene or prefab
/// page a call addresses. `page` is the scene asset's guid as page_list reports it, defaulting to
/// the active page when that is a scene page; every result names the page it acted on, since several
/// scene pages may be open, each with its own selection.
public static class SceneMcpTools
{
    /// How many tools Register registers; a tripwire like the page tools'.
    public const int SceneLiveToolCount = 12 + SceneMcpEditTools.EditToolCount;

    /// The `page` argument's description, the same on every scene page tool (a plugin's too).
    public const string PageArgument =
        "the scene or prefab page's asset guid (default: the active page)";

    /// Frames: ten seconds at 60 Hz, then the tool gives up.
    private const int CapturePumpLimit = 600;

    /// Run seconds one call takes.
    private const double RunLongest = 600.0;

    /// Pumps, about ten minutes at 100 Hz: a run that stopped advancing gives up.
    private const int RunPumpLimit = 60000;

    /// Per host, so two captures of one page never share a default name.
    private static int s_serial;

    [RequiresUnreferencedCode("Reaches SceneMcpTools.RegisterInspectAndSet and SceneMcpTools.RegisterViewportTools, which reflect; see open question 6.")]
    public static void Register(McpServer server, EditorContext context)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(context);

        SceneMcpEditTools.Register(server, context);

        SchemaBuilder getSchema = new SchemaBuilder();
        _ = getSchema.Str("page", PageArgument);
        server.RegisterTool("selection_get",
            "A scene page's entity selection: the entities in order (the first is the primary, the "
            + "gizmo pivot), each with its name. Defaults to the active page.",
            getSchema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                EditorPage? page = ResolveScenePage(context, arguments, out outError);
                if (page == null)
                {
                    return ToolOutcome.Failed;
                }

                WriteSelection(page, outResult);
                return ToolOutcome.Answered;
            });

        SchemaBuilder setSchema = new SchemaBuilder();
        _ = setSchema.Str("page", PageArgument);
        _ = setSchema.Arr("entities", "string", "the entity guids to select, in order", true);
        server.RegisterTool("selection_set",
            "Select entities on a scene page (an empty list clears): the hierarchy, the inspector "
            + "and the gizmos follow, so this is also how to SHOW the user which entity is meant. "
            + "The first guid becomes the primary. Every guid must be an entity of that page's "
            + "scene. Returns the selection as selection_get does.",
            setSchema.Build(), ToolAnnotations.Adjusts,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(SetSelection(context, arguments, outResult, out outError)));

        RegisterInspectAndSet(server, context);
        RegisterViewportTools(server, context);

        SchemaBuilder startSchema = new SchemaBuilder();
        _ = startSchema.Str("page", PageArgument);
        server.RegisterTool("simulate_start",
            "Start a scene page's edit-mode Simulate: the live scene runs (physics, systems) from "
            + "a snapshot that simulate_stop restores; edits are locked meanwhile. A no-op when "
            + "already simulating. Returns {page, simulating}.",
            startSchema.Build(), ToolAnnotations.Adjusts,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                EditorPage? page = ResolveScenePage(context, arguments, out outError);
                if (page == null)
                {
                    return ToolOutcome.Failed;
                }

                ((ISceneEditorPage)page).StartSimulation();
                WriteSimulation(page, outResult);
                return ToolOutcome.Answered;
            });

        SchemaBuilder stopSchema = new SchemaBuilder();
        _ = stopSchema.Str("page", PageArgument);
        server.RegisterTool("simulate_stop",
            "Stop a scene page's Simulate and restore the scene from its snapshot. A no-op when "
            + "not simulating. Returns {page, simulating}.",
            stopSchema.Build(), ToolAnnotations.Adjusts,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                EditorPage? page = ResolveScenePage(context, arguments, out outError);
                if (page == null)
                {
                    return ToolOutcome.Failed;
                }

                ((ISceneEditorPage)page).StopSimulation();
                WriteSimulation(page, outResult);
                return ToolOutcome.Answered;
            });
    }

    public static bool ReadFloat3(JsonValue? value, out Float3 outValue)
    {
        outValue = Float3.Zero;
        if ((value == null) || !value.IsArray || (value.Count != 3))
        {
            return false;
        }

        for (int i = 0; i < 3; i++)
        {
            if (!value.At(i)!.IsNumber)
            {
                return false;
            }
        }

        outValue = new Float3((float)value.At(0)!.AsNumber(), (float)value.At(1)!.AsNumber(),
            (float)value.At(2)!.AsNumber());
        return true;
    }

    /// The entity `entity` names on a scene page (a guid, a name or a slash path), for a scene page
    /// tool (a plugin's too); false with the reason when it names none.
    public static bool ResolveEntity(EditorPage page, SceneEditContext edit, JsonValue arguments,
        out Guid outId, out string outError)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(edit);
        ArgumentNullException.ThrowIfNull(arguments);

        outError = string.Empty;
        outId = Guid.Empty;

        JsonValue? entityArg = arguments.Get("entity");
        if ((entityArg != null) && entityArg.IsString)
        {
            // A guid, or a name or slash path in the page's scene.
            string text = entityArg.AsString();
            if (!Guid.TryParse(text, out outId))
            {
                EntityHandle named = ComponentJson.FindEntity(edit.Scene, text);
                if (!edit.Scene.IsValid(named))
                {
                    outError = $"no entity '{text}' in page '{page.Title}' (a guid, a name or a "
                        + "slash path; scene_read shows the scene's entities)";
                    return false;
                }

                outId = edit.Scene.GetEntityId(named);
            }
        }
        else
        {
            if (edit.EntitySelection.IsEmpty)
            {
                outError = $"page '{page.Title}' has no selection - pass `entity`, or "
                    + "selection_set one first";
                return false;
            }

            outId = edit.EntitySelection.Primary;
        }

        if (!edit.Scene.IsValid(edit.Resolve(outId)))
        {
            outError = $"no entity with guid '{outId}' in page '{page.Title}' (scene_read shows "
                + "the scene's entities)";
            return false;
        }

        return true;
    }

    /// The manager holding `component` for the entity: by serialization id ("light") or by the
    /// component type's name ("LightComponent").
    public static ComponentManagerBase? FindComponentManager(Diligent.Scenes.Scene scene,
        EntityHandle entity, string component)
    {
        ArgumentNullException.ThrowIfNull(scene);

        ComponentManagerBase? found = null;
        scene.ForEachManager(manager =>
        {
            if ((found != null) || !manager.HasComponent(entity))
            {
                return;
            }

            Type? type = manager.ComponentType;
            if ((manager.SerializationTypeId == component)
                || ((type != null) && (type.Name == component)))
            {
                found = manager;
            }
        });

        return found;
    }

    /// The entity as the agent sees it: identity, hierarchy, transform, and every component the
    /// scene holds for it with its reflected fields.
    [RequiresUnreferencedCode("Reaches FieldJson.ValueJson and FieldJson.FieldsJson, which reflect; see open question 6.")]
    public static JsonValue EntityJson(Diligent.Scenes.Scene scene, EntityHandle handle,
        BehaviorClassCatalog? classes = null)
    {
        ArgumentNullException.ThrowIfNull(scene);

        JsonValue json = JsonValue.MakeObject();
        json.Set("guid", FieldJson.GuidJson(scene.GetEntityId(handle)));
        json.Set("name", JsonValue.MakeString(scene.GetEntityName(handle)));
        json.Set("active", JsonValue.MakeBool(scene.IsActive(handle)));

        EntityHandle parent = scene.GetParent(handle);
        json.Set("parent", parent.IsAssigned
            ? FieldJson.GuidJson(scene.GetEntityId(parent))
            : JsonValue.MakeNull());

        JsonValue children = JsonValue.MakeArray();
        for (EntityHandle child = scene.GetFirstChild(handle); child.IsAssigned;
            child = scene.GetNextSibling(child))
        {
            children.Add(FieldJson.GuidJson(scene.GetEntityId(child)));
        }

        json.Set("children", children);

        Transform local = scene.GetLocalTransform(handle);
        JsonValue transform = JsonValue.MakeObject();
        transform.Set("position", FieldJson.ValueJson(typeof(Float3), local.Position));
        transform.Set("rotation", FieldJson.ValueJson(typeof(Quaternion), local.Rotation));
        transform.Set("scale", FieldJson.ValueJson(typeof(Float3), local.Scale));
        json.Set("transform", transform);

        JsonValue components = JsonValue.MakeArray();
        scene.ForEachManager(manager =>
        {
            if (!manager.HasComponent(handle))
            {
                return;
            }

            JsonValue component = JsonValue.MakeObject();
            component.Set("type", JsonValue.MakeString(manager.SerializationTypeId));

            Type? type = manager.ComponentType;
            object? box = manager.GetComponentBoxed(handle);
            if ((type != null) && (box != null))
            {
                component.Set("typeName", JsonValue.MakeString(type.Name));
                component.Set("properties", FieldJson.FieldsJson(type, box));
            }
            else
            {
                // Unreflected.
                component.Set("properties", JsonValue.MakeNull());
            }

            // The behaviours are a hidden list the reflected fields leave out: what each one runs
            // and what its properties are set to, named from its class.
            if ((type == typeof(BehaviorComponent)) && (box is BehaviorComponent behaviors))
            {
                component.Set("behaviors", BehaviorsJson(behaviors, scene,
                    classes ?? BehaviorClassCatalog.Shared));
            }

            components.Add(component);
        });

        json.Set("components", components);
        return json;
    }

    /// The scene page a call addresses: `page` (a guid) when given, else the active page; null with
    /// the reason in outError when it is not a scene page.
    public static EditorPage? ResolveScenePage(EditorContext context, JsonValue arguments,
        out string outError)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(arguments);

        outError = string.Empty;

        EditorPage? page = null;
        JsonValue? pageArg = arguments.Get("page");
        if ((pageArg != null) && pageArg.IsString)
        {
            string text = pageArg.AsString();
            if (!Guid.TryParse(text, out Guid id))
            {
                outError = $"invalid page guid '{text}'";
                return null;
            }

            foreach (EditorPage open in context.OpenPages)
            {
                if (open.InstanceId == id)
                {
                    page = open;
                    break;
                }
            }

            if (page == null)
            {
                outError = $"no open page for guid '{text}' (page_list shows the open ones; "
                    + "page_open opens one)";
                return null;
            }
        }
        else
        {
            page = context.ActivePage;
            if (page == null)
            {
                outError = "no page is active - page_open a scene first, or pass `page`";
                return null;
            }
        }

        if (page is not ISceneEditorPage)
        {
            outError = $"page '{page.Title}' is not a scene or prefab page - pass `page` with a "
                + "scene's guid, or page_open one";
            return null;
        }

        return page;
    }

    public static JsonValue PageJson(EditorPage page)
    {
        ArgumentNullException.ThrowIfNull(page);

        JsonValue identity = JsonValue.MakeObject();
        identity.Set("guid", JsonValue.MakeString(page.InstanceId.ToString("D")));
        identity.Set("title", JsonValue.MakeString(page.Title));
        return identity;
    }

    private static bool SetSelection(EditorContext context, JsonValue arguments,
        JsonValue outResult, out string outError)
    {
        EditorPage? page = ResolveScenePage(context, arguments, out outError);
        if (page == null)
        {
            return false;
        }

        SceneEditContext edit = ((ISceneEditorPage)page).EditContext;
        JsonValue? list = arguments.Get("entities");
        List<Guid> ids = [];
        for (int i = 0; (list != null) && (i < list.Count); i++)
        {
            string text = list.At(i)!.AsString();
            if (!Guid.TryParse(text, out Guid id))
            {
                outError = $"invalid entity guid '{text}'";
                return false;
            }

            if (!edit.Scene.IsValid(edit.Resolve(id)))
            {
                outError = $"no entity with guid '{text}' in page '{page.Title}' (scene_read "
                    + "shows the scene's entities)";
                return false;
            }

            ids.Add(id);
        }

        edit.EntitySelection.Set([.. ids]);
        WriteSelection(page, outResult);
        return true;
    }

    [RequiresUnreferencedCode("Reaches SceneMcpTools.EntityJson and SceneMcpTools.SetComponentField, which reflect; see open question 6.")]
    private static void RegisterInspectAndSet(McpServer server, EditorContext context)
    {
        SchemaBuilder inspectSchema = new SchemaBuilder();
        _ = inspectSchema.Str("page", PageArgument);
        _ = inspectSchema.Str("pie",
            "instead of a page: a running PIE instance's id (pie_list), reading the scene that "
            + "game is in");
        _ = inspectSchema.Str("entity",
            "the entity: a guid, a name or a slash path (default: the page's primary selection; "
            + "with `pie`, required)");
        server.RegisterTool("entity_inspect",
            "An entity of a scene page as the editor's inspector sees it: guid, name, active, "
            + "parent, children, the local transform, and every component the scene holds for it "
            + "with its reflected fields (asset references as guids, enums by name, nested "
            + "structures and lists expanded). Defaults to the page's primary selection. With "
            + "`pie`, the entity as the running game has it now, in that instance's current scene.",
            inspectSchema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                if (arguments.Has("pie"))
                {
                    return ToolOutcomes.From(InspectPie(context, arguments, outResult,
                        out outError));
                }

                EditorPage? page = ResolveScenePage(context, arguments, out outError);
                if (page == null)
                {
                    return ToolOutcome.Failed;
                }

                SceneEditContext edit = ((ISceneEditorPage)page).EditContext;
                if (!ResolveEntity(page, edit, arguments, out Guid id, out outError))
                {
                    return ToolOutcome.Failed;
                }

                outResult.Set("page", PageJson(page));
                outResult.Set("entity", EntityJson(edit.Scene, edit.Resolve(id),
                    context.Behaviors));
                return ToolOutcome.Answered;
            });

        SchemaBuilder setSchema = new SchemaBuilder();
        _ = setSchema.Str("page", PageArgument);
        _ = setSchema.Str("entity",
            "the entity: a guid, a name or a slash path (default: the page's primary selection)");
        _ = setSchema.Str("component",
            "the component, as entity_inspect names it: its `type` (\"light\", "
            + "\"physics.RigidBody\") or its `typeName`", true);
        _ = setSchema.Str("property", "the field's name, as entity_inspect shows it", true);
        _ = setSchema.Any("value",
            "the field's new value, in the shape entity_inspect shows it (a number, a string, a "
            + "guid, [x, y, z], an array for a list...)");
        server.RegisterTool("component_set",
            "Set ONE reflected field of an entity's component on a scene page, through the "
            + "editor's undo path: one undo step per call, labelled mcp, the page marked dirty, "
            + "nothing saved (file.save or the page's Save does that). `value` takes the shape "
            + "entity_inspect shows: numbers, booleans, strings, guids, [x,y] and [x,y,z] vectors, "
            + "[r,g,b,a] colours (sRGB, as a colour picker shows them), [x,y,z,w] quaternions, an "
            + "enum case's name or number, an asset guid (or null) for a reference, an entity guid "
            + "(or null) for an entity reference, and for a list an array of those (the whole "
            + "list, resized to it: one undo step); a list of objects (an IK leg, a vegetation "
            + "layer) takes an array of objects naming the fields they set, the rest at defaults, "
            + "the list replaced whole. REFUSED while the page simulates, on a read-only field, on "
            + "a nested structure, a list of strings, or a list or object inside an element "
            + "(scene_write edits those), and on a value of the wrong shape, any element of a list "
            + "included: nothing changes then. Returns the field as entity_inspect reads it after "
            + "the write.",
            setSchema.Build(), ToolAnnotations.Adjusts,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(SetComponentField(context, arguments, outResult, out outError)));
    }

    [RequiresUnreferencedCode("Reaches FieldJson.IsObjectElement and FieldJson.ValueJson, which reflect; see open question 6.")]
    private static bool SetComponentField(EditorContext context, JsonValue arguments,
        JsonValue outResult, out string outError)
    {
        EditorPage? page = ResolveScenePage(context, arguments, out outError);
        if (page == null)
        {
            return false;
        }

        ISceneEditorPage scenePage = (ISceneEditorPage)page;
        if (scenePage.IsSimulating)
        {
            outError = $"page '{page.Title}' is simulating - edits are locked until simulate_stop";
            return false;
        }

        SceneEditContext edit = scenePage.EditContext;
        if (!ResolveEntity(page, edit, arguments, out Guid id, out outError))
        {
            return false;
        }

        EntityHandle handle = edit.Resolve(id);
        string component = McpTools.ArgString(arguments, "component");
        ComponentManagerBase? manager = FindComponentManager(edit.Scene, handle, component);
        if (manager?.ComponentType == null)
        {
            outError = $"entity '{edit.Scene.GetEntityName(handle)}' has no reflected component "
                + $"'{component}' (entity_inspect lists its components)";
            return false;
        }

        Type type = manager.ComponentType;
        string property = McpTools.ArgString(arguments, "property");
        FieldInfo? field = ComponentFieldAccess.FindField(type, property);
        if ((field == null) || !FieldJson.IsShown(field))
        {
            outError = $"component '{component}' has no field '{property}' (entity_inspect lists "
                + "them)";
            return false;
        }

        if (field.GetCustomAttribute<ReadOnlyAttribute>() != null)
        {
            outError = $"field '{property}' of '{component}' is read-only";
            return false;
        }

        Type fieldType = field.FieldType;
        JsonValue? value = arguments.Get("value");

        // Shape the value first, so a refusal touches nothing; then ONE command in a locked group
        // labelled mcp - one undo step per call that neither the user's scrub of the same field nor
        // the next call merges into.
        EditorCommandStack commands = edit.Commands;
        int before = commands.UndoIndex;
        if (ReferenceShape.Is(fieldType))
        {
            if (!ReadGuidOrNull(value, out Guid target))
            {
                outError = $"field '{property}' is a reference - `value` is an asset guid or null";
                return false;
            }

            commands.BeginGroup("mcp");
            edit.SetComponentReference(id, type, property, target, context.Resources);
            commands.EndGroup();
        }
        else if (fieldType.IsEnum)
        {
            if (!FieldJson.EnumValueOf(fieldType, value, out long raw))
            {
                outError = $"field '{property}' takes one of: {FieldJson.EnumNames(fieldType)}";
                return false;
            }

            // THE BEEF WROTE THE RAW INTEGER through the component's address; the port writes the
            // enum's own value, which is what a reflected write takes.
            commands.BeginGroup("mcp");
            edit.SetComponentProperty(id, type, property, Enum.ToObject(fieldType, raw));
            commands.EndGroup();
        }
        else if (fieldType == typeof(EntityRef))
        {
            if (!ReadGuidOrNull(value, out Guid target))
            {
                outError = $"field '{property}' is an entity reference - `value` is an entity guid "
                    + "or null";
                return false;
            }

            commands.BeginGroup("mcp");
            edit.SetComponentEntityRef(id, type, property, target);
            commands.EndGroup();
        }
        else if (fieldType == typeof(string))
        {
            if ((value == null) || !value.IsString)
            {
                outError = $"field '{property}' of '{component}' takes a string - `value` has the "
                    + "wrong shape (entity_inspect shows the current value)";
                return false;
            }

            // THE BEEF ALSO REFUSED a string field whose component had allocated none; a C# string
            // field is a reference the write simply replaces.
            commands.BeginGroup("mcp");
            edit.SetComponentString(id, type, property, value.AsString());
            commands.EndGroup();
        }
        else if ((FieldJson.ListElement(fieldType) is Type element)
            && FieldJson.IsWritableElement(element))
        {
            if (!SetList(context, edit, id, manager, handle, field, component, value,
                out outError))
            {
                return false;
            }
        }
        else if ((FieldJson.ListElement(fieldType) is Type objectElement)
            && FieldJson.IsObjectElement(objectElement))
        {
            if (!SetObjectList(context, edit, id, manager, handle, field, component, value,
                out outError))
            {
                return false;
            }
        }
        else
        {
            string? shape = FieldJson.Shape(fieldType);
            if (shape == null)
            {
                string kind = FieldJson.NestedKind(fieldType);
                Type? listElement = FieldJson.ListElement(fieldType);
                if ((kind == "list") && (listElement != null))
                {
                    outError = $"field '{property}' of '{component}' is a list of "
                        + $"{listElement.Name} - component_set writes lists of references, entity "
                        + "references, enums and numbers or vectors (scene_write edits the source)";
                }
                else if (kind.Length > 0)
                {
                    outError = $"field '{property}' of '{component}' is a {kind} - not writable "
                        + "through component_set yet (scene_write edits the source)";
                }
                else
                {
                    outError = $"field '{property}' of '{component}' is a {fieldType.FullName} - "
                        + "not writable through component_set yet";
                }

                return false;
            }

            if (!FieldJson.TryLeafValue(fieldType, value, out object? leaf))
            {
                outError = $"field '{property}' of '{component}' takes {shape} - `value` has the "
                    + "wrong shape (entity_inspect shows the current value)";
                return false;
            }

            commands.BeginGroup("mcp");
            edit.SetComponentProperty(id, type, property, leaf);
            commands.EndGroup();
        }

        commands.LockGroup();
        if (commands.UndoIndex == before)
        {
            outError = $"field '{property}' of '{component}' could not be set (the command was "
                + "refused; see log_read)";
            return false;
        }

        object? written = manager.GetComponentBoxed(handle);
        outResult.Set("page", PageJson(page));
        outResult.Set("entity", FieldJson.GuidJson(id));
        outResult.Set("component", JsonValue.MakeString(manager.SerializationTypeId));
        outResult.Set("property", JsonValue.MakeString(property));
        outResult.Set("value", FieldJson.ValueJson(fieldType,
            (written != null) ? field.GetValue(written) : null));
        outResult.Set("undoSteps", JsonValue.MakeNumber(1));
        return true;
    }

    /// Writes a whole list field from a JSON array: every element shaped first, so a refusal
    /// touches nothing, then the list resized and written in ONE component mutation, one undo step.
    [RequiresUnreferencedCode("Reaches Activator.CreateInstance, which reflects; see open question 6.")]
    private static bool SetList(EditorContext context, SceneEditContext edit, Guid id,
        ComponentManagerBase manager, EntityHandle handle, FieldInfo field, string component,
        JsonValue? value, out string outError)
    {
        outError = string.Empty;

        Type element = FieldJson.ListElement(field.FieldType)!;
        string shape;
        if (ReferenceShape.Is(element))
        {
            shape = "asset guids or nulls";
        }
        else if (element == typeof(EntityRef))
        {
            shape = "entity guids or nulls";
        }
        else if (element.IsEnum)
        {
            shape = $"case names ({FieldJson.EnumNames(element)})";
        }
        else
        {
            shape = $"{FieldJson.Shape(element)} values";
        }

        if ((value == null) || !value.IsArray)
        {
            outError = $"field '{field.Name}' of '{component}' is a list - `value` is an array of "
                + shape;
            return false;
        }

        object? box = manager.GetComponentBoxed(handle);
        if ((box == null) || (field.GetValue(box) is not IList))
        {
            outError = $"field '{field.Name}' of '{component}' holds no list to set (its component "
                + "never made one)";
            return false;
        }

        // Every element shaped first: a refusal changes nothing.
        List<object?> items = [];
        for (int i = 0; i < value.Count; i++)
        {
            JsonValue json = value.At(i)!;
            object? item = null;
            bool shaped;
            if (ReferenceShape.Is(element))
            {
                shaped = ReadGuidOrNull(json, out Guid asset);
                if (shaped)
                {
                    object? made = Activator.CreateInstance(element);
                    shaped = (made != null) && ReferenceShape.Assign(made, asset,
                        context.Resources).IsOk;
                    item = made;
                }
            }
            else if (element == typeof(EntityRef))
            {
                shaped = ReadGuidOrNull(json, out Guid entity);
                item = new EntityRef(entity);
            }
            else if (element.IsEnum)
            {
                shaped = FieldJson.EnumValueOf(element, json, out long raw);
                item = shaped ? Enum.ToObject(element, raw) : null;
            }
            else
            {
                shaped = FieldJson.TryLeafValue(element, json, out item);
            }

            if (!shaped)
            {
                outError = $"field '{field.Name}' of '{component}' is a list of {shape} - element "
                    + $"{i} has the wrong shape; nothing changed";
                return false;
            }

            items.Add(item);
        }

        ComponentTarget target = new ComponentTarget(edit, id, manager.ComponentType!);
        edit.Commands.BeginGroup("mcp");
        target.Mutate(instance =>
        {
            if (field.GetValue(instance) is not IList list)
            {
                return;
            }

            list.Clear();
            foreach (object? item in items)
            {
                _ = list.Add(item);
            }
        }, string.Empty);

        edit.Commands.EndGroup();

        // The write lands through the component's serialized form; a list it does not save comes
        // back as it was.
        object? after = manager.GetComponentBoxed(handle);
        IList? written = (after != null) ? field.GetValue(after) as IList : null;
        if ((written == null) || (written.Count != items.Count))
        {
            outError = $"field '{field.Name}' of '{component}' did not take the list (the "
                + "component does not save it)";
            return false;
        }

        return true;
    }

    /// Writes a whole list of reflected objects (an IK leg, a vegetation layer) from a JSON array
    /// of objects, each naming the fields it sets; the rest stay at the element's defaults, the list
    /// being replaced whole. A field is a leaf, a string, an enum (by name or number), an entity
    /// reference or an asset reference (a guid or null); a list or object inside an element is
    /// refused (scene_write edits the source). Everything is shaped first, then one mutation.
    [RequiresUnreferencedCode("Reaches Activator.CreateInstance and Type.GetFields, which reflect; see open question 6.")]
    private static bool SetObjectList(EditorContext context, SceneEditContext edit, Guid id,
        ComponentManagerBase manager, EntityHandle handle, FieldInfo field, string component,
        JsonValue? value, out string outError)
    {
        outError = string.Empty;

        Type element = FieldJson.ListElement(field.FieldType)!;
        if ((value == null) || !value.IsArray)
        {
            outError = $"field '{field.Name}' of '{component}' is a list of {element.Name} - "
                + "`value` is an array of objects, each naming the fields it sets";
            return false;
        }

        object? box = manager.GetComponentBoxed(handle);
        if ((box == null) || (field.GetValue(box) is not IList))
        {
            outError = $"field '{field.Name}' of '{component}' holds no list to set (its component "
                + "never made one)";
            return false;
        }

        // The elements are made by reflection, so a type that cannot be is refused before anything
        // changes.
        if (Activator.CreateInstance(element) == null)
        {
            outError = $"field '{field.Name}' of '{component}' is a list of {element.Name}, which "
                + "cannot be made here (scene_write edits the source)";
            return false;
        }

        List<List<(FieldInfo Field, object? Value)>> elements = [];
        for (int i = 0; i < value.Count; i++)
        {
            JsonValue item = value.At(i)!;
            if (!item.IsObject)
            {
                outError = $"element {i} of '{field.Name}' is not an object of its fields";
                return false;
            }

            List<(FieldInfo Field, object? Value)> fields = [];
            elements.Add(fields);
            foreach (string key in item.Keys)
            {
                FieldInfo? f = ComponentFieldAccess.FindField(element, key);
                if ((f == null) || !FieldJson.IsShown(f))
                {
                    System.Text.StringBuilder known = new System.Text.StringBuilder();
                    foreach (FieldInfo shown in element.GetFields())
                    {
                        if (!FieldJson.IsShown(shown))
                        {
                            continue;
                        }

                        if (known.Length > 0)
                        {
                            _ = known.Append(", ");
                        }

                        _ = known.Append(shown.Name);
                    }

                    outError = $"element {i} of '{field.Name}' has no field '{key}' (its fields: "
                        + $"{known})";
                    return false;
                }

                JsonValue? json = item.Get(key);
                Type type = f.FieldType;
                object? shapedValue = null;
                bool shaped;
                if (ReferenceShape.Is(type))
                {
                    shaped = ReadGuidOrNull(json, out Guid asset);
                    if (shaped)
                    {
                        object? made = Activator.CreateInstance(type);
                        shaped = (made != null)
                            && ReferenceShape.Assign(made, asset, context.Resources).IsOk;
                        shapedValue = made;
                    }

                    if (!shaped)
                    {
                        outError = $"element {i} of '{field.Name}': '{key}' takes a guid or null";
                    }
                }
                else if (type == typeof(EntityRef))
                {
                    shaped = ReadGuidOrNull(json, out Guid entity);
                    shapedValue = new EntityRef(entity);
                    if (!shaped)
                    {
                        outError = $"element {i} of '{field.Name}': '{key}' takes a guid or null";
                    }
                }
                else if (type.IsEnum)
                {
                    shaped = FieldJson.EnumValueOf(type, json, out long raw);
                    shapedValue = shaped ? Enum.ToObject(type, raw) : null;
                    if (!shaped)
                    {
                        outError = $"element {i} of '{field.Name}': '{key}' takes one of "
                            + FieldJson.EnumNames(type);
                    }
                }
                else if (type == typeof(string))
                {
                    shaped = (json != null) && json.IsString;
                    shapedValue = shaped ? json!.AsString() : null;
                    if (!shaped)
                    {
                        outError = $"element {i} of '{field.Name}': '{key}' takes a string";
                    }
                }
                else
                {
                    string? shape = FieldJson.Shape(type);
                    shaped = (shape != null) && FieldJson.TryLeafValue(type, json,
                        out shapedValue);
                    if (!shaped && (shape != null))
                    {
                        outError = $"element {i} of '{field.Name}': '{key}' takes {shape}";
                    }
                    else if (!shaped)
                    {
                        outError = $"element {i} of '{field.Name}': '{key}' is not writable here "
                            + "(scene_write edits the source)";
                    }
                }

                if (!shaped)
                {
                    return false;
                }

                fields.Add((f, shapedValue));
            }
        }

        ComponentTarget target = new ComponentTarget(edit, id, manager.ComponentType!);
        edit.Commands.BeginGroup("mcp");
        target.Mutate(instance =>
        {
            if (field.GetValue(instance) is not IList list)
            {
                return;
            }

            // Replaced whole: every element starts from its defaults.
            list.Clear();
            foreach (List<(FieldInfo Field, object? Value)> fields in elements)
            {
                object? created = Activator.CreateInstance(element);
                if (created == null)
                {
                    continue;
                }

                foreach ((FieldInfo Field, object? Value) write in fields)
                {
                    write.Field.SetValue(created, write.Value);
                }

                _ = list.Add(created);
            }
        }, string.Empty);

        edit.Commands.EndGroup();
        return true;
    }

    [RequiresUnreferencedCode("Reaches SceneMcpTools.WriteCamera, which reflects; see open question 6.")]
    private static void RegisterViewportTools(McpServer server, EditorContext context)
    {
        SchemaBuilder getSchema = new SchemaBuilder();
        _ = getSchema.Str("page", PageArgument);
        server.RegisterTool("viewport_camera_get",
            "The pose a scene page's viewport looks from: the editor camera's position, yaw and "
            + "pitch in degrees (yaw 0 looks down -Z, positive pitch looks up), its forward "
            + "vector, its orbit focus distance, whether it draws orthographic, and the height an "
            + "orthographic view spans (what the field of view spans at the focus, so it follows "
            + "the zoom). Defaults to the active page.",
            getSchema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                EditorPage? page = ResolveScenePage(context, arguments, out outError);
                if (page == null)
                {
                    return ToolOutcome.Failed;
                }

                EditorCamera? camera = ((ISceneEditorPage)page).ViewportCamera;
                if (camera == null)
                {
                    outError = $"page '{page.Title}' has no viewport";
                    return ToolOutcome.Failed;
                }

                WriteCamera(page, camera, outResult);
                return ToolOutcome.Answered;
            });

        SchemaBuilder setSchema = new SchemaBuilder();
        _ = setSchema.Str("page", PageArgument);
        _ = setSchema.Arr("position", "number", "the camera position [x, y, z]");
        _ = setSchema.Number("yawDegrees", "rotation about the up axis; 0 looks down -Z");
        _ = setSchema.Number("pitchDegrees",
            "tilt; positive looks up, clamped short of straight up or down");
        _ = setSchema.Arr("lookAt", "number",
            "the point [x, y, z] to aim at from the position");
        _ = setSchema.Boolean("orthographic",
            "draw without perspective (true) or with it (false)");
        _ = setSchema.Number("orthoHeight",
            "the world height an orthographic view spans; the camera zooms about its focus to it");
        server.RegisterTool("viewport_camera_set",
            "Move a scene page's viewport camera - to look at something from somewhere specific "
            + "before a viewport_screenshot, or to show the user a spot. Sets what is given: "
            + "`position` ([x, y, z]), then `yawDegrees` and `pitchDegrees`, then `lookAt` ([x, y, "
            + "z]: aims from the position at that point, horizon level, and moves the orbit focus "
            + "there; it wins over yaw and pitch), then `orthographic` (true draws without "
            + "perspective, keeping what is in view) and `orthoHeight` (the world height an "
            + "orthographic view spans: the camera zooms about its focus to it, in either "
            + "projection). Nothing given changes nothing. Returns the pose as viewport_camera_get "
            + "does. Editor state only: no scene edit, no undo step.",
            setSchema.Build(), ToolAnnotations.Adjusts,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(SetCamera(context, arguments, outResult, out outError)));

        SchemaBuilder previewSchema = new SchemaBuilder();
        _ = previewSchema.Str("page", PageArgument);
        _ = previewSchema.Str("sequence",
            "the sequence's guid (asset_list: type SequenceAsset)", true);
        _ = previewSchema.Number("time", "seconds into the sequence (default 0)");
        _ = previewSchema.Any("cast", "an object: a part's name to the entity that plays it");
        server.RegisterTool("sequence_preview",
            "Show a scene page's sequence panel posing the scene with a sequence at a time, "
            + "through the game's own play (no events, no sounds), then viewport_screenshot to see "
            + "it. `cast` fills the sequence's parts with the page's entities ({\"Hero\": "
            + "\"Hero\"}: a part's name to an entity's name, path or guid). The pose is the "
            + "panel's preview: nothing is saved, and it goes back when the panel hides, the scene "
            + "saves (posed again after) or simulates. Refused while the panel holds unsaved edits "
            + "to another sequence. Returns {page, sequence, time}.",
            previewSchema.Build(), ToolAnnotations.Adjusts,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(PreviewSequence(context, arguments, outResult, out outError)));

        SchemaBuilder frameSchema = new SchemaBuilder();
        _ = frameSchema.Str("page", PageArgument);
        _ = frameSchema.Arr("entities", "string",
            "the entities to frame (default: the selection)");
        server.RegisterTool("viewport_frame",
            "Frame entities in a scene page's viewport, as the user's F (Scene > Frame Selection) "
            + "does: the editor camera stands back along its view until they all fit, and orbits "
            + "about their centre. `entities` names them (guids, names or slash paths; default: "
            + "the selection). What is framed is the box the scene measures each entity and "
            + "everything under it as (meshes, colliders), or a small box at an entity with "
            + "nothing to measure. Moves at once, so a viewport_screenshot after it shows the "
            + "framed view; returns the camera as viewport_camera_get does.",
            frameSchema.Build(), ToolAnnotations.Adjusts,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(FrameEntities(context, arguments, outResult, out outError)));

        SchemaBuilder shotSchema = new SchemaBuilder();
        _ = shotSchema.Str("page", PageArgument);
        _ = shotSchema.Str("path",
            "the PNG to write (default: a new file under <user-data>/screenshots)");
        McpPathPolicy allowed = server.Paths;
        server.RegisterTool("viewport_screenshot",
            "What a scene page's viewport renders, as a PNG file at the viewport's size: the scene "
            + "from the editor camera (viewport_camera_set moves it) with what the viewport draws "
            + "into its image - the grid, the entity markers, the selection's gizmo. The HUD over "
            + "the view (its chips, the stats, the view gizmo, the tool's status) and the panels "
            + "docked over the viewport are not in it: editor_screenshot shows them. Brings the "
            + "page to front (a hidden viewport never renders), waits for the next frame and the "
            + "GPU, then returns {page, path, width, height}; read the file. `path` is where to "
            + "write (an existing directory; default: "
            + "<user-data>/screenshots/<page>-<pid>-<n>.png). Gives up after ten seconds without a "
            + "rendered frame.",
            shotSchema.Build(), ToolAnnotations.ReadOnly,
            (ToolCall call, JsonValue arguments, JsonValue outResult, out string outError) =>
                Screenshot(context, allowed, call, arguments, outResult, out outError));

        // A timeline entry, as pie_run's (the pads' read by nothing in a scene view).
        SchemaBuilder entry = new SchemaBuilder();
        _ = entry.Number("at", "seconds since the run starts", true);
        _ = entry.Str("key", "a KeyCode case name");
        _ = entry.Str("mouseButton", "a MouseButton case name");
        _ = entry.Arr("mouseMove", "number", "[x, y] in the viewport's render pixels");
        _ = entry.Arr("wheel", "number", "[x, y]");
        _ = entry.Boolean("down", "pressed (default true) or let go");

        SchemaBuilder runSchema = new SchemaBuilder();
        _ = runSchema.Str("page", PageArgument);
        _ = runSchema.Number("duration", "seconds to run, up to 600", true);
        _ = runSchema.ObjectArr("input", entry,
            "the timeline: entries {at, key, down} | {at, mouseButton, down} | {at, mouseMove: "
            + "[x, y]} | {at, wheel: [x, y]}");
        _ = runSchema.Arr("screenshots", "number",
            "run seconds at which to write the viewport as a PNG");
        _ = runSchema.Str("screenshotDir", "an existing directory for the screenshots");
        server.RegisterTool("viewport_run",
            "Plays a device-level input timeline into a scene page's viewport for `duration` "
            + "seconds, as a user's hands would over it: the mouse in the viewport's render pixels "
            + "(the size viewport_screenshot reports; the answer's width and height), its buttons "
            + "and wheel, and keys as if the viewport had the focus. So the scene's tools act as "
            + "they do for a user: a brush paints along a drag (pick its tool first, action_execute "
            + "scene.tool.<id>), Shift + wheel sizes it, the select tool picks and the gizmo drags, "
            + "the camera orbits (Alt drag), flies (right drag, WASD) and zooms (wheel). The "
            + "timeline's entries are pie_run's: {at, key, down} | {at, mouseButton, down} | {at, "
            + "mouseMove: [x, y]} | {at, wheel: [x, y]}, `at` in seconds since the run starts, "
            + "`down` true by default. The user's own mouse and keys do not reach the viewport "
            + "meanwhile; what is held is let go when it ends. `screenshots` writes the viewport at "
            + "those times (in `screenshotDir`, an existing directory; default "
            + "<user-data>/screenshots). Brings the page to front. Returns {page, runTime, inputs, "
            + "width, height, screenshots: [{at, path}]}. Edits it makes are the page's, undone as "
            + "the user's are; nothing is saved.",
            runSchema.Build(), ToolAnnotations.Creates,
            (ToolCall call, JsonValue arguments, JsonValue outResult, out string outError) =>
                Run(context, allowed, call, arguments, outResult, out outError));
    }

    [RequiresUnreferencedCode("Reaches SceneMcpTools.WriteCamera, which reflects; see open question 6.")]
    private static bool SetCamera(EditorContext context, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        EditorPage? page = ResolveScenePage(context, arguments, out outError);
        if (page == null)
        {
            return false;
        }

        EditorCamera? camera = ((ISceneEditorPage)page).ViewportCamera;
        if (camera == null)
        {
            outError = $"page '{page.Title}' has no viewport";
            return false;
        }

        // Shape everything first: a refusal changes nothing.
        bool hasPosition = arguments.Has("position");
        bool hasLookAt = arguments.Has("lookAt");
        Float3 position = Float3.Zero;
        Float3 lookAt = Float3.Zero;
        if (hasPosition && !ReadFloat3(arguments.Get("position"), out position))
        {
            outError = "`position` takes [x, y, z]";
            return false;
        }

        if (hasLookAt && !ReadFloat3(arguments.Get("lookAt"), out lookAt))
        {
            outError = "`lookAt` takes [x, y, z]";
            return false;
        }

        JsonValue? yaw = arguments.Get("yawDegrees");
        JsonValue? pitch = arguments.Get("pitchDegrees");
        if (((yaw != null) && !yaw.IsNumber) || ((pitch != null) && !pitch.IsNumber))
        {
            outError = "`yawDegrees` and `pitchDegrees` take a number";
            return false;
        }

        JsonValue? orthographic = arguments.Get("orthographic");
        if ((orthographic != null) && !orthographic.IsBool)
        {
            outError = "`orthographic` takes true or false";
            return false;
        }

        JsonValue? orthoHeight = arguments.Get("orthoHeight");
        if ((orthoHeight != null) && (!orthoHeight.IsNumber || !(orthoHeight.AsNumber() > 0.0)))
        {
            outError = "`orthoHeight` takes a number above 0";
            return false;
        }

        if (hasPosition)
        {
            camera.Position = position;
        }

        if (yaw != null)
        {
            camera.Yaw = DegreesToRadians((float)yaw.AsNumber());
        }

        if (pitch != null)
        {
            // Short of the poles, as the mouse look is, so the up vector stays defined.
            camera.Pitch = System.Math.Clamp(DegreesToRadians((float)pitch.AsNumber()),
                -EditorCamera.PitchLimit, EditorCamera.PitchLimit);
        }

        if (hasLookAt)
        {
            camera.LookAt(lookAt);
        }

        if (orthographic != null)
        {
            camera.SetOrthographic(orthographic.AsBool());
        }

        if (orthoHeight != null)
        {
            // The height is what the field of view spans at the focus: zoom about it.
            Float3 focus = camera.Position + (camera.Forward * camera.FocusDistance);
            camera.FocusDistance = (float)orthoHeight.AsNumber()
                / (2.0f * System.MathF.Tan(0.5f * camera.FovY));
            camera.Position = focus - (camera.Forward * camera.FocusDistance);
        }

        WriteCamera(page, camera, outResult);
        return true;
    }

    private static bool PreviewSequence(EditorContext context, JsonValue arguments,
        JsonValue outResult, out string outError)
    {
        EditorPage? page = ResolveScenePage(context, arguments, out outError);
        if (page == null)
        {
            return false;
        }

        ISceneEditorPage scene = (ISceneEditorPage)page;
        string sequenceText = McpTools.ArgString(arguments, "sequence");
        if (!Guid.TryParse(sequenceText, out Guid sequence))
        {
            outError = "`sequence` is not a valid guid";
            return false;
        }

        SceneEditContext edit = scene.EditContext;
        List<string> parts = [];
        List<Guid> entities = [];
        JsonValue? cast = arguments.Get("cast");
        if ((cast != null) && cast.IsObject)
        {
            foreach (string part in cast.Keys)
            {
                string text = cast.Get(part)!.AsString();
                if (!Guid.TryParse(text, out Guid id))
                {
                    EntityHandle found = ComponentJson.FindEntity(edit.Scene, text);
                    if (!edit.Scene.IsValid(found))
                    {
                        outError = $"cast '{part}': no entity '{text}' in page '{page.Title}' (a "
                            + "guid, a name or a slash path)";
                        return false;
                    }

                    id = edit.Scene.GetEntityId(found);
                }

                parts.Add(part);
                entities.Add(id);
            }
        }

        float time = (float)(arguments.Get("time")?.AsNumber() ?? 0.0);

        System.Text.StringBuilder error = new System.Text.StringBuilder();
        if (!scene.PreviewSequence(sequence, [.. parts], [.. entities], time, error))
        {
            outError = error.ToString();
            return false;
        }

        outResult.Set("page", PageJson(page));
        outResult.Set("sequence", JsonValue.MakeString(sequenceText));
        outResult.Set("time", JsonValue.MakeNumber(time));
        return true;
    }

    [RequiresUnreferencedCode("Reaches SceneMcpTools.WriteCamera, which reflects; see open question 6.")]
    private static bool FrameEntities(EditorContext context, JsonValue arguments,
        JsonValue outResult, out string outError)
    {
        EditorPage? page = ResolveScenePage(context, arguments, out outError);
        if (page == null)
        {
            return false;
        }

        ISceneEditorPage scene = (ISceneEditorPage)page;
        EditorCamera? camera = scene.ViewportCamera;
        if (camera == null)
        {
            outError = $"page '{page.Title}' has no viewport";
            return false;
        }

        SceneEditContext edit = scene.EditContext;
        List<Guid> ids = [];
        JsonValue? named = arguments.Get("entities");
        if ((named != null) && named.IsArray)
        {
            for (int i = 0; i < named.Count; i++)
            {
                string text = named.At(i)!.AsString();
                if (!Guid.TryParse(text, out Guid id))
                {
                    EntityHandle found = ComponentJson.FindEntity(edit.Scene, text);
                    if (!edit.Scene.IsValid(found))
                    {
                        outError = $"no entity '{text}' in page '{page.Title}' (a guid, a name or "
                            + "a slash path; scene_read shows the scene's entities)";
                        return false;
                    }

                    id = edit.Scene.GetEntityId(found);
                }

                ids.Add(id);
            }
        }
        else
        {
            foreach (Guid id in edit.EntitySelection.Items)
            {
                ids.Add(id);
            }
        }

        if (ids.Count == 0)
        {
            outError = "nothing to frame: pass `entities`, or select some first (selection_set)";
            return false;
        }

        if (!scene.FrameEntities([.. ids], false))
        {
            outError = $"page '{page.Title}' could not frame those entities";
            return false;
        }

        WriteCamera(page, camera, outResult);
        return true;
    }

    /// viewport_screenshot: armed on the first call, re-entered each pump until the page reports
    /// the capture written. THE BEEF KEPT ITS PENDING STATE in an object given to RegisterTool; the
    /// port keeps it in the call's own State, as the editor's other waiting tools do.
    private static ToolOutcome Screenshot(EditorContext context, McpPathPolicy allowed,
        ToolCall call, JsonValue arguments, JsonValue outResult, out string outError)
    {
        outError = string.Empty;

        EditorPage? page = ResolveScenePage(context, arguments, out outError);
        if (page == null)
        {
            call.State = null;
            return ToolOutcome.Failed;
        }

        ISceneEditorPage scene = (ISceneEditorPage)page;
        if (call.State is CaptureWait wait)
        {
            // Re-entered: the same call, one pump later.
            ViewportCapture capture = scene.LastViewportCapture;
            wait.Pumps++;
            if (capture.State == ViewportCaptureState.Written)
            {
                outResult.Set("page", PageJson(page));
                outResult.Set("path", JsonValue.MakeString(capture.Path));
                outResult.Set("width", JsonValue.MakeNumber(capture.Width));
                outResult.Set("height", JsonValue.MakeNumber(capture.Height));
                call.State = null;
                return ToolOutcome.Answered;
            }

            if (capture.State == ViewportCaptureState.Failed)
            {
                call.State = null;
                outError = $"the capture of page '{page.Title}' failed (log_read, category "
                    + "Screenshot, says why)";
                return ToolOutcome.Failed;
            }

            if (wait.Pumps > CapturePumpLimit)
            {
                call.State = null;
                outError = $"page '{page.Title}' rendered no frame in ten seconds - is its "
                    + "viewport visible (an editor window minimised or hidden)?";
                return ToolOutcome.Failed;
            }

            return ToolOutcome.NotFinished;
        }

        if (scene.ViewportCamera == null)
        {
            outError = $"page '{page.Title}' has no viewport";
            return ToolOutcome.Failed;
        }

        // A given path only where the tools may write.
        if (!allowed.CheckArgument(arguments, "path", out _, out outError))
        {
            return ToolOutcome.Failed;
        }

        string path = McpTools.ArgString(arguments, "path");
        if ((path.Length == 0) && !NewScreenshotPath(page.Title, string.Empty, out path))
        {
            outError = "could not create <user-data>/screenshots";
            return ToolOutcome.Failed;
        }

        // To front: a background tab's viewport never renders.
        context.RevealPage(page);
        if (scene.RequestViewportCapture(path).IsError)
        {
            outError = $"page '{page.Title}' has no viewport";
            return ToolOutcome.Failed;
        }

        call.State = new CaptureWait();
        return ToolOutcome.NotFinished;
    }

    /// viewport_run: begun on the first call, re-entered each pump until its run time is up, taking
    /// its screenshots as their times come.
    private static ToolOutcome Run(EditorContext context, McpPathPolicy allowed, ToolCall call,
        JsonValue arguments, JsonValue outResult, out string outError)
    {
        outError = string.Empty;

        EditorPage? page = ResolveScenePage(context, arguments, out outError);
        if (page == null)
        {
            // Its page closed mid-run.
            call.State = null;
            return ToolOutcome.Failed;
        }

        ISceneEditorPage scene = (ISceneEditorPage)page;
        if (call.State is RunWait running)
        {
            return Advance(scene, page, call, running, outResult, out outError);
        }

        if (scene.ViewportCamera == null)
        {
            outError = $"page '{page.Title}' has no viewport";
            return ToolOutcome.Failed;
        }

        JsonValue? durationArg = arguments.Get("duration");
        if ((durationArg == null) || !durationArg.IsNumber || (durationArg.AsNumber() <= 0.0)
            || (durationArg.AsNumber() > RunLongest))
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"`duration` takes seconds, above 0 and at most {RunLongest}");
            return ToolOutcome.Failed;
        }

        double duration = durationArg.AsNumber();
        ScriptedInputSource source = new ScriptedInputSource();

        System.Text.StringBuilder error = new System.Text.StringBuilder();
        JsonValue? input = arguments.Get("input");
        if ((input != null) && !ScriptedInputJson.AddScriptedTimeline(input, duration, source,
            error))
        {
            outError = error.ToString();
            return ToolOutcome.Failed;
        }

        RunWait wait = new RunWait
        {
            Duration = duration,
        };

        JsonValue? times = arguments.Get("screenshots");
        for (int i = 0; (times != null) && times.IsArray && (i < times.Count); i++)
        {
            JsonValue at = times.At(i)!;
            if (!at.IsNumber || (at.AsNumber() < 0.0) || (at.AsNumber() > duration))
            {
                outError = $"screenshots[{i}]: a run second from 0 to the duration";
                return ToolOutcome.Failed;
            }

            wait.ShotTimes.Add(at.AsNumber());
        }

        wait.ShotTimes.Sort();

        // A given folder only where the tools may write.
        if (!allowed.CheckArgument(arguments, "screenshotDir", out _, out outError))
        {
            return ToolOutcome.Failed;
        }

        wait.ShotDir = McpTools.ArgString(arguments, "screenshotDir");
        if ((wait.ShotDir.Length == 0) && (wait.ShotTimes.Count > 0))
        {
            wait.ShotDir = CorePath.Join(SystemPaths.GetUserDataDirectory(), "screenshots");
            if (!FileSystem.CreateDirectory(wait.ShotDir))
            {
                outError = $"could not create '{wait.ShotDir}'";
                return ToolOutcome.Failed;
            }
        }

        wait.Inputs = source.Count;

        // To front: a background tab's viewport never renders or reads input.
        context.RevealPage(page);
        if (!scene.BeginScriptedInput(source))
        {
            outError = $"page '{page.Title}' has no viewport";
            return ToolOutcome.Failed;
        }

        call.State = wait;
        return ToolOutcome.NotFinished;
    }

    private static ToolOutcome Advance(ISceneEditorPage scene, EditorPage page, ToolCall call,
        RunWait running, JsonValue outResult, out string outError)
    {
        outError = string.Empty;
        running.Pumps++;

        double t = scene.ScriptedInputTime;
        if (running.Shooting)
        {
            ViewportCapture capture = scene.LastViewportCapture;
            if (capture.State == ViewportCaptureState.Pending)
            {
                return ToolOutcome.NotFinished;
            }

            if (capture.State == ViewportCaptureState.Failed)
            {
                scene.EndScriptedInput();
                call.State = null;
                outError = $"a screenshot of page '{page.Title}' failed (log_read, category "
                    + "Screenshot, says why)";
                return ToolOutcome.Failed;
            }

            JsonValue shot = JsonValue.MakeObject();
            shot.Set("at", JsonValue.MakeNumber(running.ShotAt));
            shot.Set("path", JsonValue.MakeString(capture.Path));
            running.Shots.Add(shot);
            running.Shooting = false;
        }

        if (t < 0.0)
        {
            // The run let go already (another took the viewport).
            return FinishRun(running, scene, page, call, running.Duration, outResult);
        }

        if ((running.NextShot < running.ShotTimes.Count)
            && (running.ShotTimes[running.NextShot] <= t))
        {
            if (NewScreenshotPath(page.Title, running.ShotDir, out string path)
                && scene.RequestViewportCapture(path).IsOk)
            {
                running.Shooting = true;
                running.ShotAt = t;
            }

            running.NextShot++;
            return ToolOutcome.NotFinished;
        }

        if ((t >= running.Duration) && (running.NextShot >= running.ShotTimes.Count))
        {
            return FinishRun(running, scene, page, call, t, outResult);
        }

        if (running.Pumps > RunPumpLimit)
        {
            scene.EndScriptedInput();
            call.State = null;
            outError = $"page '{page.Title}' stopped advancing the run - is its viewport visible?";
            return ToolOutcome.Failed;
        }

        return ToolOutcome.NotFinished;
    }

    /// A viewport_run's answer: what is held let go, the run's time, its inputs, the viewport's
    /// size and the screenshots written.
    private static ToolOutcome FinishRun(RunWait running, ISceneEditorPage scene, EditorPage page,
        ToolCall call, double at, JsonValue outResult)
    {
        scene.EndScriptedInput();
        outResult.Set("page", PageJson(page));
        outResult.Set("runTime", JsonValue.MakeNumber(at));
        outResult.Set("inputs", JsonValue.MakeNumber(running.Inputs));

        Float2 size = scene.ViewportPixels;
        outResult.Set("width", JsonValue.MakeNumber(size.X));
        outResult.Set("height", JsonValue.MakeNumber(size.Y));
        outResult.Set("screenshots", running.Shots);
        call.State = null;
        return ToolOutcome.Answered;
    }

    /// A new PNG path under `directory` (empty: the user data folder's screenshots), named after
    /// the page.
    private static bool NewScreenshotPath(string title, string directory, out string outPath)
    {
        outPath = string.Empty;

        string folder = directory;
        if (folder.Length == 0)
        {
            folder = CorePath.Join(SystemPaths.GetUserDataDirectory(), "screenshots");
        }

        if (!FileSystem.CreateDirectory(folder))
        {
            return false;
        }

        s_serial++;
        outPath = CorePath.Join(folder, string.Create(CultureInfo.InvariantCulture,
            $"{FileStemOf(title)}-{Environment.ProcessId}-{s_serial}.png"));
        return true;
    }

    /// A page title as a file stem: letters, digits, '-' and '_' kept, the rest '_'.
    private static string FileStemOf(string title)
    {
        System.Text.StringBuilder stem = new System.Text.StringBuilder();
        foreach (char c in title)
        {
            _ = stem.Append((char.IsAsciiLetterOrDigit(c) || (c == '-') || (c == '_'))
                ? c
                : '_');
        }

        return (stem.Length > 0) ? stem.ToString() : "page";
    }

    [RequiresUnreferencedCode("Reaches FieldJson.ValueJson, which reflects; see open question 6.")]
    private static void WriteCamera(EditorPage page, EditorCamera camera, JsonValue outResult)
    {
        outResult.Set("page", PageJson(page));
        outResult.Set("position", FieldJson.ValueJson(typeof(Float3), camera.Position));
        outResult.Set("yawDegrees", JsonValue.MakeNumber(RadiansToDegrees(camera.Yaw)));
        outResult.Set("pitchDegrees", JsonValue.MakeNumber(RadiansToDegrees(camera.Pitch)));
        outResult.Set("forward", FieldJson.ValueJson(typeof(Float3), camera.Forward));
        outResult.Set("focusDistance", JsonValue.MakeNumber(camera.FocusDistance));
        outResult.Set("orthographic", JsonValue.MakeBool(camera.Orthographic));
        outResult.Set("orthoHeight", JsonValue.MakeNumber(camera.OrthoHeight));
    }

    /// entity_inspect over a running PIE instance: `entity` by guid, name or path in the scene that
    /// game is in now.
    [RequiresUnreferencedCode("Reaches SceneMcpTools.EntityJson, which reflects; see open question 6.")]
    private static bool InspectPie(EditorContext context, JsonValue arguments,
        JsonValue outResult, out string outError)
    {
        System.Text.StringBuilder error = new System.Text.StringBuilder();
        IGameScenePage? pie = GameScenePages.Resolve(context, arguments, error);
        if (pie == null)
        {
            outError = error.ToString();
            return false;
        }

        outError = string.Empty;

        Diligent.Scenes.Scene? scene = pie.RunningScene;
        if (!pie.IsRunning || (scene == null))
        {
            outError = $"PIE instance '{pie.PieId}' is not running a scene (pie_state says where "
                + "it is)";
            return false;
        }

        JsonValue? entityArg = arguments.Get("entity");
        if ((entityArg == null) || !entityArg.IsString)
        {
            outError = "pass `entity` (a guid, a name or a slash path): a running game has no "
                + "selection";
            return false;
        }

        EntityHandle handle = ComponentJson.FindEntity(scene, entityArg.AsString());
        if (!scene.IsValid(handle))
        {
            outError = $"no entity '{entityArg.AsString()}' in PIE instance '{pie.PieId}''s scene "
                + $"'{scene.Name}'";
            return false;
        }

        outResult.Set("pie", JsonValue.MakeString(pie.PieId));
        outResult.Set("scene", JsonValue.MakeString(scene.Name));
        outResult.Set("entity", EntityJson(scene, handle, context.Behaviors));
        return true;
    }

    /// A Behavior component's behaviours: each one's class (its full type name, and whether the
    /// game registers it), whether it runs, and its property overrides by name (by hash, #n,
    /// when the class is not at hand to name them).
    ///
    /// THE BEEF ALSO READ THE LIVE VALUES of a running instance through its script runtime's
    /// property path. A behaviour is compiled C# here and its tunables are its own bindings, which
    /// the instance exposes as BehaviorProperties; what is authored is what this writes.
    [RequiresUnreferencedCode("Reaches ComponentJson.BehaviorJson, which reflects; see open question 6.")]
    private static JsonValue BehaviorsJson(BehaviorComponent component,
        Diligent.Scenes.Scene scene, BehaviorClassCatalog classes)
    {
        JsonValue list = JsonValue.MakeArray();
        if (component.Behaviors == null)
        {
            return list;
        }

        foreach (AttachedBehavior behavior in component.Behaviors)
        {
            JsonValue json = JsonValue.MakeObject();
            json.Set("class", JsonValue.MakeString(behavior.BehaviorClass));
            BehaviorClass? cooked = classes.Find(behavior.BehaviorClass);
            json.Set("registered", JsonValue.MakeBool(cooked != null));
            json.Set("enabled", JsonValue.MakeBool(behavior.Enabled));

            JsonValue properties = JsonValue.MakeObject();
            foreach (BehaviorPropertyOverride over in behavior.Overrides)
            {
                BehaviorPropertyDescriptor? desc = cooked?.FindProperty(over.Hash);
                string name = (desc != null)
                    ? desc.Name
                    : string.Create(CultureInfo.InvariantCulture, $"#{over.Hash}");

                // An enum's by its enumerator, as a component's is.
                int choice = desc?.Display.ChoiceValues.IndexOf(over.Value.AsInt()) ?? -1;
                properties.Set(name, (choice >= 0)
                    ? JsonValue.MakeString(desc!.Display.ChoiceNames[choice])
                    : ComponentJson.BehaviorJson(over.Value, scene));
            }

            json.Set("properties", properties);
            list.Add(json);
        }

        return list;
    }

    /// A guid argument, or nil for null or absent; false when it is neither.
    private static bool ReadGuidOrNull(JsonValue? value, out Guid outId)
    {
        outId = Guid.Empty;
        if ((value == null) || value.IsNull)
        {
            return true;
        }

        return value.IsString && Guid.TryParse(value.AsString(), out outId);
    }

    /// The page's selection as the agent sees it: the page, the entities in order (the first is the
    /// primary, the gizmo pivot), each with its name.
    private static void WriteSelection(EditorPage page, JsonValue outResult)
    {
        SceneEditContext edit = ((ISceneEditorPage)page).EditContext;
        JsonValue entities = JsonValue.MakeArray();
        foreach (Guid id in edit.EntitySelection.Items)
        {
            JsonValue entry = JsonValue.MakeObject();
            entry.Set("guid", JsonValue.MakeString(id.ToString("D")));

            EntityHandle handle = edit.Resolve(id);
            entry.Set("name", JsonValue.MakeString(edit.Scene.IsValid(handle)
                ? edit.Scene.GetEntityName(handle)
                : string.Empty));
            entities.Add(entry);
        }

        outResult.Set("page", PageJson(page));
        outResult.Set("primary", edit.EntitySelection.IsEmpty
            ? JsonValue.MakeNull()
            : JsonValue.MakeString(edit.EntitySelection.Primary.ToString("D")));
        outResult.Set("entities", entities);
    }

    private static void WriteSimulation(EditorPage page, JsonValue outResult)
    {
        outResult.Set("page", PageJson(page));
        outResult.Set("simulating",
            JsonValue.MakeBool(((ISceneEditorPage)page).IsSimulating));
    }

    /// One viewport_screenshot in flight, kept in the call's State.
    private sealed class CaptureWait
    {
        public int Pumps;
    }

    /// One viewport_run in flight, kept in the call's State.
    private sealed class RunWait
    {
        public double Duration;
        public int Inputs;
        public int NextShot;

        /// A capture asked for and not yet written.
        public bool Shooting;

        public double ShotAt;
        public string ShotDir = string.Empty;
        public int Pumps;

        public List<double> ShotTimes { get; } = [];

        /// The screenshots written so far, handed to the answer.
        public JsonValue Shots { get; } = JsonValue.MakeArray();
    }
}
