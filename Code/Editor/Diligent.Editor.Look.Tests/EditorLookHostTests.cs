using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Graphics;
using Diligent.Graphics.Null;
using Diligent.GUI;
using Diligent.RHI;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Shell;
using Diligent.Shell.Null;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Look.Tests;

/// The editor's look: the sheet a look makes from the editor's files, the density's sheet after the
/// editor's so its sizes win, the user's accent as an input after both, the user's theme overrides
/// last and again as they change; how its windows present; the look from the user's settings and
/// back into them. With no window or device the host opens nothing, and its registry makes the UI
/// preferences.
public class EditorLookHostTests
{
    [Fact]
    public void ALooksSheetIsTheEditorsThenItsDensitysThenTheUsersAccent()
    {
        string root = Scratch("scratch_editor_window");
        Write(root, "Editor/editor.css", ".frame { color: var(--text); }");
        Write(root, "Editor/density-compact.css", ":root { --row: 22px; }");
        Write(root, "Editor/density-comfortable.css", ":root { --row: 32px; }");

        EditorResources resources = new EditorResources(root);
        EditorLook look = new EditorLook();
        StringBuilder text = new StringBuilder();
        EditorLookHost.SheetFor(resources, look, text);

        string compact = text.ToString();
        int editor = compact.IndexOf(".frame", StringComparison.Ordinal);
        int density = compact.IndexOf("--row: 22px", StringComparison.Ordinal);
        int accent = compact.IndexOf("--accent-input: #2f6fdf", StringComparison.Ordinal);
        Assert.True(editor >= 0);
        Assert.True(editor < density);
        Assert.True(density < accent);
        Assert.DoesNotContain("--row: 32px", compact, StringComparison.Ordinal);

        look.Density = "comfortable";
        look.Accent = "#0f8a7e";
        StringBuilder second = new StringBuilder();
        EditorLookHost.SheetFor(resources, look, second);
        string comfortable = second.ToString();
        Assert.Contains("--row: 32px", comfortable, StringComparison.Ordinal);
        Assert.Contains("--accent-input: #0f8a7e", comfortable, StringComparison.Ordinal);
    }

    [Fact]
    public void TheUsersThemeOverridesComeLastSoTheyWinAndApplyAgainAsTheFileComesChangesAndGoes()
    {
        string root = Scratch("scratch_editor_window_theme");
        try
        {
            Write(root, "Editor/editor.css", ".frame { color: var(--text); }");
            Write(root, "Editor/density-compact.css", ":root { --row: 22px; }");

            EditorResources resources = new EditorResources(root);
            string folder = CorePath.Join(root, "user-theme");
            Assert.True(FileSystem.CreateDirectory(folder));

            // Empty, as on a first run.
            EditorResources theme = new EditorResources(folder);

            EditorLook look = new EditorLook();
            StringBuilder sheet = new StringBuilder();
            int applied = 0;
            using Effect reload = new Effect(() =>
            {
                resources.TrackChanges();
                theme.TrackChanges();
                _ = sheet.Clear();
                EditorLookHost.SheetFor(resources, look, theme, sheet);
                applied++;
            });

            Assert.Equal(1, applied);
            Assert.DoesNotContain("--surface: #000000", sheet.ToString(),
                StringComparison.Ordinal);

            Write(folder, EditorLookHost.ThemeOverridesPath,
                ":root { --surface: #000000; --accent-input: #ff0000; }");
            Assert.True(theme.Poll());
            Assert.Equal(2, applied);

            string text = sheet.ToString();
            int accent = text.IndexOf("--accent-input: #2f6fdf", StringComparison.Ordinal);
            int theirs = text.IndexOf("--accent-input: #ff0000", StringComparison.Ordinal);
            Assert.Contains("--surface: #000000", text, StringComparison.Ordinal);

            // After Preferences' inputs, so the user's own accent wins.
            Assert.True(accent >= 0);
            Assert.True(accent < theirs);

            Write(folder, EditorLookHost.ThemeOverridesPath, ":root { --surface: #101010; }");
            Assert.True(theme.Poll());
            Assert.Equal(3, applied);
            Assert.Contains("--surface: #101010", sheet.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("--surface: #000000", sheet.ToString(),
                StringComparison.Ordinal);

            Assert.True(FileSystem.DeleteFile(
                CorePath.Join(folder, EditorLookHost.ThemeOverridesPath)));
            Assert.True(theme.Poll());
            Assert.Equal(4, applied);

            // Removed: the editor's own look again.
            Assert.DoesNotContain("--surface: #101010", sheet.ToString(),
                StringComparison.Ordinal);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(root);
        }
    }

    [Fact]
    public void ItsWindowsPresentWithVsyncAndTwoImagesUntilPreferencesSaysOtherwise()
    {
        RenderWindowDesc desc = EditorLookHost.WindowDesc();
        Assert.Equal(2u, desc.BufferCount);
        Assert.Equal(PresentMode.Fifo, desc.PresentMode);
        Assert.Equal(RenderWindowDesc.Create().BufferCount, desc.BufferCount);

        // A floating panel's window is made in the mode the look has.
        Assert.Equal(PresentMode.Immediate,
            EditorLookHost.WindowDesc(PresentMode.Immediate).PresentMode);
    }

    [Fact]
    public void ThePresentModeFromTheUsersSettingsByNameVsyncForNoneOrAWrongOneAndBack()
    {
        EditorLook none = new EditorLook { PresentMode = PresentMode.Immediate };
        none.ReadFrom(null);
        Assert.Equal(PresentMode.Fifo, none.PresentMode);

        EditorUiSettings ui = new EditorUiSettings();

        // The default a settings file without the field reads as.
        Assert.Equal("vsync", ui.PresentMode);

        EditorLook look = new EditorLook();
        look.ReadFrom(ui);
        Assert.Equal(PresentMode.Fifo, look.PresentMode);
        ui.PresentMode = "mailbox";
        look.ReadFrom(ui);
        Assert.Equal(PresentMode.Mailbox, look.PresentMode);
        ui.PresentMode = "immediate";
        look.ReadFrom(ui);
        Assert.Equal(PresentMode.Immediate, look.PresentMode);

        // No such mode.
        ui.PresentMode = "turbo";
        look.ReadFrom(ui);
        Assert.Equal(PresentMode.Fifo, look.PresentMode);

        look.PresentMode = PresentMode.Mailbox;
        look.StoreInto(ui);
        Assert.Equal("mailbox", ui.PresentMode);

        // Not offered: kept as vsync.
        look.PresentMode = PresentMode.FifoRelaxed;
        look.StoreInto(ui);
        Assert.Equal("vsync", ui.PresentMode);
    }

    [Fact]
    public void APresentModeAppliesToEveryWindowAtOnceWithoutARestart()
    {
        NullShell shell = new NullShell();
        Result<GraphicsDevice> made = NullGraphics.CreateDevice(2);
        Assert.True(made.IsOk);
        using GraphicsDevice device = made.Value;

        Result<IWindow> second = shell.WindowManager!.CreateWindow(new WindowSettings());
        Assert.True(second.IsOk);

        Result<RenderWindow> mainMade = device.CreateRenderWindow(shell.MainWindow!,
            EditorLookHost.WindowDesc());
        Assert.True(mainMade.IsOk);
        using RenderWindow main = mainMade.Value;

        Result<RenderWindow> panelMade = device.CreateRenderWindow(second.Value,
            EditorLookHost.WindowDesc());
        Assert.True(panelMade.IsOk);
        using RenderWindow panel = panelMade.Value;

        RenderWindow?[] windows = [main, panel, null];

        Assert.Equal(0, EditorLookHost.PresentWindowsIn(windows, PresentMode.Immediate));
        Assert.Equal(PresentMode.Immediate, main.PresentMode);
        Assert.Equal(PresentMode.Immediate, panel.PresentMode);

        // Made again at once, not left for a restart.
        Assert.NotNull(main.Swap);

        Assert.Equal(0, EditorLookHost.PresentWindowsIn(windows, PresentMode.Fifo));
        Assert.Equal(PresentMode.Fifo, main.PresentMode);
        Assert.Equal(PresentMode.Fifo, panel.PresentMode);
    }

    [Fact]
    public void TheLookFromTheUsersSettingsTheDefaultsForWhatIsUnsetOrNamedWronglyAndBack()
    {
        // Read over: none's defaults replace what it had.
        EditorLook none = new EditorLook { Dark = false };
        none.ReadFrom(null);
        Assert.True(none.Dark);
        Assert.Equal("#2f6fdf", none.Accent);
        Assert.Equal("compact", none.Density);
        Assert.False(none.ReduceMotion);
        Assert.Equal(1.0f, none.UiScale);

        EditorUiSettings ui = new EditorUiSettings
        {
            Scheme = "light",
            Accent = "#0f8a7e",
            Density = "comfortable",
            ReduceMotion = true,

            // Past the range.
            UiScale = 9.0f,
        };

        EditorLook look = new EditorLook();
        look.ReadFrom(ui);
        Assert.False(look.Dark);
        Assert.Equal("#0f8a7e", look.Accent);
        Assert.Equal("comfortable", look.Density);
        Assert.True(look.ReduceMotion);
        Assert.Equal(EditorUiSettings.MaxUiScale, look.UiScale);

        // No colour, and no sheet.
        ui.Accent = "red";
        ui.Density = "roomy";
        look.ReadFrom(ui);
        Assert.Equal("#2f6fdf", look.Accent);
        Assert.Equal("compact", look.Density);

        // One digit short; not light: dark.
        ui.Accent = "#0f8a7";
        ui.Scheme = "sepia";
        look.ReadFrom(ui);
        Assert.Equal("#2f6fdf", look.Accent);
        Assert.True(look.Dark);

        // Either case.
        ui.Accent = "#0F8A7E";
        look.ReadFrom(ui);
        Assert.Equal("#0F8A7E", look.Accent);

        EditorUiSettings stored = new EditorUiSettings { AutoOrthographic = false };
        EditorLook chosen = new EditorLook
        {
            Dark = false,
            Accent = "#6d5bd8",
            Density = "default",
            ReduceMotion = true,
            UiScale = 1.25f,
        };

        chosen.StoreInto(stored);
        Assert.Equal("light", stored.Scheme);
        Assert.Equal("#6d5bd8", stored.Accent);
        Assert.Equal("default", stored.Density);
        Assert.True(stored.ReduceMotion);
        Assert.Equal(1.25f, stored.UiScale);

        // Kept.
        Assert.False(stored.AutoOrthographic);

        chosen.Dark = true;
        chosen.StoreInto(stored);
        Assert.Equal("dark", stored.Scheme);
    }


    [Fact]
    public void WithNoWindowOrDeviceItOpensNothingAndKeepsTheLookForLater()
    {
        HeadlessHost host = new HeadlessHost();
        using EditorLookHost look = new EditorLookHost();
        EditorLook wanted = new EditorLook { Density = "comfortable" };
        Assert.False(look.Open(host, new NativeFileSystem("unused"), "unused", wanted, string.Empty));
        Assert.False(look.IsOpen);
        Assert.Null(look.Host);
        Assert.Null(look.Root);
        Assert.Null(look.Resources);
        Assert.Null(look.LoadMarkup("Editor/Shell.xml"));
        Assert.False(look.LoadText(EditorLookHost.SheetPath, new StringBuilder()));
        look.Attach();
        look.Update(2.0f);
        look.LayOutChanges();

        // The look is kept for when it opens, as a copy.
        look.SetLook(wanted);
        Assert.Equal("comfortable", look.Look.Density);
        Assert.NotSame(wanted, look.Look);

        look.Close();

        // Again: nothing left to let go of.
        look.Close();
    }

    /// A section the store cannot make aborts every later load at it and drops the sections after.
    [Fact]
    public void ItsRegistryMakesTheUiPreferences()
    {
        SerializableRegistry registry = new SerializableRegistry();
        EditorLookSerializables.RegisterAll(registry);
        List<ulong> ids = [];
        registry.CopyIds(ids);
        Assert.NotEmpty(ids);
        foreach (ulong id in ids)
        {
            Assert.NotNull(registry.Create(id));
        }

        Assert.True(registry.IsRegistered(TypeId.Of(typeof(EditorUiSettings).FullName!)));
    }

    private static string Scratch(string name)
    {
        string path = CorePath.Join(FileSystem.CurrentDirectory, name);
        _ = FileSystem.RemoveDirectoryRecursive(path);
        Assert.True(FileSystem.CreateDirectory(path));
        return path;
    }

    /// Written through a mount, which makes the folders on the way.
    private static void Write(string root, string relative, string text) =>
        Assert.True(new NativeFileSystem(root).Save(relative,
            System.Text.Encoding.UTF8.GetBytes(text)).IsOk);


    /// No shell, no graphics, no windows: a headless run.
    private sealed class HeadlessHost : IApplicationHost
    {
        public SubsystemManager Subsystems { get; } = new SubsystemManager();

        public IShell? Shell => null;

        public GraphicsDevice? Graphics => null;

        public RenderWindow? MainRenderWindow => null;

        public RenderWindow? OpenWindow(WindowSettings windowSettings,
            RenderWindowDesc renderDesc) => null;

        public void CloseWindow(RenderWindow? window)
        {
        }

        public void RequestExit(int code = 0)
        {
        }
    }
}
