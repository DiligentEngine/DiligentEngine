using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.VG.Renderer;

/// What one slice's draws read: the projection, and the distance field parameters its fragment
/// shader needs for screen space antialiasing.
///
/// The distance field fields are ignored by the default pipeline, which is cheaper than a second
/// uniform buffer for the rare case.
[StructLayout(LayoutKind.Sequential)]
public struct VGUniforms
{
    public Float4x4 Projection = Float4x4.Identity();
    public float DistanceFieldPixelRange = 4.0f;
    public float DistanceFieldAtlasWidth = 512.0f;
    public float DistanceFieldAtlasHeight = 512.0f;

    /// 1: VGBlendSpace.Encoded, the shaders keep colours encoded.
    public float BlendSpace = 0.0f;

    /// The slice's first record among the frame's, for the unified pipeline alone.
    public uint RecordBase = 0;

    // To a sixteen byte boundary, which every backend's constant buffer rules want.
    private readonly uint m_pad0 = 0;
    private readonly uint m_pad1 = 0;
    private readonly uint m_pad2 = 0;

    public VGUniforms()
    {
    }
}
