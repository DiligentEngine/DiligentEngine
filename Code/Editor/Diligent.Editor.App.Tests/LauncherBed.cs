using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.GUI;
using Diligent.Image.IO;
using Diligent.Shell;
using Xunit;
using Button = Diligent.GUI.Button;
using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.App.Tests;

/// The shell's dialogs as a case drives them: what Show in Folder was asked to show, and the one
/// path a file or folder dialog answers (none: cancelled), at once as the null shell does.
internal sealed class LauncherDialogs : IDialogService
{
    internal List<string> Shown { get; } = [];

    /// What the next file or folder dialog answers; empty cancels.
    internal string Answer { get; set; } = string.Empty;

    internal int Asked { get; private set; }

    public void ShowOpenFile(Action<string[]> callback, ReadOnlySpan<FileFilter> filters,
        string defaultPath, bool allowMultiple, uint parentWindowId) => Reply(callback);

    public void ShowSaveFile(Action<string[]> callback, ReadOnlySpan<FileFilter> filters,
        string defaultPath, uint parentWindowId) => Reply(callback);

    public void ShowOpenFolder(Action<string[]> callback, string defaultPath, bool allowMultiple,
        uint parentWindowId) => Reply(callback);

    public void OpenPath(string path) => Shown.Add(path);

    private void Reply(Action<string[]> callback)
    {
        Asked++;
        callback((Answer.Length == 0) ? [] : [Answer]);
    }
}

/// Two projects and one whose folder is gone, most recent first: First, Second, Gone, then any
/// older ones asked for; the manager in a GUI of its own, 1280 by 800.
internal sealed class LauncherBed : IDisposable
{
    /// `more` older projects after the three, there (`real`) or no longer there; `configure`
    /// adds to the view's services (the Samples tab's client).
    internal LauncherBed(int more = 0, bool real = false,
        Action<ProjectManagerServices>? configure = null)
    {
        EditorProjectsSerializables.RegisterAll();

        // The engine's own spelling of the path ('/' separators, components settled): what the
        // recent list keys on, so the bed's paths and the view's compare as written.
        Root = CorePath.NormalizeLexically(
            CorePath.Join(FileSystem.CurrentDirectory, "scratch_launcher"));
        First = CorePath.Join(Root, "First");
        Second = CorePath.Join(Root, "Second");
        Gone = CorePath.Join(Root, "Gone");
        _ = FileSystem.RemoveDirectoryRecursive(Root);
        Assert.True(FileSystem.CreateDirectory(Root));
        Assert.True(EditorProject.Create(First, "First").IsOk);
        Assert.True(EditorProject.Create(Second, "Second").IsOk);

        // Older projects: enough to scroll, after the three.
        for (int i = 0; i < more; i++)
        {
            string name = string.Create(CultureInfo.InvariantCulture, $"More{i}");
            string directory = CorePath.Join(Root, name);
            if (real)
            {
                Assert.True(EditorProject.Create(directory, name).IsOk);
            }

            ProjectRegistry.TouchRecentProject(Store, directory, name, "0.1.0");
        }

        // No project there.
        ProjectRegistry.TouchRecentProject(Store, Gone, "Gone", "0.1.0");
        ProjectRegistry.TouchRecentProject(Store, Second, "Second", "0.1.0");
        ProjectRegistry.TouchRecentProject(Store, First, "First", "0.1.0");
        Controller = new ProjectManagerController(Store);

        Scene = GuiFixtures.NewScene(1280.0f, 800.0f);
        Scene.EventDispatcher.Clipboard = Clipboard;

        ProjectManagerServices services = new ProjectManagerServices
        {
            Controller = Controller,
            Dialogs = Dialogs,
            Open = Opened.Add,
            Create = (directory, name, languages) =>
            {
                Created.Add(directory);
                CreatedLanguages.Add(string.Join(',', languages));
            },

            StoreChanged = () => Saves++,
            LoadMarkup = MarkupFixtures.LoadMarkup,
        };

        for (int i = 0; i < 2; i++)
        {
            services.Languages.Add(new ScriptLanguageChoice
            {
                Id = (i == 0) ? "angelscript" : "wren",
                Name = (i == 0) ? "AngelScript" : "Wren",
            });
        }

        configure?.Invoke(services);

        View = new ProjectManagerView(services,
            MarkupFixtures.LoadMarkup(ProjectManagerView.MarkupPath));
        Assert.NotNull(View.Content);
        Scene.AddChild(View.Content);
    }

    internal string Root { get; }

    internal string First { get; }

    internal string Second { get; }

    internal string Gone { get; }

    internal SettingsStore Store { get; } = new SettingsStore();

    internal ProjectManagerController Controller { get; }

    internal LauncherDialogs Dialogs { get; } = new LauncherDialogs();

    internal TestClipboard Clipboard { get; } = new TestClipboard();

    internal SceneRoot Scene { get; }

    internal ProjectManagerView View { get; }

    internal int Saves { get; private set; }

    internal List<string> Opened { get; } = [];

    internal List<string> Created { get; } = [];

    /// Each create's languages, joined by commas.
    internal List<string> CreatedLanguages { get; } = [];

    /// The editor's sheet, once StyleAsTheEditor has styled the tree.
    internal EditorSheet? Sheet { get; set; }

    /// The list the projects show in.
    internal Node Projects => View.Content!.FindElement("manager-projects")!;

    /// The first button in `node`'s subtree showing `text`; null when none does.
    internal static Button? ButtonText(Node node, string text)
    {
        if ((node is Button button) && (button.Text == text))
        {
            return button;
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Button? found = ButtonText(node.GetChildAt(i)!, text);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    /// The first widget in `node`'s subtree with the sheet's class `cls`; null when none has.
    internal static UIWidget? WithClass(Node node, string cls)
    {
        if ((node is UIWidget widget) && widget.HasClass(cls))
        {
            return widget;
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            UIWidget? found = WithClass(node.GetChildAt(i)!, cls);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    /// The text of the label with the sheet's class `cls` in `node`'s subtree.
    internal static string TextOf(Node node, string cls)
    {
        Label? label = WithClass(node, cls) as Label;
        Assert.NotNull(label);
        return label.Text;
    }

    /// The project manifest in `directory` stamped as saved by engine `version`: by a raw text
    /// edit, since a save stamps this engine.
    internal static void Stamp(string directory, string version)
    {
        ProjectSettings probed = new ProjectSettings();
        Assert.True(ProjectRegistry.ProbeProject(directory, probed).IsOk);
        Assert.NotEqual(string.Empty, probed.EngineVersion);

        string manifest = CorePath.Join(directory, ProjectLayout.ManifestFile);
        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(manifest, bytes).IsOk);

        string text = Encoding.UTF8.GetString([.. bytes])
            .Replace(probed.EngineVersion, version, StringComparison.Ordinal);
        Assert.True(FileSystem.WriteFile(manifest, Encoding.UTF8.GetBytes(text)).IsOk);
    }

    /// Whether two paths name the same folder, whichever joiner wrote them: the editor's
    /// project row joins some paths with System.IO.Path, which on Windows writes '\' where the
    /// engine's own join writes '/'.
    internal static bool SamePath(string a, string b) =>
        CorePath.NormalizeLexically(a) == CorePath.NormalizeLexically(b);

    /// Whether `node`'s subtree has a label showing `text`.
    internal static bool HasLabel(Node node, string text)
    {
        if ((node is Label label) && (label.Text == text))
        {
            return true;
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            if (HasLabel(node.GetChildAt(i)!, text))
            {
                return true;
            }
        }

        return false;
    }

    /// The GUI's next drain: what a click asked to happen later happens.
    internal void Drain() => Scene.MutationQueue!.Drain();

    /// A frame of the GUI's, a sixtieth of a second: its clock (tooltips), its drain, its layout.
    internal void Frame() =>
        Scene.Context.Update(new TimeSpan(TimeSpan.TicksPerSecond / 60));

    /// The tree styled by the editor's own sheet (the default density's), as the window makes
    /// it, then laid out: the grid wraps and scrolls as it shows.
    internal void StyleAsTheEditor()
    {
        Sheet = new EditorSheet();
        Sheet.Apply(Scene);
    }

    /// A small RGBA picture written as `name` under the scratch root.
    internal string WritePicture(string name)
    {
        Imaging.Image picture = new Imaging.Image(16, 9, Imaging.PixelFormat.RGBA8);

        string path = CorePath.Join(Root, name);
        Assert.True(ImageIO.SaveImage(picture, path, ImageFileFormat.PNG).IsOk);
        return path;
    }

    public void Dispose()
    {
        View.Detach();
        Scene.EventDispatcher.Clipboard = null;
        _ = FileSystem.RemoveDirectoryRecursive(Root);
    }
}
