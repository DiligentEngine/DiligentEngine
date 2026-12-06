namespace Diligent.RHI;

/// One vertex attribute within a buffer layout.
public struct VertexAttribute
{
    public VertexFormat Format = VertexFormat.Float32;

    /// Bytes from the start of the vertex.
    public uint Offset = 0;

    /// The location the shader declares for it.
    public uint ShaderLocation = 0;

    public VertexAttribute()
    {
    }

    public VertexAttribute(VertexFormat format, uint offset, uint shaderLocation)
    {
        Format = format;
        Offset = offset;
        ShaderLocation = shaderLocation;
    }
}
