using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Content;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;

namespace Diligent.Editor.App;

/// Registers the app-side settings section types; once at startup, before any store loads.
///
/// The Beef had a GENERATED `RegisterAll` over the `[Serializable]` sections in this namespace. Here
/// the registry is handed each section by name, as the rest of this port does: the generator writes
/// a type's id and version, not a sweep of a namespace, so the list is spelled out and a section
/// added without a line here fails its own round trip test rather than quietly not registering.
public static class EditorAppSerializables
{
    public static void RegisterEditorProjectSettingsTypes(SerializableRegistry? registry = null)
    {
        SerializableRegistry target = registry ?? GlobalSerializableRegistry.Current;
        target.Register(TypeId.Of(typeof(EditorFavoritesSettings).FullName!),
            static () => new EditorFavoritesSettings());
        target.Register(TypeId.Of(typeof(EditorOpenPagesSettings).FullName!),
            static () => new EditorOpenPagesSettings());
        target.Register(TypeId.Of(typeof(EditorAssetBrowserSettings).FullName!),
            static () => new EditorAssetBrowserSettings());
        target.Register(TypeId.Of(typeof(EditorDockLayoutSettings).FullName!),
            static () => new EditorDockLayoutSettings());
    }
}

/// The pinned asset guids (EditorContext favorites), a per-project section.
[Serialized(1)]
public sealed partial class EditorFavoritesSettings
{
    public List<Guid> Favorites = [];
}

/// The open page instance guids and the active one, a per-project section.
[Serialized(1)]
public sealed partial class EditorOpenPagesSettings
{
    public List<Guid> Pages = [];

    public Guid Active = Guid.Empty;
}

/// The asset browser's view mode, persisted so a project reopens in the last-used view.
/// Per-project beside the other editor-state sections: a view toggle is UI state, not a project
/// setting.
[Serialized(1)]
public sealed partial class EditorAssetBrowserSettings
{
    /// False is list, true is grid.
    public bool GridMode;

    /// The asset picker's own list or grid choice (AssetPickerWindow), apart from the browser's: a
    /// picker is often a narrower choice (one asset type), where tiles of thumbnails read
    /// differently.
    [Appended]
    public bool PickerGridMode;
}

/// What the asset browser's and the asset picker's filter field finds: a name, or a guid or its
/// start, typed or pasted. The matching is the editor's one filter (SearchFilter).
public static class AssetFilter
{
    /// Whether the filter finds `instance`, by name or by guid.
    public static bool Matches(Instance instance, string filter)
    {
        ArgumentNullException.ThrowIfNull(instance);
        return SearchFilter.NameOrGuidMatches(instance.Name, instance.Id, filter);
    }

    /// The guid the filter spells whole (all 32 digits; braces, case and dashes aside).
    public static bool AsGuid(string filter, out Guid outId) =>
        SearchFilter.FilterAsGuid(filter, out outId);
}

/// The Console's levels, a chip each: Debug holds the trace and debug lines, Error holds the
/// critical ones.
public enum LogBucket : byte
{
    Debug,
    Info,
    Warning,
    Error,
}

public static class LogBuckets
{
    public const int Count = 4;

    public static LogBucket Of(LogLevel level)
    {
        return level switch
        {
            LogLevel.Trace or LogLevel.Debug => LogBucket.Debug,
            LogLevel.Information => LogBucket.Info,
            LogLevel.Warning => LogBucket.Warning,
            _ => LogBucket.Error,
        };
    }
}

/// A row's label from its reflected property's name, as the scene inspector and the asset pages
/// write it.
public static class PropertyNames
{
    /// "castsShadows" to "Casts Shadows", "fovYRadians" to "Fov Y Radians", "IBL" stays.
    ///
    /// The Beef called this at COMPTIME for a generated label; C# has no comptime, so a label is
    /// built when the row is, which is once per inspector build rather than once per compile.
    public static string Prettify(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        StringBuilder built = new StringBuilder(name.Length + 8);
        bool previousLower = false;
        bool previousUpper = false;
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            bool upper = (c >= 'A') && (c <= 'Z');
            bool lower = (c >= 'a') && (c <= 'z');
            if ((i == 0) && lower)
            {
                c = (char)(c - ('a' - 'A'));
            }
            else if (upper)
            {
                bool nextLower = ((i + 1) < name.Length) && (name[i + 1] >= 'a')
                    && (name[i + 1] <= 'z');
                if (previousLower || (previousUpper && nextLower))
                {
                    _ = built.Append(' ');
                }
            }

            _ = built.Append(c);
            previousLower = lower;
            previousUpper = upper;
        }

        return built.ToString();
    }

    /// A component type's label: its [DisplayName], else the name minus "Component", prettified.
    public static string ComponentLabel(string typeName)
    {
        ArgumentNullException.ThrowIfNull(typeName);
        const string Suffix = "Component";
        string name = ((typeName.Length > Suffix.Length)
            && typeName.EndsWith(Suffix, StringComparison.Ordinal))
            ? typeName[..^Suffix.Length]
            : typeName;
        return Prettify(name);
    }
}
