using Xunit;

namespace Diligent.Shell.Tests;

/// Where a main window goes: a first run's share of the primary screen, centred and maximized, and
/// a remembered place brought back onto the screens there are.
public class WindowPlacementTests
{
    private static Screen Make(int x, int y, uint width, uint height, uint taskbar, bool primary) =>
        new Screen
        {
            Id = 1,
            Name = "screen",
            X = x,
            Y = y,
            Width = width,
            Height = height,
            UsableX = x,
            UsableY = y,
            UsableWidth = width,
            UsableHeight = height - taskbar,
            Scale = 1.0f,
            Primary = primary,
        };

    [Fact]
    public void AFirstRunTakesMostOfThePrimaryScreensUsableRoomCentredAndMaximized()
    {
        Screen[] screens = [Make(-1920, 0, 1920, 1080, 0, false), Make(0, 0, 2560, 1440, 40, true)];
        WindowPlacement place = WindowPlacement.FirstRun(screens, 1600, 900);
        Assert.Equal(2048u, place.Width); // 80% of 2560
        Assert.Equal(1120u, place.Height); // 80% of the 1400 the taskbar leaves
        Assert.Equal(256, place.X);
        Assert.Equal(140, place.Y);
        Assert.True(place.Positioned);
        Assert.True(place.Maximized);
    }

    [Fact]
    public void WithNoScreensAFirstRunTakesTheFallbackSizeWhereTheSystemPutsIt()
    {
        WindowPlacement place = WindowPlacement.FirstRun([], 1600, 900);
        Assert.Equal(1600u, place.Width);
        Assert.Equal(900u, place.Height);
        Assert.False(place.Positioned);
        Assert.True(place.Maximized);
    }

    [Fact]
    public void ASavedPlaceOnAScreenComesBackAsItWas()
    {
        Screen[] screens = [Make(0, 0, 2560, 1440, 40, true), Make(2560, 0, 1920, 1080, 0, false)];
        WindowPlacement saved = new WindowPlacement
        {
            X = 2700, Y = 100, Width = 1200, Height = 800, Positioned = true, Maximized = false,
        };
        WindowPlacement placed = WindowPlacement.OntoScreens(saved, screens);
        Assert.Equal(saved.X, placed.X);
        Assert.Equal(saved.Y, placed.Y);
        Assert.Equal(saved.Width, placed.Width);
        Assert.Equal(saved.Height, placed.Height);
        Assert.False(placed.Maximized);
    }

    [Fact]
    public void ASavedPlacePartlyOffItsScreenIsMovedAndShrunkInsideIt()
    {
        Screen[] screens = [Make(0, 0, 1920, 1080, 40, true)];
        WindowPlacement saved = new WindowPlacement
        {
            X = 1500, Y = -50, Width = 2400, Height = 900, Positioned = true,
        };
        WindowPlacement placed = WindowPlacement.OntoScreens(saved, screens);
        Assert.Equal(1920u, placed.Width);
        Assert.Equal(900u, placed.Height);
        Assert.Equal(0, placed.X);
        Assert.Equal(0, placed.Y);
    }

    [Fact]
    public void ASavedPlaceOnAScreenNoLongerThereTakesTheFirstRunsPlaceAndKeepsItsMaximize()
    {
        Screen[] screens = [Make(0, 0, 1920, 1080, 0, true)];
        WindowPlacement saved = new WindowPlacement
        {
            X = 3000, Y = 200, Width = 1200, Height = 800, Positioned = true, Maximized = false,
        };
        WindowPlacement placed = WindowPlacement.OntoScreens(saved, screens);
        Assert.Equal(1536u, placed.Width);
        Assert.Equal(864u, placed.Height);
        Assert.Equal(192, placed.X);
        Assert.Equal(108, placed.Y);
        Assert.False(placed.Maximized);
    }
}
