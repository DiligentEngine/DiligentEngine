using Diligent.RHI;

namespace Diligent.Materials;

/// Where a material instance is in the material table of the renderer that draws with it: its
/// values' rows, its effects' before its own constants, and its textures' shared group. The renderer's own bookkeeping, kept on the
/// instance so a draw finds it without a lookup.
public struct MaterialTableSlot
{
    /// Its first row (no row: all bits set), and how many it has.
    public uint Row = 0xFFFFFFFF;
    public uint RowCount = 0;

    /// Where its own constants begin: the row its draws carry.
    public uint ConstantsRow = 0;

    /// The MaterialInstance.Revision the rows and the group were made from.
    public uint Revision = 0;

    /// And the shader system's Changes.
    public ulong ShaderChanges = 0;

    /// Both were made, and the shader reads them.
    public bool Ready = false;

    /// And so does the program its depth and shadow draws run.
    public bool Depth = false;

    /// The threshold the built-in one cuts out at.
    public float Cutoff = 0.5f;

    public BindGroupHandle Textures = BindGroupHandle.Invalid;

    /// The renderer's number for how it draws, its values apart (none: all bits set).
    public uint Kind = 0xFFFFFFFF;

    public MaterialTableSlot()
    {
    }
}
