using System;

namespace Diligent.Shell;

/// Where a window goes and how big it is, in the global frame windows are placed in: what an
/// application remembers of its main window between runs and puts back. Width and Height are the
/// window's size when not maximized, the size it returns to.
public struct WindowPlacement
{
    /// The share of a screen's usable room a window takes on a first run.
    public const float FirstRunShare = 0.8f;

    public int X;
    public int Y;
    public uint Width;
    public uint Height;

    /// False: the system places the window (no screens are known).
    public bool Positioned;

    public bool Maximized;

    /// A first run's place: FirstRunShare of the primary screen's usable room (the first screen
    /// with none primary), centred in it, and maximized. With no screens, `fallbackWidth` x
    /// `fallbackHeight` where the system puts it.
    public static WindowPlacement FirstRun(ReadOnlySpan<Screen> screens, uint fallbackWidth,
        uint fallbackHeight)
    {
        int index = PrimaryIndex(screens);
        if (index < 0)
        {
            return new WindowPlacement
            {
                Width = fallbackWidth,
                Height = fallbackHeight,
                Maximized = true,
            };
        }

        Screen screen = screens[index];
        uint width = Math.Max(1u, (uint)(screen.UsableWidth * FirstRunShare));
        uint height = Math.Max(1u, (uint)(screen.UsableHeight * FirstRunShare));
        return new WindowPlacement
        {
            X = screen.UsableX + (int)((screen.UsableWidth - width) / 2),
            Y = screen.UsableY + (int)((screen.UsableHeight - height) / 2),
            Width = width,
            Height = height,
            Positioned = true,
            Maximized = true,
        };
    }

    /// `saved` brought onto the screens there are now: on the screen it overlaps most, made no
    /// larger than that screen's usable room and moved inside it. A place on no screen there is
    /// (one since unplugged) takes the first run's place, keeping whether it was maximized. With
    /// no screens known, the saved size where the system puts it.
    public static WindowPlacement OntoScreens(WindowPlacement saved, ReadOnlySpan<Screen> screens)
    {
        if (screens.IsEmpty)
        {
            saved.Positioned = false;
            return saved;
        }

        int best = -1;
        long bestArea = 0;
        for (int i = 0; i < screens.Length; i++)
        {
            long area = Overlap(saved, screens[i]);
            if (area > bestArea)
            {
                bestArea = area;
                best = i;
            }
        }

        if (best < 0)
        {
            WindowPlacement fresh = FirstRun(screens, saved.Width, saved.Height);
            fresh.Maximized = saved.Maximized;
            return fresh;
        }

        Screen screen = screens[best];
        WindowPlacement placed = saved;
        placed.Width = Math.Clamp(saved.Width, 1u, Math.Max(1u, screen.UsableWidth));
        placed.Height = Math.Clamp(saved.Height, 1u, Math.Max(1u, screen.UsableHeight));
        placed.X = Math.Clamp(saved.X, screen.UsableX,
            screen.UsableX + (int)(screen.UsableWidth - placed.Width));
        placed.Y = Math.Clamp(saved.Y, screen.UsableY,
            screen.UsableY + (int)(screen.UsableHeight - placed.Height));
        placed.Positioned = true;
        return placed;
    }

    private static int PrimaryIndex(ReadOnlySpan<Screen> screens)
    {
        for (int i = 0; i < screens.Length; i++)
        {
            if (screens[i].Primary)
            {
                return i;
            }
        }

        return screens.IsEmpty ? -1 : 0;
    }

    private static long Overlap(WindowPlacement place, Screen screen)
    {
        long left = Math.Max(place.X, screen.UsableX);
        long top = Math.Max(place.Y, screen.UsableY);
        long right = Math.Min((long)place.X + place.Width, (long)screen.UsableX + screen.UsableWidth);
        long bottom = Math.Min((long)place.Y + place.Height, (long)screen.UsableY + screen.UsableHeight);
        return ((right > left) && (bottom > top)) ? (right - left) * (bottom - top) : 0;
    }
}
