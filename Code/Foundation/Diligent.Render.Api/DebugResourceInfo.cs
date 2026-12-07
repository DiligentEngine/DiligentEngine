namespace Diligent.Render;

/// One row of the renderer's "what can I look at" table.
///
/// The PREVIOUS frame's graph inventory, since the graph is rebuilt every frame under stable
/// names. A multisampled source is listed but cannot be blitted: its resolved twin is the one
/// to pick.
public sealed class DebugResourceInfo
{
    public DebugResourceInfo()
    {
    }

    public DebugResourceInfo(string name, uint width, uint height, byte samples, bool isDepth)
    {
        Name = name;
        Width = width;
        Height = height;
        Samples = samples;
        IsDepth = isDepth;
    }

    public string Name { get; set; } = string.Empty;

    public uint Width { get; set; }

    public uint Height { get; set; }

    public byte Samples { get; set; } = 1;

    public bool IsDepth { get; set; }

    public bool IsBlittable => Samples <= 1;
}
