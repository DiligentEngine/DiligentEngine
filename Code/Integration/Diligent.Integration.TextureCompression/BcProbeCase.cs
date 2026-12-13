using Diligent.RHI;

namespace Diligent.Integration.TextureCompression;

/// One format to encode, the colour to put through it, and the channel it must come back
/// dominant in.
internal readonly struct BcProbeCase
{
    public BcProbeCase(string name, TextureFormat format, byte r, byte g, byte b, int dominant)
    {
        Name = name;
        Format = format;
        R = r;
        G = g;
        B = b;
        Dominant = dominant;
    }

    public string Name { get; }

    public TextureFormat Format { get; }

    public byte R { get; }

    public byte G { get; }

    public byte B { get; }

    /// Nought is red, one is green, two is blue.
    public int Dominant { get; }
}
