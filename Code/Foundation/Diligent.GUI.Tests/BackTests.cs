using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

// The `back` command: Escape, Back (a phone's back button) and the pad's East run it through the
// keymap; the topmost auto popup answers it by closing, before anything under it; a modal dialog
// answers it as its close button does; else what handles it on the focus path (a game's screen)
// does; a game rebinds or unbinds it like any key.

/// A GUI holding a "screen" that counts the `back`s it hears, with a focused button on it.
internal sealed class BackBed
{
    public BackBed()
    {
        Root = SceneFixtures.NewScene(400.0f, 300.0f);
        Screen = new UIWidget
        {
            Size = new Float2(400.0f, 300.0f),
        };

        Root.AddChild(Screen);
        ScreenButton = new Button
        {
            Size = new Float2(60.0f, 20.0f),
        };

        Screen.AddChild(ScreenButton);
        _ = Screen.OnCommand(Keys.BackCommand, (ref CommandEvent command) => Backs++);
        D.FocusNode = ScreenButton;
    }

    public SceneRoot Root { get; }

    public UIWidget Screen { get; }

    public Button ScreenButton { get; }

    public int Backs { get; set; }

    public EventDispatcher D => Root.EventDispatcher;

    public void Escape() => D.InjectKeyDown((uint)KeyCode.Escape);

    /// An auto popup 50 by 50 opened from `owner`.
    public UIWidget OpenAuto(Node owner)
    {
        UIWidget popup = new UIWidget
        {
            Size = new Float2(50.0f, 50.0f),
        };

        D.OpenPopup(owner, popup, SceneFixtures.At(new Float2(100.0f, 100.0f)));
        return popup;
    }
}

/// Back: Escape, Back and the pad's East, popups first, a modal dialog, then the focus path;
/// rebound and unbound.
///
/// ALL SIX CASES OF THE BEEF SUITE.
public class BackTests
{
    [Fact]
    public void EscapeBackAndThePadsEastRunItAndTheScreenOnTheFocusPathHearsIt()
    {
        BackBed bed = new BackBed();
        bed.Escape();
        Assert.Equal(1, bed.Backs);
        bed.D.InjectPadButton(PadButton.East);
        Assert.Equal(2, bed.Backs);

        // A phone's back button.
        _ = bed.D.InjectKeyDown((uint)KeyCode.Back);
        Assert.Equal(3, bed.Backs);
        Assert.True(bed.Root.IsCommandAvailable(Keys.BackCommand));
    }

    [Fact]
    public void TheTopmostAutoPopupClosesFirstOneAtATimeWhetherOrNotItHoldsTheFocus()
    {
        BackBed bed = new BackBed();
        UIWidget outer = bed.OpenAuto(bed.ScreenButton);

        // A submenu.
        UIWidget inner = bed.OpenAuto(outer);
        Assert.Equal(2, bed.D.PopupCount);
        bed.Escape();
        Assert.False(bed.D.IsPopupOpen(inner));
        Assert.True(bed.D.IsPopupOpen(outer));
        bed.D.InjectPadButton(PadButton.East);
        Assert.False(bed.D.IsPopupOpen(outer));

        // The screen under them heard neither.
        Assert.Equal(0, bed.Backs);
        bed.Escape();
        Assert.Equal(1, bed.Backs);
    }

    [Fact]
    public void AGameUnbindsEscapeFromItAndEscapeClosesNothing()
    {
        BackBed bed = new BackBed();
        _ = bed.Root.Context.Keymap.Bind("escape", "");
        UIWidget popup = bed.OpenAuto(bed.ScreenButton);
        bed.Escape();
        Assert.True(bed.D.IsPopupOpen(popup));
        Assert.Equal(0, bed.Backs);

        // The pad's binding stands.
        bed.D.InjectPadButton(PadButton.East);
        Assert.False(bed.D.IsPopupOpen(popup));
    }

    [Fact]
    public void AFocusedWidgetsOwnEscapeStillComesFirst()
    {
        BackBed bed = new BackBed();
        _ = bed.ScreenButton.AddEventListener(EventType.KeyDown, e => e.Handled = true);
        bed.Escape();
        Assert.Equal(0, bed.Backs);

        // The pad's East is `back` first, by its binding.
        bed.D.InjectPadButton(PadButton.East);
        Assert.Equal(1, bed.Backs);
    }

    [Fact]
    public void AModalDialogAnswersItAsItsCloseButtonDoesAndOnlyWhileOpen()
    {
        BackBed bed = new BackBed();
        Window window = new Window
        {
            Size = new Float2(200.0f, 120.0f),
        };

        int closed = 0;
        window.SetOnClose(() => ++closed);
        window.OpenModal(bed.Root);
        bed.Escape();
        Assert.False(window.IsOpen);
        Assert.Equal(1, closed);

        // What was under the modal is inert.
        Assert.Equal(0, bed.Backs);

        // One that may not be closed keeps its back to itself: under it nothing hears it.
        window.Closable = false;
        window.OpenModal(bed.Root);
        bed.Escape();
        Assert.True(window.IsOpen);
        Assert.Equal(0, bed.Backs);
        window.Close();

        // Not modal, it does not answer: the screen does.
        window.Closable = true;
        window.Open(bed.Screen);
        bed.D.FocusNode = bed.ScreenButton;
        bed.Escape();
        Assert.True(window.IsOpen);
        Assert.Equal(1, bed.Backs);
    }

    [Fact]
    public void AMessageBoxPicksItsCancelResultAPopupOpenedInItClosesFirst()
    {
        BackBed bed = new BackBed();
        MessageBox.Result got = MessageBox.Result.Ok;
        MessageBox dialog = new MessageBox();
        dialog.Configure("Confirm", "Delete it?", MessageBox.Buttons.OkCancel);
        dialog.SetOnResult(result => got = result);
        dialog.OpenModal(bed.Root);

        // A combo box's list in the dialog.
        UIWidget list = bed.OpenAuto(dialog.ButtonAt(1)!);
        bed.D.InjectPadButton(PadButton.East);
        Assert.False(bed.D.IsPopupOpen(list));
        Assert.True(dialog.IsOpen);
        bed.Escape();
        Assert.False(dialog.IsOpen);
        Assert.Equal(MessageBox.Result.Cancel, got);
        Assert.Equal(0, bed.Backs);
    }
}
