using System.Collections.Generic;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.I18N;
using Xunit;

namespace Diligent.GUI.Tests;

/// The modal window and the message box: OpenModal confines input to the dialog (background
/// clicks are swallowed by the dispatcher's modal popup); the message box shows the right buttons
/// and reports the pressed result, then closes; one a dispatcher's modal interceptor refuses never
/// shows and answers as its cancel (a window as its close).
///
/// ALL SIXTEEN CASES OF THE BEEF SUITE.
public class MessageBoxTests
{
    private static bool Near(float a, float b) => TextFixtures.Near(a, b);

    /// The sum of a node's positions up to the root, plus half its size: its world-space centre
    /// (identity transforms, matching the popup and menu model). Used to click a nested button.
    private static Float2 WorldCenter(Node node)
    {
        Float2 p = new Float2(0.0f, 0.0f);
        for (Node? c = node; (c != null) && (c.Parent != null); c = c.Parent)
        {
            p = new Float2(p.X + c.Position.X, p.Y + c.Position.Y);
        }

        Float2 s = node.Size;
        return new Float2(p.X + (s.X * 0.5f), p.Y + (s.Y * 0.5f));
    }

    [Fact]
    public void OpenModalCentresItAsAModalPopupOfItsOwner()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        EventDispatcher d = root.EventDispatcher;

        Window window = new Window
        {
            Size = new Float2(200.0f, 100.0f),
        };

        window.OpenModal(root);

        Assert.True(window.IsOpen);
        Assert.True(window.IsModal);
        Assert.Same(root, window.Parent);
        Assert.Same(window, d.TopPopup);
        Assert.True(Near(window.Position.X, 100.0f));
        Assert.True(Near(window.Position.Y, 150.0f));

        // The window (its backdrop is the top layer's).
        Assert.Equal(1, root.ChildCount);
    }

    [Fact]
    public void AModalSwallowsClicksOnTheBackground()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        EventDispatcher d = root.EventDispatcher;

        int backgroundClicks = 0;
        Button background = new Button
        {
            Size = new Float2(100.0f, 40.0f),

            // The top left corner.
            Position = new Float2(0.0f, 0.0f),
        };

        background.SetOnClick(() => backgroundClicks++);
        root.AddChild(background);

        Window window = new Window
        {
            // Centred, so it covers (100, 150) to (300, 250).
            Size = new Float2(200.0f, 100.0f),
        };

        window.OpenModal(root);

        // A click on the background button (outside the modal) is swallowed.
        d.InjectMouseDown(new Float2(50.0f, 20.0f), MouseButton.Left);
        d.InjectMouseUp(new Float2(50.0f, 20.0f), MouseButton.Left);
        Assert.Equal(0, backgroundClicks);
        Assert.NotSame(background, d.FocusNode);
    }

    [Fact]
    public void CloseTakesTheModalPopupDownAndCallsOnClose()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        EventDispatcher d = root.EventDispatcher;

        int closed = 0;
        Window window = new Window
        {
            Size = new Float2(200.0f, 100.0f),
        };

        window.SetOnClose(() => closed++);
        window.OpenModal(root);
        Assert.Equal(1, root.ChildCount);

        window.Close();
        Assert.False(window.IsOpen);
        Assert.Null(window.Parent);
        Assert.Equal(0, d.PopupCount);

        // The window removed (its backdrop is the top layer's).
        Assert.Equal(0, root.ChildCount);
        Assert.Equal(1, closed);
    }

    [Fact]
    public void NonModalOpenAddsNoScrimAndNoModalRoot()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        EventDispatcher d = root.EventDispatcher;

        Window window = new Window
        {
            Size = new Float2(200.0f, 100.0f),
        };

        window.Open(root);
        Assert.True(window.IsOpen);
        Assert.False(window.IsModal);
        Assert.Equal(0, d.PopupCount);

        // Just the window.
        Assert.Equal(1, root.ChildCount);
    }

    [Fact]
    public void ConfigureShowsTheRightButtonsPerStyle()
    {
        MessageBox ok = new MessageBox();
        ok.Configure("Hi", "All good.", MessageBox.Buttons.Ok);
        Assert.Equal(1, ok.ButtonCount);
        Assert.Equal("All good.", ok.Message);

        MessageBox okCancel = new MessageBox();
        okCancel.Configure("?", "Proceed?", MessageBox.Buttons.OkCancel);
        Assert.Equal(2, okCancel.ButtonCount);

        MessageBox yesNo = new MessageBox();
        yesNo.Configure("?", "Save?", MessageBox.Buttons.YesNo);
        Assert.Equal(2, yesNo.ButtonCount);
    }

    [Fact]
    public void PressingAButtonReportsTheResultAndCloses()
    {
        SceneRoot root = SceneFixtures.NewScene(500.0f, 500.0f);
        EventDispatcher d = root.EventDispatcher;

        MessageBox.Result got = MessageBox.Result.Cancel;
        int results = 0;
        MessageBox dialog = new MessageBox();
        dialog.Configure("Confirm", "Delete it?", MessageBox.Buttons.OkCancel);
        dialog.SetOnResult(result =>
        {
            got = result;
            results++;
        });

        dialog.OpenModal(root);

        // Its content flows: its buttons are placed by the layout pass.
        root.UpdateLayout();

        // The buttons are Cancel then OK (OK rightmost). Click OK.
        Button? okButton = dialog.ButtonAt(1);
        Assert.NotNull(okButton);
        Float2 center = WorldCenter(okButton);
        d.InjectMouseDown(center, MouseButton.Left);
        d.InjectMouseUp(center, MouseButton.Left);

        Assert.Equal(1, results);
        Assert.Equal(MessageBox.Result.Ok, got);

        // Closed after the result.
        Assert.False(dialog.IsOpen);
        Assert.Equal(0, d.PopupCount);
    }

    /// A box nothing else holds (an editor's prompt: made, opened, its reference dropped) tells its
    /// answer after its close let the popup layer's reference go: it lives until the event is out.
    [Fact]
    public void OneOnlyItsPopupHoldsTellsItsAnswerAfterClosing()
    {
        SceneRoot root = SceneFixtures.NewScene(500.0f, 500.0f);
        EventDispatcher d = root.EventDispatcher;

        string answer = string.Empty;
        Button? okButton;
        {
            MessageBox box = new MessageBox();
            box.Configure("Confirm", "Delete it?", MessageBox.Buttons.OkCancel);
            _ = box.AddEventListener(EventType.Changed, e => answer = box.ResultName);
            box.OpenModal(root);
            root.UpdateLayout();
            okButton = box.ButtonAt(1);
        }

        Assert.NotNull(okButton);
        Float2 center = WorldCenter(okButton);
        d.InjectMouseDown(center, MouseButton.Left);
        d.InjectMouseUp(center, MouseButton.Left);

        Assert.Equal("ok", answer);
        Assert.Equal(0, d.PopupCount);
    }

    [Fact]
    public void ItsCloseButtonClosesItClosableAndResizableShowOrHideItsButtonAndGrip()
    {
        SceneRoot root = SceneFixtures.NewScene(500.0f, 500.0f);
        Window window = new Window
        {
            Size = new Float2(240.0f, 160.0f),
            Title = "Tools",
        };

        window.Open(root);
        root.UpdateLayout();
        Assert.True(window.IsOpen);
        Assert.True(window.Closable);
        Assert.True(window.Resizable);

        // The close button sits at the title bar's right end.
        Rect w = window.ScreenBounds;
        Float2 close = new Float2((w.X + w.Width) - 16.0f, w.Y + 14.0f);
        EventDispatcher d = root.EventDispatcher;
        d.InjectMouseDown(close, MouseButton.Left);
        d.InjectMouseUp(close, MouseButton.Left);
        Assert.False(window.IsOpen);

        window.Closable = false;
        window.Resizable = false;
        window.Open(root);
        root.UpdateLayout();
        d.InjectMouseDown(close, MouseButton.Left);
        d.InjectMouseUp(close, MouseButton.Left);

        // No close button there now.
        Assert.True(window.IsOpen);

        // No grip: a drag from the corner does not resize it.
        Float2 corner = new Float2((w.X + w.Width) - 5.0f, (w.Y + w.Height) - 5.0f);
        d.InjectMouseDown(corner, MouseButton.Left);
        d.InjectMouseMove(new Float2(corner.X + 60.0f, corner.Y + 60.0f));
        d.InjectMouseUp(new Float2(corner.X + 60.0f, corner.Y + 60.0f), MouseButton.Left);
        Assert.True(Near(window.Size.X, 240.0f));
    }

    [Fact]
    public void ItsMessageWrapsAndItsHeightFitsItItIsNotResizableItsCloseButtonAnswersAsEscape()
    {
        SceneRoot root = SceneFixtures.NewScene(800.0f, 600.0f);

        // 6 pixels a byte.
        CachedFont font = new CachedFont(new MockFont(), null!);
        MessageBox dialog = new MessageBox
        {
            Font = font,
        };

        dialog.Configure("Confirm", "Short.", MessageBox.Buttons.OkCancel);
        float shortHeight = dialog.Size.Y;
        dialog.Configure("Confirm",
            "A much longer message that cannot fit on one line of a dialog this wide, so it wraps"
            + " onto several lines, and the dialog grows to hold them all.",
            MessageBox.Buttons.OkCancel);

        Assert.True(dialog.Size.Y > shortHeight);
        Assert.False(dialog.Resizable);
        MessageBox.Result got = MessageBox.Result.Ok;
        dialog.SetOnResult(result => got = result);
        dialog.OpenModal(root);
        root.UpdateLayout();

        // Its close button.
        dialog.RequestClose();
        Assert.Equal(MessageBox.Result.Cancel, got);
        Assert.False(dialog.IsOpen);
    }

    [Fact]
    public void UnderTheThemeItsMessageWrapsStyledAfterItIsWrittenAndTheWindowTakesTheThemesRoundedBox()
    {
        SceneRoot root = SceneFixtures.NewScene(800.0f, 600.0f);
        CachedFont font = new CachedFont(new MockFont(), null!);

        // Written first, as markup does, then styled: the sheet's white-space reaches the message
        // after its box sized itself.
        MessageBox Make(string text)
        {
            MessageBox dialog = new MessageBox
            {
                Font = font,
            };

            dialog.Configure("Confirm", text, MessageBox.Buttons.Ok);
            root.AddChild(dialog);
            return dialog;
        }

        MessageBox shortBox = Make("Short.");
        MessageBox longBox = Make(
            "A much longer message that cannot fit on one line of a dialog this wide, so it wraps"
            + " onto several lines, and the dialog grows to hold them all.");

        StyleManager styles = new StyleManager();
        StyleSheet theme = new StyleSheet();
        CSSParser.Parse(Theme.DefaultThemeCSS, theme);
        styles.UserAgentSheet = theme;
        styles.ApplyTree(root);
        root.UpdateLayout();

        // Three lines of 12 pixels, not one.
        Assert.True(longBox.Size.Y >= (shortBox.Size.Y + 24.0f));
        Assert.True(longBox.IsBoxFromStyle);
        Assert.False(longBox.Box.Radii.IsZero);
        Assert.NotEmpty(longBox.Box.Shadows);
    }

    [Fact]
    public void AMessageWrittenInLinesKeepsThemAsWellAsWrappingWithOrWithoutTheTheme()
    {
        SceneRoot root = SceneFixtures.NewScene(800.0f, 600.0f);
        CachedFont font = new CachedFont(new MockFont(), null!);

        MessageBox Make(string text)
        {
            MessageBox dialog = new MessageBox
            {
                Font = font,
            };

            dialog.Configure("Unsaved changes", text, MessageBox.Buttons.Ok);
            root.AddChild(dialog);
            return dialog;
        }

        MessageBox one = Make("These have unsaved changes: a b");
        MessageBox lines = Make("These have unsaved changes:\n    a\n    b");
        root.UpdateLayout();

        // Three lines of 12 pixels, not one.
        Assert.True(lines.Size.Y >= (one.Size.Y + 24.0f));

        StyleManager styles = new StyleManager();
        StyleSheet theme = new StyleSheet();
        CSSParser.Parse(Theme.DefaultThemeCSS, theme);
        styles.UserAgentSheet = theme;
        styles.ApplyTree(root);
        root.UpdateLayout();
        Assert.True(lines.Size.Y >= (one.Size.Y + 24.0f));
    }

    [Fact]
    public void ShownInNoGUIItRefusesRatherThanBecomingItsOwnChild()
    {
        MessageBox dialog = new MessageBox();
        Assert.False(dialog.Show());
        Assert.Null(dialog.Parent);
        Assert.Equal(Node.InvalidIndex, dialog.GetChildIndex(dialog));

        Window window = new Window();

        // Inside itself: refused.
        window.OpenModal(window);
        Assert.False(window.IsOpen);
    }

    [Fact]
    public void AButtonOfTheCallersOwnAnswersWithItsName()
    {
        SceneRoot root = SceneFixtures.NewScene();
        MessageBox dialog = new MessageBox();
        root.AddChild(dialog);
        dialog.Configure("Save?", "Unsaved changes.", MessageBox.Buttons.OkCancel);
        _ = dialog.AddButton("Discard", "discard");
        Assert.Equal(3, dialog.ButtonCount);
        bool standard = false;
        dialog.SetOnResult(result => standard = true);
        Assert.True(dialog.Show());

        // As Return on it would.
        Assert.True(dialog.ButtonAt(2)!.HandleActivate());
        Assert.Equal("discard", dialog.ResultName);

        // No standard result.
        Assert.False(standard);
    }

    [Fact]
    public void ItsButtonsLabelsFollowTheGUIsLanguageWhereATableHasThemElseEnglish()
    {
        StringTable table = new StringTable();
        Assert.True(table.Set("gui.ok", "pt", "Confirmar"));
        Localization loc = new Localization();
        loc.AddTable(table);
        SceneRoot root = SceneFixtures.NewScene();
        root.Context.Localization = loc;
        try
        {
            MessageBox box = new MessageBox();
            root.AddChild(box);
            box.Configure("?", "Proceed?", MessageBox.Buttons.OkCancel);
            root.Context.Update(SceneFixtures.Seconds(1.0 / 60.0));

            // English: no table has it in English.
            Assert.Equal("OK", box.ButtonAt(1)!.Text);
            Assert.Equal("Cancel", box.ButtonAt(0)!.Text);

            loc.SetLanguage("pt");
            root.Context.Update(SceneFixtures.Seconds(1.0 / 60.0));
            Assert.Equal("Confirmar", box.ButtonAt(1)!.Text);

            // No table names it: English.
            Assert.Equal("Cancel", box.ButtonAt(0)!.Text);
        }
        finally
        {
            root.Context.Localization = null;
        }
    }

    [Fact]
    public void EachButtonHasARoleThePrimaryIsFocusedTheCancelAnswersBack()
    {
        SceneRoot root = SceneFixtures.NewScene();
        MessageBox box = new MessageBox();
        root.AddChild(box);
        box.Configure("Save?", "Unsaved changes.", MessageBox.Buttons.OkCancel);
        Assert.Equal(2, box.ButtonCount);
        Assert.Equal(DialogRole.Cancel, box.GetButtonRole(0));
        Assert.True(box.ButtonAt(0)!.HasClass("cancel"));
        Assert.Equal(DialogRole.Primary, box.GetButtonRole(1));
        Assert.True(box.ButtonAt(1)!.HasClass("primary"));

        // A verb of the caller's own after them is not the default: the primary still is.
        _ = box.AddButton("Discard", "discard", DialogRole.Destructive);
        Assert.True(box.ButtonAt(2)!.HasClass("destructive"));
        Assert.True(box.Show());
        Assert.Same(box.ButtonAt(1), root.EventDispatcher.FocusNode);

        // As Escape would.
        box.RequestClose();
        Assert.Equal("cancel", box.ResultName);
    }

    [Fact]
    public void VerbsFromMarkupWithNoPrimaryADestructiveButtonIsNeverTheDefault()
    {
        SceneRoot root = SceneFixtures.NewScene();
        MessageBox box = new MessageBox();
        root.AddChild(box);
        Assert.True(box.SetMarkupAttribute("buttons",
            "Cancel:cancel:cancel | Delete:delete:destructive"));

        Assert.Equal(2, box.ButtonCount);
        Assert.Equal("Cancel", box.ButtonAt(0)!.Text);
        Assert.Equal("Delete", box.ButtonAt(1)!.Text);
        Assert.Equal(DialogRole.Destructive, box.GetButtonRole(1));

        // Return alone cannot destroy: the focus goes to the last button that destroys nothing.
        Assert.Same(box.ButtonAt(0), box.DefaultButton);
        Assert.True(box.Show());
        Assert.Same(box.ButtonAt(0), root.EventDispatcher.FocusNode);
        Assert.True(box.ButtonAt(1)!.HandleActivate());
        Assert.Equal("delete", box.ResultName);

        // A verb with no result answers with its text in lower case; with no role it is normal.
        Assert.True(box.SetMarkupAttribute("buttons", "Keep|Create:create:primary"));
        Assert.Equal(2, box.ButtonCount);
        Assert.Equal(DialogRole.Normal, box.GetButtonRole(0));
        Assert.Same(box.ButtonAt(1), box.DefaultButton);
        Assert.True(box.ButtonAt(0)!.HandleActivate());
        Assert.Equal("keep", box.ResultName);

        // Back answers as the cancel button wherever it sits, not as the first one.
        Assert.True(box.SetMarkupAttribute("buttons",
            "Delete:delete:destructive | Keep:keep | Cancel:cancel:cancel"));

        // As Escape would.
        box.RequestClose();
        Assert.Equal("cancel", box.ResultName);
    }

    [Fact]
    public void RefusedByItsDispatchersModalInterceptorItNeverShowsAnsweringAsItsCancelAWindowAsItsClose()
    {
        SceneRoot root = SceneFixtures.NewScene(500.0f, 500.0f);
        EventDispatcher d = root.EventDispatcher;
        List<string> asked = [];
        d.SetModalInterceptor(window =>
        {
            if (window is Window w)
            {
                asked.Add(w.Title);
            }

            return false;
        });

        MessageBox box = new MessageBox();
        box.Configure("Unsaved changes", "Save?", MessageBox.Buttons.OkCancel);
        _ = box.AddButton("Discard", "discard", DialogRole.Destructive);
        MessageBox.Result got = MessageBox.Result.Ok;
        int answers = 0;
        box.SetOnResult(result =>
        {
            got = result;
            answers++;
        });

        int changed = 0;
        _ = box.AddEventListener(EventType.Changed, e => changed++);
        box.OpenModal(root);
        Assert.False(box.IsOpen);
        Assert.Equal(0, d.PopupCount);
        Assert.Single(asked);
        Assert.Equal("Unsaved changes", asked[0]);
        Assert.Equal("cancel", box.ResultName);
        Assert.Equal(1, answers);
        Assert.Equal(MessageBox.Result.Cancel, got);
        Assert.Equal(1, changed);

        // A plain window answers as its close.
        Window window = new Window
        {
            Title = "Preferences",
        };

        int closes = 0;
        window.SetOnClose(() => closes++);
        window.OpenModal(root);
        Assert.False(window.IsOpen);
        Assert.Equal(1, closes);
        Assert.Equal(2, asked.Count);

        // The interceptor taken back: windows open again.
        _ = d.TakeModalInterceptor();
        window.OpenModal(root);
        Assert.True(window.IsOpen);
        window.Close();
    }
}
