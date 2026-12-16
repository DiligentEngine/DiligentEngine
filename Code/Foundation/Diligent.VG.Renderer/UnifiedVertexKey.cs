using System.Runtime.InteropServices;

namespace Diligent.VG.Renderer;

/// How one vertex's draw is shaded by the unified pipeline: a second vertex stream beside
/// VGRenderVertex, which vg_unified.vs hands flat to vg_unified.ps.
///
/// `State` holds the mode in bits 0 to 2, the texture slot in bits 3 to 5 and the clip's record
/// from bit 8. `Box` is an analytic box's first record.
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct UnifiedVertexKey(uint State, uint Box)
{
    /// The stride the vertex layout declares.
    public const int SizeInBytes = 8;

    /// The texture slot that samples nothing: white.
    public const uint NoTexture = 4;

    // The modes, as vg_unified.ps names them.
    public const uint Texture = 0;
    public const uint DistanceField = 1;
    public const uint Premultiplied = 2;
    public const uint Shadow = 3;
    public const uint AnalyticBox = 4;

    /// A vertex no unified draw has claimed yet.
    public static readonly UnifiedVertexKey None = new UnifiedVertexKey(uint.MaxValue, 0);

    public static UnifiedVertexKey For(uint mode, uint slot, uint clipRecord, uint box) =>
        new UnifiedVertexKey(mode | (slot << 3) | (clipRecord << 8), box);
}
