using System;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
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
using Panel = Diligent.GUI.Panel;

namespace Diligent.Editor.App.Tests;

/// EditorWindow over its look host (whose sheet, present modes and look are its own suite's): with
/// no window or device it opens no interface, and what it is then asked does nothing; a notice's
/// toast; the code editor's keys.
public class EditorWindowTests
{
    [Fact]
    public void WithNoWindowOrDeviceItOpensNoInterfaceAndItsCallsDoNothing()
    {
        HeadlessHost host = new HeadlessHost();
        using EditorWindow window = new EditorWindow();
        EditorLook look = new EditorLook { Density = "comfortable" };
        Assert.False(window.Open(host, new NativeFileSystem("unused"), "unused", look));
        Assert.False(window.IsOpen);
        Assert.Null(window.Host);
        Assert.Null(window.Root);
        Assert.Null(window.Resources);
        Assert.Null(window.FindById("status-message"));
        Assert.Null(window.StatusBar);
        Assert.Null(window.LoadMarkup(EditorWindow.FramePath));
        window.SetStatus("nothing shows it");
        window.ShowToast(NoticeKind.Error, "nothing shows it");
        window.Update(2.0f);

        // No frame to show a screen in place of.
        window.ShowScreen(new Panel());
        Assert.False(window.ShowsScreen);

        // The look is kept for when it opens, as a copy.
        window.SetLook(look);
        Assert.Equal("comfortable", window.Look.Density);
        Assert.NotSame(look, window.Look);

        window.Close();

        // Again: nothing left to let go of.
        window.Close();
    }

    [Fact]
    public void ANoticesToastTimesOutOneWithAnActionStaysWithItsButton()
    {
        ToastRequest plain = new ToastRequest();
        EditorWindow.MakeToast(NoticeKind.Success, "Cook finished", string.Empty, plain);
        Assert.Equal(ToastSeverity.Success, plain.Severity);
        Assert.Equal("Cook finished", plain.Title);

        // It goes.
        Assert.True(plain.Duration > 0.0f);
        Assert.Empty(plain.Actions);

        ToastRequest exported = new ToastRequest();
        EditorWindow.MakeToast(NoticeKind.Success, "Exported to Dist/Linux64", "Open Folder",
            exported);

        // Until closed.
        Assert.Equal(0.0f, exported.Duration);
        Assert.Single(exported.Actions);
        Assert.Equal("Open Folder", exported.Actions[0].Text);
    }

    /// The editor never bound them: a script page took typed text and Tab, and Return,
    /// Backspace and the arrows did nothing.
    [Fact]
    public void TheCodeEditorsKeysAreBoundSoReturnBreaksALineInAScriptPage()
    {
        Keymap keymap = new Keymap();
        EditorWindow.BindEditorWidgetKeys(keymap);

        KeyContextLayer codeEditor = new KeyContextLayer();
        codeEditor.Declare("codeeditor");
        KeyContextLayer[] stack = [codeEditor];

        string[] keys = ["enter", "backspace", "left", "delete"];
        TextEditCommand[] commands =
        [
            TextEditCommand.InsertNewline,
            TextEditCommand.DeleteBackward,
            TextEditCommand.MoveLeft,
            TextEditCommand.DeleteForward,
        ];

        StringBuilder command = new StringBuilder();
        for (int i = 0; i < 4; i++)
        {
            Keystroke? stroke = Keys.ParseKeystroke(keys[i]);
            Assert.True(stroke.HasValue);
            Keystroke[] typed = [stroke.Value];
            _ = command.Clear();
            Assert.True(keymap.MatchWhole(typed, stack, command));
            Assert.Equal(TextEditModel.CommandName(commands[i]), command.ToString());
        }
    }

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
