using System;
using Diligent.RHI;

namespace Diligent.Graphics;

/// How one window presents. The SAME descriptor the main window and every runtime window are
/// configured with, so there is one path rather than a special case.
///
/// `default` is NOT this, for the reason GraphicsDeviceDesc gives: it would ask for a zero buffer
/// swap chain in whatever format happens to be zero. Create is where the defaults live.
public struct RenderWindowDesc
{
    public TextureFormat Format;
    public PresentMode PresentMode;
    public uint BufferCount;

    /// Draw the picture turned for a display that presents turned (a phone held away from its
    /// natural orientation), so it has no turning to do: the frame says how
    /// (FrameContext.PreRotation) and whoever draws into the backbuffer must turn its picture.
    /// Off, the display turns it. Only a host that draws everything through the turn asks for it.
    public bool PreRotate;

    /// The Beef's defaults: an sRGB BGRA swap chain of two buffers, vsynced, drawn upright.
    public static RenderWindowDesc Create() => new RenderWindowDesc
    {
        Format = TextureFormat.BGRA8UnormSrgb,
        PresentMode = PresentMode.Fifo,
        BufferCount = 2,
        PreRotate = false,
    };
}

/// A present mode by the name settings files, command lines and scripts give it.
public readonly struct NamedPresentMode
{
    public NamedPresentMode(string name, PresentMode mode)
    {
        Name = name;
        Mode = mode;
    }

    public string Name { get; }

    public PresentMode Mode { get; }
}

public static class PresentModes
{
    /// The present modes offered by name, in their order: vsync first, the default. Mailbox and
    /// immediate do not wait for the display; a surface without the one asked for takes the other,
    /// then vsync.
    private static readonly NamedPresentMode[] NamedModes =
    [
        new NamedPresentMode("vsync", PresentMode.Fifo),
        new NamedPresentMode("mailbox", PresentMode.Mailbox),
        new NamedPresentMode("immediate", PresentMode.Immediate),
    ];

    /// The Beef exposed its `NamedPresentMode[3]` field directly; a C# array field would let a
    /// caller rewrite the table, so the array is private and this is the read-only view of it.
    public static ReadOnlySpan<NamedPresentMode> Named => NamedModes;

    /// The name of mode; vsync's for a mode not offered by name.
    public static string Name(PresentMode mode)
    {
        foreach (NamedPresentMode entry in NamedModes)
        {
            if (entry.Mode == mode)
            {
                return entry.Name;
            }
        }

        return NamedModes[0].Name;
    }

    /// The present mode named name; false when none has that name. Names are kept as written.
    public static bool Find(string name, out PresentMode outMode)
    {
        foreach (NamedPresentMode entry in NamedModes)
        {
            if (string.Equals(entry.Name, name, StringComparison.Ordinal))
            {
                outMode = entry.Mode;
                return true;
            }
        }

        outMode = PresentMode.Fifo;
        return false;
    }
}
