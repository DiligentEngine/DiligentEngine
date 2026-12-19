using Diligent.Editor.Core;
using Diligent.Shell;
using Diligent.Shell.Null;
using Xunit;

using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.App.Tests;

/// The editor's main window between runs: a first run's place, and the place the user left it in
/// put back the next time.
public class EditorWindowPlaceTests
{
    private static readonly Screen[] Screens =
    [
        new Screen
        {
            Id = 1, Name = "screen", Width = 2560, Height = 1440, UsableWidth = 2560,
            UsableHeight = 1400, Scale = 1.0f, Primary = true,
        },
    ];

    private static NullWindow Window() => new NullWindow(1, WindowSettings.Create());

    [Fact]
    public void AFirstRunOpensMostOfTheScreenCentredAndMaximized()
    {
        SettingsStore store = new SettingsStore();
        NullWindow window = Window();
        EditorWindowPlace place = new EditorWindowPlace();
        place.Apply(window, EditorWindowPlace.Initial(store, Screens), true);
        Assert.Equal(2048u, window.Width);
        Assert.Equal(1120u, window.Height);
        Assert.Equal(256, window.X);
        Assert.Equal(140, window.Y);
        Assert.True(window.IsMaximized);
    }

    [Fact]
    public void ThePlaceTheUserLeavesComesBackTheNextRun()
    {
        SettingsStore store = new SettingsStore();
        NullWindow first = Window();
        EditorWindowPlace place = new EditorWindowPlace();
        place.Apply(first, EditorWindowPlace.Initial(store, Screens), true);

        // Restored from maximized, moved and sized by the user, then maximized again: the size it
        // returns to is the one it had before.
        first.SetMaximized(false);
        first.SetSize(1200, 700);
        first.SetPosition(300, 200);
        place.Observe(first, true);
        first.SetMaximized(true);
        first.SetSize(2560, 1400);
        first.SetPosition(0, 0);
        place.Observe(first, true);

        // Minimized, it says nothing.
        first.SetMinimized(true);
        first.SetMaximized(false);
        place.Observe(first, true);
        Assert.True(place.Remember(store));
        Assert.False(place.Remember(store)); // the store holds it already

        NullWindow next = Window();
        new EditorWindowPlace().Apply(next, EditorWindowPlace.Initial(store, Screens), true);
        Assert.Equal(1200u, next.Width);
        Assert.Equal(700u, next.Height);
        Assert.Equal(300, next.X);
        Assert.Equal(200, next.Y);
        Assert.True(next.IsMaximized);
    }

    [Fact]
    public void WhereTheSystemPlacesWindowsOnlyTheSizeAndTheMaximizeComeBack()
    {
        SettingsStore store = new SettingsStore();
        EditorWindowSettings section = store.Section<EditorWindowSettings>();
        section.X = 5000;
        section.Y = 5000;
        section.Width = 1000;
        section.Height = 600;
        section.Positioned = false;

        WindowPlacement placed = EditorWindowPlace.Initial(store, Screens);
        Assert.False(placed.Positioned);
        Assert.Equal(1000u, placed.Width);
        Assert.False(placed.Maximized);

        NullWindow window = Window();
        window.SetPosition(10, 20);
        new EditorWindowPlace().Apply(window, placed, false);
        Assert.Equal(10, window.X); // not moved
        Assert.Equal(1000u, window.Width);
    }

    [Fact]
    public void AWindowTheEditorDidNotPlaceIsNotRemembered()
    {
        SettingsStore store = new SettingsStore();
        EditorWindowPlace place = new EditorWindowPlace();
        place.Observe(Window(), true);
        Assert.False(place.Remember(store));
        Assert.Null(store.Find<EditorWindowSettings>());
    }
}
