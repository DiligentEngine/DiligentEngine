using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Render;

/// The build parameters, laid out exactly as the compute kernel's buffer reads them.
///
/// The scalars are grouped into whole vectors and the matrices follow, because the layout is
/// the shader's rather than ours: a field moved for tidiness would be read as another.
[StructLayout(LayoutKind.Sequential)]
public struct ClusterBuildParams
{
    public uint GridX = 0;
    public uint GridY = 0;
    public uint SliceCount = 0;
    public uint TileSize = 0;

    public float NearZ = 0.0f;
    public float FarZ = 0.0f;
    public float LogScale = 0.0f;
    public float LogBias = 0.0f;

    public uint LightCount = 0;
    public uint LightOffset = 0;

    /// Non zero for an orthographic view: the kernel unprojects tile corners without the depth
    /// scale, since an orthographic tile keeps its width.
    public uint Orthographic = 0;

    /// A cluster's average share of the light index list: its group's region is 64 times this.
    public uint SlotsPerCluster = 0;

    public Float4x4 ViewMatrix = Float4x4.Identity();
    public Float4x4 InverseProjection = Float4x4.Identity();

    public ClusterBuildParams()
    {
    }
}
