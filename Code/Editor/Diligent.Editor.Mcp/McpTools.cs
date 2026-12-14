using System;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Json;
using Diligent.Pipeline.Core;
using Diligent.Scenes.Resource;

namespace Diligent.Editor.Mcp;

/// The small helpers every editor tool shares: argument reads, the guid spelling, the group walk,
/// the two document type names, and the refusal an agent sees for a tool that needs a project when
/// none is open.
public static class McpTools
{
    public const string NoProject = "no project is open (call project_open first)";

    /// The content database type names of the two scene documents.
    public static readonly string SceneDocument = typeof(SceneDocument).FullName!;

    public static readonly string PrefabDocument = typeof(PrefabDocument).FullName!;

    /// A string argument, or empty when absent. The schema accepted the call already, so a missing
    /// optional field is simply not there.
    public static string ArgString(JsonValue arguments, string key)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        JsonValue? value = arguments.Get(key);
        return ((value != null) && value.IsString) ? value.AsString() : string.Empty;
    }

    public static bool ArgBool(JsonValue arguments, string key, bool fallback = false)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        JsonValue? value = arguments.Get(key);
        return ((value != null) && value.IsBool) ? value.AsBool() : fallback;
    }

    public static double ArgNumber(JsonValue arguments, string key, double fallback = 0)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        JsonValue? value = arguments.Get(key);
        return ((value != null) && value.IsNumber) ? value.AsNumber() : fallback;
    }

    /// A Guid as its canonical 36 character string.
    public static JsonValue GuidToJson(Guid id) =>
        JsonValue.MakeString(id.ToString("D", CultureInfo.InvariantCulture));

    /// Parses a guid argument, appending the refusal to outError when it is not one.
    public static bool ParseGuid(string text, StringBuilder outError, out Guid id)
    {
        ArgumentNullException.ThrowIfNull(outError);
        if (Guid.TryParse(text, out id))
        {
            return true;
        }

        id = Guid.Empty;
        _ = outError.Append(CultureInfo.InvariantCulture, $"invalid guid '{text}'");
        return false;
    }

    /// {guid, name, type} for an instance.
    public static JsonValue InstanceToJson(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        JsonValue entry = JsonValue.MakeObject();
        entry.Set("guid", GuidToJson(instance.Id));
        entry.Set("name", JsonValue.MakeString(instance.Name));
        entry.Set("type", JsonValue.MakeString(instance.TypeName));
        return entry;
    }

    /// The plugin whose content holds `group` (the linked group it is in, Plugins/&lt;id&gt;, names
    /// it), or empty for the project's own.
    public static string ContentPlugin(Group group)
    {
        for (Group? at = group; at != null; at = at.Parent)
        {
            if (at.Database.IsLinked(at))
            {
                return at.Name;
            }
        }

        return string.Empty;
    }

    /// A plugin's record says so: `plugin` (its id) and `readOnly` when nothing may change it.
    public static void SetContentPlugin(Instance instance, JsonValue entry)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(entry);
        string plugin = ContentPlugin(instance.OwningGroup);
        if (plugin.Length == 0)
        {
            return;
        }

        entry.Set("plugin", JsonValue.MakeString(plugin));
        entry.Set("readOnly", JsonValue.MakeBool(
            instance.OwningGroup.Database.IsReadOnly(instance.OwningGroup)));
    }

    /// Walks, creating as needed, a slash joined group path under `root` and returns the leaf; an
    /// empty path is the root itself.
    public static Group ResolveGroupPath(Group root, string path)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(path);
        Group group = root;
        foreach (string part in path.Split('/'))
        {
            if (part.Length > 0)
            {
                group = group.CreateGroup(part);
            }
        }

        return group;
    }

    /// The slash joined path of a group, empty at the root.
    public static string GroupPath(Group? group)
    {
        if ((group == null) || (group.Parent == null))
        {
            return string.Empty;
        }

        string parent = GroupPath(group.Parent);
        return (parent.Length > 0) ? $"{parent}/{group.Name}" : group.Name;
    }

    /// Reads a whole stream as text. THE CALLER OWNS the stream still.
    public static bool ReadAllText(IStream stream, out string text)
    {
        ArgumentNullException.ThrowIfNull(stream);
        text = string.Empty;
        int size = (int)stream.Size();
        if (size <= 0)
        {
            return true;
        }

        byte[] bytes = new byte[size];
        if (stream.Read(bytes) != size)
        {
            return false;
        }

        text = Encoding.UTF8.GetString(bytes);
        return true;
    }

    /// The instance's stored scene stream as text, false when it has none.
    public static bool ReadSceneStream(Instance instance, out string xml)
    {
        ArgumentNullException.ThrowIfNull(instance);
        xml = string.Empty;
        IStream? stream = instance.ReadData(SceneStorage.StreamName);
        if (stream == null)
        {
            return false;
        }

        try
        {
            return ReadAllText(stream, out xml);
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }

    /// The read envelope as a pipeline Asset, or null.
    ///
    /// THE BEEF CAST THROUGH `Internal.UnsafeCastToObject` to get from its interface reference to
    /// the class; a C# interface reference IS the object, so this is one pattern match.
    public static Asset? AsAsset(ISerializable? value) => value as Asset;

    public static bool IsSceneDocument(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        return instance.TypeName == SceneDocument;
    }

    public static bool IsPrefabDocument(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        return instance.TypeName == PrefabDocument;
    }
}
