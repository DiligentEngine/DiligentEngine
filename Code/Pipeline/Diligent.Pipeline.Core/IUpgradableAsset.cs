namespace Diligent.Pipeline.Core;

using Diligent.Core;
using Diligent.VFS;

/// An asset type whose older saves a host that writes sources (the editor, the MCP hosts) brings
/// up to date when a project opens, reading what it needs through the sources: a sprite atlas's
/// frames, once held only in the file it names. A cook never runs it, so a build writes no source;
/// the type's builder reads such an asset's old data in memory.
public interface IUpgradableAsset
{
    /// Names the upgrade. Once every asset of a project has it, the project's manifest keeps the
    /// name, so a later open reads none of them to ask.
    string UpgradeName { get; }

    /// Whether this asset, as read, was saved before the upgrade.
    bool NeedsUpgrade { get; }

    /// Brings the asset up to date, reading through `sources`; the caller writes it.
    Result Upgrade(IFileSystem sources);
}
