namespace Diligent.Shell;

/// One image of a window's icon: tightly packed 8 bit RGBA rows, Width x Height. The Beef took a
/// borrowed `uint8*`; this takes the memory as a span's worth of bytes, so a caller cannot hand
/// over a pointer whose length nobody knows.
public readonly struct WindowIconImage
{
    public readonly System.ReadOnlyMemory<byte> Rgba;
    public readonly uint Width;
    public readonly uint Height;

    public WindowIconImage(System.ReadOnlyMemory<byte> rgba, uint width, uint height)
    {
        Rgba = rgba;
        Width = width;
        Height = height;
    }
}
