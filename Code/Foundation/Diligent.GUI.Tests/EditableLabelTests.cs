using Diligent.Core;
using Diligent.Fonts;
using Xunit;

namespace Diligent.GUI.Tests;

/// An editable label "layer 1", 120 by 24, beside a focusable panel, counting what it commits.
internal sealed class EditableBed
{
    public EditableBed()
    {
        Root = SceneFixtures.NewScene(300.0f, 200.0f);
        Editable = new EditableLabel();
        Other = new Panel();

        Root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        Editable.Text = "layer 1";
        Editable.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(120.0f);
            s.Height = LayoutLength.Px(24.0f);
        });

        Root.AddChild(Editable);
        Other.TabFocusable = true;
        Other.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(20.0f);
            s.Height = LayoutLength.Px(20.0f);
        });

        Root.AddChild(Other);
        Root.UpdateLayout();
        Editable.SetOnTextCommitted(text => Commits++);
        _ = Editable.AddEventListener(EventType.Changed, e => ChangeEvents++);
    }

    public SceneRoot Root { get; }

    public EditableLabel Editable { get; }

    public Panel Other { get; }

    public int Commits { get; set; }

    public int ChangeEvents { get; set; }

    public EventDispatcher D => Root.EventDispatcher;

    public void Key(KeyCode k) => D.InjectKeyDown((uint)k);

    public void Retype(string text)
    {
        Editable.Editor!.Model.SelectAll();
        D.InjectText(text);
    }
}

/// EditableLabel: edited in place by a double click or F2, committed by Return or focus leaving,
/// cancelled by Escape, refused by a validator, kept editing through its field's context menu, and
/// multiline in a text area whose lines its box follows.
///
/// ALL SIX CASES OF THE BEEF SUITE.
public class EditableLabelTests
{
    private static bool Near(float a, float b) => TextFixtures.Near(a, b);

    [Fact]
    public void ADoubleClickEditsItInPlaceAllSelectedReturnCommits()
    {
        EditableBed b = new EditableBed();
        b.D.InjectMouseDown(new Float2(20.0f, 12.0f), MouseButton.Left);
        b.D.InjectMouseUp(new Float2(20.0f, 12.0f), MouseButton.Left);

        // One click: no.
        Assert.False(b.Editable.IsEditing);

        b.D.InjectMouseDown(new Float2(20.0f, 12.0f), MouseButton.Left);
        b.D.InjectMouseUp(new Float2(20.0f, 12.0f), MouseButton.Left);
        Assert.True(b.Editable.IsEditing);

        TextEditBase editor = b.Editable.Editor!;
        Assert.True(editor.IsFocused);
        Assert.Equal("layer 1", editor.Text);
        b.Root.UpdateLayout();

        // Over its whole box.
        Assert.True(Near(editor.Size.X, 120.0f));

        // All selected: replaced.
        b.D.InjectText("sky");
        b.Key(KeyCode.Return);
        Assert.False(b.Editable.IsEditing);
        Assert.Equal("sky", b.Editable.Text);

        // The label keeps the focus.
        Assert.True(b.Editable.IsFocused);
        Assert.Equal(1, b.Commits);
        Assert.Equal(1, b.ChangeEvents);
    }

    [Fact]
    public void ItsFieldsTextLiesWhereTheLabelsWasTheFieldsPaddingReachingPastIt()
    {
        EditableBed b = new EditableBed();
        b.Editable.Padding = new Thickness(2.0f, 3.0f, 2.0f, 3.0f);
        b.Editable.BeginEdit();
        TextEditBase? editor = b.Editable.Editor;
        Assert.NotNull(editor);
        editor.Padding = new Thickness(6.0f, 6.0f, 6.0f, 6.0f);
        b.Root.UpdateLayout();

        // A label 24 tall, its content 18: the field's content as tall, not 24 less its padding.
        Rect content = b.Editable.ContentBounds;
        Rect field = editor.ContentBounds;
        Assert.True(Near(editor.Position.X + field.X, content.X));
        Assert.True(Near(editor.Position.Y + field.Y, content.Y));
        Assert.True(Near(field.Width, content.Width));
        Assert.True(Near(field.Height, 18.0f));
        Assert.True(Near(editor.Size.Y, 30.0f));
    }

    [Fact]
    public void ItsFieldsContextMenuKeepsItEditingTheSelectionThereToCut()
    {
        EditableBed b = new EditableBed();
        b.Editable.BeginEdit();
        TextEditBase? editor = b.Editable.Editor;
        Assert.NotNull(editor);

        // "layer".
        editor.Model.Select(new TextRange(0, 5));
        b.D.InjectMouseDown(new Float2(20.0f, 12.0f), MouseButton.Right);
        b.D.InjectMouseUp(new Float2(20.0f, 12.0f), MouseButton.Right);
        Assert.NotNull(editor.ContextMenu);
        Assert.True(editor.ContextMenu.IsOpen);
        Assert.True(b.Editable.IsEditing);
        Assert.Equal("layer", editor.SelectedText);
        Assert.Equal(0, b.Commits);

        // Cut, from the menu: the field has the focus back, still editing.
        MenuItem? cut = editor.ContextMenu.GetChildAt(0) as MenuItem;
        Assert.NotNull(cut);
        _ = cut.HandleActivate();
        Assert.False(editor.ContextMenu.IsOpen);
        Assert.True(b.Editable.IsEditing);
        Assert.True(editor.IsFocused);
        Assert.Equal(" 1", editor.Text);
    }

    [Fact]
    public void F2EditsItEscapeCancelsFocusLeavingCommits()
    {
        EditableBed b = new EditableBed();
        b.Editable.RequestFocus();
        b.Key(KeyCode.F2);
        Assert.True(b.Editable.IsEditing);
        b.Retype("gone");
        b.Key(KeyCode.Escape);
        Assert.False(b.Editable.IsEditing);
        Assert.Equal("layer 1", b.Editable.Text);
        Assert.Equal(0, b.Commits);

        b.Key(KeyCode.F2);
        b.Retype("kept");
        b.Other.RequestFocus();
        Assert.False(b.Editable.IsEditing);
        Assert.Equal("kept", b.Editable.Text);

        // Focus stays where it went.
        Assert.True(b.Other.IsFocused);
        Assert.Equal(1, b.Commits);
    }

    [Fact]
    public void AValidatorKeepsReturnEditingAndFocusLeavingPutsTheOldTextBack()
    {
        EditableBed b = new EditableBed();
        b.Editable.SetValidator(text => text.Length != 0);
        b.Editable.BeginEdit();
        b.Retype("");

        // Empty it.
        b.D.InjectKeyDown((uint)KeyCode.Delete);
        b.Key(KeyCode.Return);
        Assert.True(b.Editable.IsEditing);
        Assert.True(b.Editable.Editor!.HasClass("invalid"));
        b.Other.RequestFocus();
        Assert.False(b.Editable.IsEditing);
        Assert.Equal("layer 1", b.Editable.Text);
        Assert.Equal(0, b.Commits);
    }

    [Fact]
    public void MultilineItEditsInATextAreaReturnBreaksALineCtrlReturnCommitsItsBoxFollowingTheLines()
    {
        CachedFont font = new CachedFont(new MockFont(), null!);
        SceneRoot root = SceneFixtures.NewScene(300.0f, 200.0f);
        EditableLabel label = new EditableLabel();
        root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        label.Font = font;
        label.IsMultiline = true;
        Assert.Equal(TextWhiteSpace.PreWrap, label.GetTextStyle().WhiteSpace);
        Assert.Equal(TextVAlign.Top, label.TextAlignV);
        label.Text = "note";
        label.EditLayoutStyle(s => s.Width = LayoutLength.Px(120.0f));
        root.AddChild(label);

        string committed = string.Empty;
        label.SetOnTextCommitted(text => committed = text);
        root.UpdateLayout();
        Assert.True(Near(label.Size.Y, 12.0f));

        label.BeginEdit();
        Assert.IsType<TextArea>(label.Editor);
        EventDispatcher d = root.EventDispatcher;
        label.Editor!.Model.SelectAll();
        d.InjectText("one");
        d.InjectKeyDown((uint)KeyCode.Return);
        d.InjectText("two");
        d.InjectKeyDown((uint)KeyCode.Return);
        Assert.True(label.IsEditing);

        // The label's text until it commits.
        Assert.Equal("note", label.Text);
        root.UpdateLayout();

        // Three lines typed (the last empty), the box and the area's text as tall.
        Assert.True(Near(label.Size.Y, 36.0f));
        Assert.True(Near(label.Editor.ContentBounds.Height, 36.0f));

        d.InjectKeyDown((uint)KeyCode.Return, Events.KeyModCtrl);
        Assert.False(label.IsEditing);
        Assert.Equal("one\ntwo\n", label.Text);
        Assert.Equal("one\ntwo\n", committed);
        root.UpdateLayout();
        Assert.True(Near(label.Size.Y, 36.0f));

        // Escape puts it back, the box shrinking to the old lines.
        label.BeginEdit();
        label.Editor!.Text = "a\nb\nc\nd";
        root.UpdateLayout();
        Assert.True(Near(label.Size.Y, 48.0f));
        d.InjectKeyDown((uint)KeyCode.Escape);
        Assert.False(label.IsEditing);
        root.UpdateLayout();
        Assert.True(Near(label.Size.Y, 36.0f));

        // A text area alone submits on Ctrl+Return too.
        TextArea area = new TextArea();
        root.AddChild(area);
        int submits = 0;
        area.SetOnSubmit(text => submits++);
        area.RequestFocus();
        d.InjectKeyDown((uint)KeyCode.Return, Events.KeyModCtrl);
        Assert.Equal(1, submits);
        Assert.Empty(area.Text);
    }
}
