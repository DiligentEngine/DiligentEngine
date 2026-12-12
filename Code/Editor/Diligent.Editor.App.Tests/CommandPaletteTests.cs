using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.GUI;
using Xunit;
using KeyCode = Diligent.GUI.KeyCode;

namespace Diligent.Editor.App.Tests;

/// The command palette over a registry and its own markup (Data/Editor/CommandPalette.xml): the
/// rows a query yields and their order, what a row shows (its label, its menu path, its chord; a
/// disabled one dimmed), the lit row under the arrow keys (taken ahead of the search field) and
/// under the pointer, Enter or a click running the lit action through the registry with the
/// palette closed first (a disabled one keeps it open and says so), and Escape or a press
/// outside closing it; it opens as a modal popup near the top of the window, the field focused.
public class CommandPaletteTests
{
    [Fact]
    public void TheRowsFollowTheQueryTheLitRowMovesClampedUnderTheKeysAndEnterRunsItClosingThePalette()
    {
        EditorActionRegistry actions = new EditorActionRegistry();
        Bench bench = new Bench();
        Fill(actions, bench);

        PaletteBed bed = new PaletteBed();
        Node? content = MarkupFixtures.LoadMarkup(CommandPalette.MarkupPath);
        Assert.NotNull(content);

        CommandPalette palette = new CommandPalette(actions, content);
        TextField? field = content.FindElement("palette-search") as TextField;
        Assert.NotNull(field);

        EventDispatcher d = bed.Dispatcher;
        Assert.NotNull(field);
        Assert.False(palette.IsOpen);
        Assert.True(palette.Open(bed.Root));
        Assert.True(palette.IsOpen);

        // Open already.
        Assert.False(palette.Open(bed.Root));
        Assert.True(field.IsFocused);

        // A modal popup near the top of the window, across its middle.
        Assert.Same(content, d.TopPopup);
        Assert.True(d.PopupOptionsAt(d.PopupCount - 1)!.Modal);
        bed.Layout();

        Rect frame = content.ScreenBounds;

        // (On the device grid: a pixel either way.)
        Assert.True(System.Math.Abs(frame.Y - (700.0f * 0.12f)) <= 1.0f);
        Assert.True(System.Math.Abs(frame.X + (frame.Width * 0.5f) - 500.0f) <= 1.0f);

        // No query: everything, in registration order, the first row lit; the hint is the
        // markup's.
        Assert.Equal("Save|Save As...|Reset Layout|Undo|Duplicate", Labels(palette));
        Assert.Equal(0, palette.Lit);
        Assert.Equal("Enter runs it, Esc closes", palette.Hint);

        // A row shows its label, its menu path and its chord in a key cap; one with no chord
        // shows no cap; a disabled one is dimmed.
        Assert.Equal(5, palette.Rows.Count);
        CommandPaletteRow first = palette.Rows[0];
        Assert.Same(content.FindElement("palette-list"), first.Parent);
        Assert.True(first.HasClass("current"));
        Assert.Equal("Save", first.LabelPart.Text);
        Assert.Equal("File/Save", first.WherePart.Text);
        Assert.True(first.ChordPart.HasClass("key"));
        Assert.Equal(EditorShortcut.Of("ctrl-s").ToString(), first.ChordPart.Text);
        Assert.True(first.ChordPart.Displayed);

        // Save: nothing to save.
        Assert.True(first.HasClass("disabled"));

        CommandPaletteRow second = palette.Rows[1];
        Assert.False(second.ChordPart.Displayed);
        Assert.False(second.HasClass("disabled"));
        Assert.False(second.HasClass("current"));

        // "sav": the labels starting with it first, then the one whose id holds it (Duplicate's
        // id has "save"), never Undo or Reset Layout.
        palette.SetQuery("sav");
        Assert.Equal("Save|Save As...|Duplicate", Labels(palette));
        Assert.Equal(3, palette.Rows.Count);
        Assert.Equal("Duplicate", palette.Rows[2].LabelPart.Text);
        Assert.Equal(0, palette.Lit);

        // A label holding it, not at the start, case folded.
        palette.SetQuery("LAYOUT");
        Assert.Equal("Reset Layout", Labels(palette));

        // The case folded matches at their edges: a folded START ranks a label first ("SAVE" is
        // Save and Save As..., both starting, then Duplicate by its id); punctuation matches
        // exactly ("as..." is Save As... alone); a mixed case id matches folded
        // ("SAVESELECTION" is Duplicate alone); a query longer than every label starts none and
        // holds none.
        palette.SetQuery("SAVE");
        Assert.Equal("Save|Save As...|Duplicate", Labels(palette));
        palette.SetQuery("as...");
        Assert.Equal("Save As...", Labels(palette));
        palette.SetQuery("as,,,");
        Assert.Empty(palette.Shown);
        palette.SetQuery("SAVESELECTION");
        Assert.Equal("Duplicate", Labels(palette));
        palette.SetQuery("Save the active page under a new name, and then some more");
        Assert.Empty(palette.Shown);

        // The three bands against registration order: "u" starts Undo, is held by Reset Layout's
        // and Duplicate's labels, and only by Save As...'s description.
        palette.SetQuery("u");
        Assert.Equal("Undo|Reset Layout|Duplicate|Save As...", Labels(palette));

        // A description alone.
        palette.SetQuery("last edit");
        Assert.Equal("Undo", Labels(palette));

        // Nothing: nothing lit, nothing run, the hint says so; a match again brings the hint
        // back.
        palette.SetQuery("zzz");
        Assert.Empty(palette.Shown);
        Assert.Empty(palette.Rows);
        Assert.Equal(-1, palette.Lit);
        Result ran = palette.RunLit();
        Assert.True(ran.IsError);
        Assert.Equal(ErrorCode.NotFound, ran.Error);
        Assert.Equal("Nothing matches zzz.", palette.Hint);
        Assert.True(palette.IsOpen);

        // What is typed in the field filters, as SetQuery does.
        palette.SetQuery(string.Empty);
        Assert.Equal("Enter runs it, Esc closes", palette.Hint);
        _ = d.InjectText("undo");
        Assert.Equal("undo", field.Text);
        Assert.Equal("Undo", Labels(palette));

        // The lit row under the keys, the field focused (the palette takes them first), clamped
        // at both ends; a key with a modifier is not the palette's.
        palette.SetQuery(string.Empty);
        Assert.True(field.IsFocused);
        Assert.True(bed.Press(KeyCode.Down));
        Assert.Equal(1, palette.Lit);
        Assert.True(palette.Rows[1].HasClass("current"));
        Assert.False(palette.Rows[0].HasClass("current"));
        palette.Step(10);
        Assert.Equal(4, palette.Lit);
        for (int i = 0; i < 9; i++)
        {
            _ = bed.Press(KeyCode.Up);
        }

        Assert.Equal(0, palette.Lit);
        _ = bed.Press(KeyCode.Down, Events.KeyModCtrl);
        Assert.Equal(0, palette.Lit);

        // Enter on a disabled action refuses and keeps the palette open, saying so.
        palette.SetQuery("sav");
        Assert.True(bed.Press(KeyCode.Return));
        Assert.Equal(0, bench.Saves);
        Assert.True(palette.IsOpen);
        Assert.Equal("Save is not available now.", palette.Hint);
        Result refused = palette.Run(0);
        Assert.True(refused.IsError);
        Assert.Equal(ErrorCode.NotSupported, refused.Error);

        // Enabled: it runs and the palette closes.
        bench.Dirty = true;
        Assert.True(bed.Press(KeyCode.Return));
        Assert.Equal(1, bench.Saves);
        Assert.False(palette.IsOpen);

        // A closed popup leaves the tree.
        Assert.Null(content.Parent);

        // Opened again: the query empty, the field too; a row run by its place; Escape closes.
        Assert.True(palette.Open(bed.Root));
        Assert.Equal(string.Empty, field.Text);
        Assert.Equal("Save|Save As...|Reset Layout|Undo|Duplicate", Labels(palette));
        Assert.False(palette.Rows[0].HasClass("disabled"));
        Assert.True(palette.Run(2).IsOk);
        Assert.Equal(1, bench.Resets);
        Assert.False(palette.IsOpen);

        Assert.True(palette.Open(bed.Root));
        _ = bed.Press(KeyCode.Escape);
        Assert.False(palette.IsOpen);

        // Escape runs nothing.
        Assert.Equal(1, bench.Saves);
        Assert.Equal(1, bench.Resets);

        // Its close button at the search's end closes it too, and runs nothing.
        Assert.True(palette.Open(bed.Root));
        Assert.NotNull(palette.CloseButton);
        Assert.True(palette.CloseButton.HandleActivate());
        Assert.False(palette.IsOpen);
        Assert.Equal(1, bench.Saves);
        Assert.Equal(1, bench.Resets);
    }

    [Fact]
    public void ThePointerLightsARowAClickRunsItWithThePaletteClosedFirstAPressOutsideCloses()
    {
        EditorActionRegistry actions = new EditorActionRegistry();
        Bench bench = new Bench();
        Fill(actions, bench);

        // What the action sees as it runs: the palette closed already (it may open a dialog).
        CommandPalette? watched = null;
        bool openWhenRun = true;
        EditorActionDeclaration? undo = actions.Find("edit.undo");
        Assert.NotNull(undo);
        undo.Execute = _ => openWhenRun = watched!.IsOpen;

        PaletteBed bed = new PaletteBed();
        Node? content = MarkupFixtures.LoadMarkup(CommandPalette.MarkupPath);
        Assert.NotNull(content);

        CommandPalette palette = new CommandPalette(actions, content);
        watched = palette;
        Assert.True(palette.Open(bed.Root));

        // The markup's look is the editor's sheet; here the rows are given a size to be pointed
        // at.
        foreach (CommandPaletteRow row in palette.Rows)
        {
            row.EditLayoutStyle(s => s.Height = LayoutLength.Px(20.0f));
        }

        bed.Layout();

        // The pointer over a row lights it.
        CommandPaletteRow undoRow = palette.Rows[3];
        Float2 at = Middle(bed, undoRow);
        _ = bed.Dispatcher.InjectMouseMove(at);
        Assert.Equal(3, palette.Lit);
        Assert.True(undoRow.HasClass("current"));

        // A click runs it through the registry, the palette closed before it runs.
        bed.Click(at);
        Assert.False(openWhenRun);
        Assert.False(palette.IsOpen);

        // A click on a disabled row refuses: the palette stays, saying so.
        Assert.True(palette.Open(bed.Root));
        bed.Layout();
        bed.Click(Middle(bed, palette.Rows[0]));
        Assert.Equal(0, bench.Saves);
        Assert.True(palette.IsOpen);
        Assert.Equal("Save is not available now.", palette.Hint);

        // A press outside it closes it, running nothing.
        bed.Click(new Float2(10.0f, 690.0f));
        Assert.False(palette.IsOpen);
        Assert.Equal(0, bench.Saves);
        Assert.Equal(0, bench.Resets);
    }

    [Fact]
    public void WithNoFrameItNeverOpens()
    {
        EditorActionRegistry actions = new EditorActionRegistry();
        Assert.True(actions.Register(
            Declare("edit.undo", "Undo", "Take the last edit back", "Edit/Undo")));

        PaletteBed bed = new PaletteBed();
        CommandPalette palette = new CommandPalette(actions, null);
        Assert.False(palette.Open(bed.Root));
        Assert.False(palette.IsOpen);

        // Nothing to close.
        palette.Close();
        Result ran = palette.RunLit();
        Assert.True(ran.IsError);
        Assert.Equal(ErrorCode.NotFound, ran.Error);
    }

    private static EditorActionDeclaration Declare(string id, string label, string description,
        string menuPath) =>
        new EditorActionDeclaration(id, label, description, menuPath)
        {
            Execute = _ => { },
        };

    private static string Labels(CommandPalette palette)
    {
        StringBuilder text = new StringBuilder();
        foreach (EditorActionDeclaration row in palette.Shown)
        {
            if (text.Length != 0)
            {
                _ = text.Append('|');
            }

            _ = text.Append(row.Label);
        }

        return text.ToString();
    }

    /// The registry the suite runs over: Save (Ctrl+S, enabled while the bench is dirty), Save
    /// As, Reset Layout, Undo and Duplicate (its id holding "save").
    private static void Fill(EditorActionRegistry actions, Bench bench)
    {
        EditorActionDeclaration save = Declare("file.save", "Save", "Save the active page",
            "File/Save");
        save.Shortcut = EditorShortcut.Of("ctrl-s");
        save.Enabled = _ => bench.Dirty;
        save.Execute = _ => bench.Saves++;
        Assert.True(actions.Register(save));
        Assert.True(actions.Register(Declare("file.saveAs", "Save As...",
            "Save the active page under a new name", "File/Save As...")));

        EditorActionDeclaration reset = Declare("view.resetLayout", "Reset Layout",
            "Reset the panel layout to the default", "View/Reset Layout");
        reset.Execute = _ => bench.Resets++;
        Assert.True(actions.Register(reset));
        Assert.True(actions.Register(Declare("edit.undo", "Undo", "Take the last edit back",
            "Edit/Undo")));
        Assert.True(actions.Register(Declare("scene.entity.saveSelection", "Duplicate",
            "Copy the selection beside itself", "Scene/Entity/Duplicate")));
    }

    /// The middle of `node`, where the pointer reaches it (asserted: nothing lies over it). The
    /// popups first, as the dispatcher looks: the palette is one.
    private static Float2 Middle(PaletteBed bed, Node node)
    {
        Rect bounds = node.ScreenBounds;
        Assert.True((bounds.Width > 0.0f) && (bounds.Height > 0.0f), "laid out");

        Float2 at = new Float2(bounds.X + (bounds.Width * 0.5f),
            bounds.Y + (bounds.Height * 0.5f));
        // The dispatcher's own hit test, which looks through the popups first: the palette is
        // one. The Beef asked FindInPopups and the root in turn; NodeAt is that walk.
        Assert.Same(node, bed.Dispatcher.NodeAt(at));
        return at;
    }

    /// What the suite's actions count, and whether Save has anything to save.
    private sealed class Bench
    {
        public int Saves;

        public int Resets;

        public bool Dirty;
    }

    /// A GUI scene for the palette to open over, its keys and pointer as the user's.
    private sealed class PaletteBed
    {
        internal PaletteBed() => Root = GuiFixtures.NewScene(1000.0f, 700.0f);

        internal SceneRoot Root { get; }

        internal EventDispatcher Dispatcher => Root.EventDispatcher;

        internal bool Press(KeyCode key, uint modifiers = 0) =>
            Root.EventDispatcher.InjectKeyDown((uint)key, modifiers);

        /// Twice: the popup is sized by what it holds, then what it holds is placed in it.
        internal void Layout()
        {
            Root.UpdateLayout();
            Root.UpdateLayout();
        }

        internal void Click(Float2 at)
        {
            _ = Root.EventDispatcher.InjectMouseMove(at);
            _ = Root.EventDispatcher.InjectMouseDown(at, MouseButton.Left);
            _ = Root.EventDispatcher.InjectMouseUp(at, MouseButton.Left);
        }
    }
}
