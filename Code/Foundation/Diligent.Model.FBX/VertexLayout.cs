namespace Diligent.Model.FBX;

/// Where each attribute sits in a vertex, and which of them the source mesh actually has.
///
/// Passed around rather than recomputed, because building a vertex needs all of it and the offsets
/// are decided once per mesh.
internal struct VertexLayout
{
    public int Stride;
    public int PositionOffset;
    public int NormalOffset;
    public int TexCoordOffset;
    public int ColorOffset;
    public int TangentOffset;
    public int JointsOffset;
    public int WeightsOffset;

    /// The slots exist whatever the source has; these say whether there is anything to put in
    /// them, or whether the neutral default applies.
    public bool IsSkinned;
    public bool HasUv;
    public bool HasTangent;
    public bool HasColor;
}
