using Diligent.Content;
using Diligent.VFS;

namespace Diligent.Pipeline.Core;

/// Where a creator makes its asset: the group the user picked, if any, the source database's root,
/// and the project's sources folder, where a file-backed asset writes its starter file. No editor:
/// a headless host creates through the same creators.
public struct AssetCreationContext
{
    /// The group the creation was asked for; null leaves the choice to the creator, which uses its
    /// default group under the root.
    public Group? Picked;

    public Group? Root;

    /// Absolute; empty when the host has no sources folder, which a file-backed creator refuses.
    public string SourcesRoot;

    /// Absolute; the project's Code/ folder, which a source name starting Code/ names. Empty: such
    /// a name is a folder under the sources.
    public string CodeRoot;

    /// The name asked for; empty lets the creator use its own ("Material", "InputMap"). A creator
    /// makes it unique in the group, so the caller that wants it EXACT (asset_create) refuses a
    /// taken name first.
    public string Name;

    /// The creator's folder under the root when nothing was picked (AssetCreator.DefaultGroup);
    /// empty is the root itself.
    public string DefaultGroup;

    public AssetCreationContext(Group? picked, Group? root, string sourcesRoot,
        string name = "", string defaultGroup = "", string codeRoot = "")
    {
        Picked = picked;
        Root = root;
        SourcesRoot = sourcesRoot;
        CodeRoot = codeRoot;
        Name = name;
        DefaultGroup = defaultGroup;
    }

    /// The picked group, else the default group under the root (made when missing), else the root.
    public Group? Target =>
        string.IsNullOrEmpty(DefaultGroup) ? (Picked ?? Root) : TargetOr(DefaultGroup);

    /// The file on disk a name under the sources (an asset's file name) is.
    public string FileOf(string sourcesName) =>
        SourcePath.FileOnDisk(SourcesRoot, CodeRoot, sourcesName);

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
