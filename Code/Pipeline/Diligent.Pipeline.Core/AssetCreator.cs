using System;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.VFS;

namespace Diligent.Pipeline.Core;

/// One way to make a new source asset from nothing (File > New in the editor, asset_create over
/// MCP): a fresh instance of `TypeName`, seeded with its defaults, under the context's group. A
/// creator does the writing and nothing else; what follows a creation (setting the default scene,
/// cooking, opening a page) is the host's.
public sealed class AssetCreator
{
    public AssetCreator(string label, string category, Type type,
        Func<AssetCreationContext, Instance?> run, bool setsDefaultScene = false)
    {
        ArgumentNullException.ThrowIfNull(type);

        Label = label;
        Category = category;
        TypeName = type.FullName ?? string.Empty;
        Run = run;
        SetsDefaultScene = setsDefaultScene;
    }

    public string Label { get; }

    /// Creators sharing a category land in a submenu of that name ("Primitives"); empty is a top
    /// level item.
    public string Category { get; }

    /// The created asset's type, full name: how a tool asks for "an input map" and how a host knows
    /// whether a builder cooks it.
    public string TypeName { get; }

    /// Only a document-like creation, a scene, becomes the project's default scene when none is
    /// set; the host applies it.
    public bool SetsDefaultScene { get; }

    /// Where a creation lands when no group was picked: this folder under the root, made when
    /// missing ("Materials"); empty is the root. Data rather than a choice inside Run, so a tool
    /// knows the group before creating (asset_create refuses a taken name there).
    public string DefaultGroup { get; private set; } = string.Empty;

    /// Answers the new instance, borrowed from its group; null on a failure (no root, a write
    /// refused). The Beef OWNED this delegate and deleted it; the runtime owns it here.
    public Func<AssetCreationContext, Instance?> Run { get; }

    /// The file a linked source asset named `name` in `target` takes, as a name under the sources:
    /// "&lt;name&gt;&lt;suffix&gt;" (the dotted extension, ".xml") in the target group's folder
    /// (under `under` when given: Code for a script, Code/&lt;group&gt;/), or the first free
    /// "&lt;name&gt;.2&lt;suffix&gt;", ".3" and on. Names are unique per group, not per folder, so
    /// a file already there (edited, or another asset's) may hold the name, and a creation never
    /// writes over it. False when `name` is not one plain file name.
    public static bool FreeSourceFileName(AssetCreationContext context, Group? target, string name,
        string suffix, out string outFileName, string under = "")
    {
        outFileName = string.Empty;
        if (!Path.IsPlainComponent(name))
        {
            return false;
        }

        string folder = (target != null) ? target.GetPath() : string.Empty;
        if (!string.IsNullOrEmpty(under))
        {
            folder = string.IsNullOrEmpty(folder) ? under : Path.Join(under, folder);
        }

        outFileName = Path.Join(folder, $"{name}{suffix}");
        string path = context.FileOf(outFileName);
        for (int n = 2; FileSystem.FileExists(path); n++)
        {
            outFileName = Path.Join(folder, $"{name}.{n}{suffix}");
            path = context.FileOf(outFileName);
        }

        return true;
    }

    /// A uniquely named instance of `type` in `group`, holding `asset` as written: the shape most
    /// creators are.
    public static Instance? CreateWritten(Group? group, string baseName, Type type,
        ISerializable asset)
    {
        ArgumentNullException.ThrowIfNull(type);

        if (group == null)
        {
            return null;
        }

        Instance? instance = group.CreateInstance(group.UniqueInstanceName(baseName),
            type.FullName ?? string.Empty);
        if (instance == null)
        {
            return null;
        }

        return instance.WriteObject(asset).IsOk ? instance : null;
    }

    /// Sets DefaultGroup, for a registration's one-liner:
    /// `new AssetCreator(...).Under("Materials")`.
    public AssetCreator Under(string group)
    {
        DefaultGroup = group;
        return this;
    }

    /// Runs the creator with its default group in the context: what every host calls. `sources` is
    /// the project's sources mount, its code folder laid in as Code/, where a script's file goes.
    public Instance? Create(Group? picked, Group? root, NativeFileSystem? sources,
        string name = "") =>
        Run(new AssetCreationContext(picked, root, sources, name, DefaultGroup));

    /// The group a creation lands in, WITHOUT making it: the picked group, else the default group
    /// if it exists, else the root; null when the default group does not exist yet (nothing in it
    /// can clash).
    public Group? TargetFor(Group? picked, Group? root)
    {
        if (picked != null)
        {
            return picked;
        }

        if (string.IsNullOrEmpty(DefaultGroup))
        {
            return root;
        }

        return root?.GetGroup(DefaultGroup);
    }
}
