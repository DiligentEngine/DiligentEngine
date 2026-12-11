namespace Diligent.Textures.Compression;

/// The compression the asset asked for, as authored.
///
/// The Beef marked it [Scriptable] and reflected its static fields so an import setting could be
/// offered and set by case name; the script surface went with the no-scripting decision, and
/// `Enum.GetNames` answers the rest.
public enum CompressionChoice : byte
{
    /// Whatever the policy picks.
    Default,

    /// Force uncompressed, which is the escape hatch.
    None,

    /// Force the high quality format and high encoder effort.
    Quality,
}
