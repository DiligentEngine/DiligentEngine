using Diligent.Content;
using Diligent.VFS;

namespace Diligent.Pipeline.Core;

/// The source groups the pipeline names.
public static class SourceGroups
{
    /// The top-level folder of the sources that holds code (scripts, script projects):
    /// Code/Weapon.cs is a script's file. A project lays its own code folder there
    /// (NativeFileSystem.MapFolder).
    public const string Code = "Code";
}

/// Where a creator makes its asset: the group the user picked, if any, the source database's root,
/// and the project's sources mount, where a file-backed asset writes its starter file. No editor: a
/// headless host creates through the same creators.
public struct AssetCreationContext
{
    /// The group the creation was asked for; null leaves the choice to the creator, which uses its
    /// default group under the root.
    public Group? Picked;

    public Group? Root;

    /// The project's sources, its code folder laid in as Code/ (SourceGroups.Code); null when the
    /// host has none, which a file-backed creator refuses. Borrowed.
    public NativeFileSystem? Sources;

    /// The name asked for; empty lets the creator use its own ("Material", "InputMap"). A creator
    /// makes it unique in the group, so the caller that wants it EXACT (asset_create) refuses a
    /// taken name first.
    public string Name;

    /// The creator's folder under the root when nothing was picked (AssetCreator.DefaultGroup);
    /// empty is the root itself.
    public string DefaultGroup;

    public AssetCreationContext(Group? picked, Group? root, NativeFileSystem? sources,
        string name = "", string defaultGroup = "")
    {
        Picked = picked;
        Root = root;
        Sources = sources;
        Name = name;
        DefaultGroup = defaultGroup;
    }

    /// The picked group, else the default group under the root (made when missing), else the root.
    public Group? Target =>
        string.IsNullOrEmpty(DefaultGroup) ? (Picked ?? Root) : TargetOr(DefaultGroup);

    /// The file on disk a name under the sources (an asset's file name) is. Empty with no mount.
    public string FileOf(string sourcesName) =>
        (Sources != null) ? Sources.FullPath(sourcesName) : string.Empty;

    /// The name asked for, else the creator's `fallback`.
    public string NameOr(string fallback) => string.IsNullOrEmpty(Name) ? fallback : Name;

    /// The picked group, else `name` under the root, made when missing: a material lands in
    /// Materials/ unless the user chose where.
    public Group? TargetOr(string name)
    {
        if (Picked != null)
        {
            return Picked;
        }

        if (Root == null)
        {
            return null;
        }

        return Root.GetGroup(name) ?? Root.CreateGroup(name);
    }
}
