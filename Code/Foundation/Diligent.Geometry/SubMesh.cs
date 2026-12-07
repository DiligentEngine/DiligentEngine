namespace Diligent.Geometry;

/// A contiguous index range with its own material and topology.
public struct SubMesh
{
    public int StartIndex;
    public int IndexCount;
    public int MaterialIndex;
    /// Triangles is deliberately the ZERO enumerator, so a defaulted submesh draws triangles
    /// rather than whatever a reordered enum would put first. The Beef set it in a field
    /// initialiser; C# runs none for `default`, and this is what keeps the two agreeing.
    public PrimitiveType Primitive;

    public SubMesh(int startIndex, int indexCount, int materialIndex, PrimitiveType primitive)
    {
        StartIndex = startIndex;
        IndexCount = indexCount;
        MaterialIndex = materialIndex;
        Primitive = primitive;
    }
}
