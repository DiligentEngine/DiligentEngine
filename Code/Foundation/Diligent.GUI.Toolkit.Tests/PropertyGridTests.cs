using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Fonts;
using Xunit;
using static Diligent.GUI.ToolkitTests.ToolkitFixtures;

namespace Diligent.GUI.ToolkitTests;

/// A grid 300 by 240 in a root 400 by 300, over a bag of `objects` objects.
public sealed class GridBed
{
    public GridBed(int objects = 1)
    {
        Bag = new PropertyBag(objects);
        Root = NewRoot(400.0f, 300.0f);
        Root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        Grid.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(300.0f);
            s.Height = LayoutLength.Px(240.0f);
        });

        Root.AddChild(Grid);
    }

    public SceneRoot Root { get; }

    public PropertyGrid Grid { get; } = new PropertyGrid();

    public PropertyBag Bag { get; }

    public EventDispatcher D => Root.EventDispatcher!;

    public static Float2 Centre(Node node)
    {
        ArgumentNullException.ThrowIfNull(node);

        Rect r = node.ScreenBounds;
        return new Float2(r.X + (r.Width * 0.5f), r.Y + (r.Height * 0.5f));
    }

    /// Activates the item of `menu` saying `text`.
    public static void Activate(Menu menu, string text)
    {
        ArgumentNullException.ThrowIfNull(menu);

        for (int i = 0; i < menu.ChildCount; i++)
        {
            if ((menu.GetChildAt(i) is MenuItem item)
                && string.Equals(item.Text, text, StringComparison.Ordinal))
            {
                _ = item.HandleActivate();
                return;
            }
        }

        Assert.Fail("no such item");
    }

    public PropertyInfo Add(string path, PropertyKind kind, Variant value,
        string category = "")
    {
        PropertyInfo info = Bag.Add(path, kind, value);
        info.Category = category;
        return info;
    }

    public PropertyInfo Add(string path, PropertyKind kind) => Add(path, kind, default);

    public void Show()
    {
        Grid.Source = Bag;
        Frame();
    }

    public void Frame() => Root.UpdateLayout();

    /// The rows' paths, joined by spaces.
    public string Paths()
    {
        StringBuilder outText = new StringBuilder();
        for (int i = 0; i < Grid.RowCount; i++)
        {
            if (outText.Length != 0)
            {
                _ = outText.Append(' ');
            }

            _ = outText.Append(Grid.GetRow(i)!.Path);
        }

        return outText.ToString();
    }

    public bool PathsAre(string expected)
    {
        string paths = Paths();
        if (!string.Equals(paths, expected, StringComparison.Ordinal))
        {
            Console.WriteLine($"the rows: \"{paths}\"");
            return false;
        }

        return true;
    }

    /// The list's elements' values, as text, joined by spaces.
    public string Elements(string list, int objectIndex)
    {
        StringBuilder outText = new StringBuilder();
        for (int i = 0; i < Bag.ElementCount(list, objectIndex); i++)
        {
            if (outText.Length != 0)
            {
                _ = outText.Append(' ');
            }

            _ = outText.Append(
                Bag.GetValue(
                    string.Create(CultureInfo.InvariantCulture, $"{list}.{i}"),
                    objectIndex).ToString());
        }

        return outText.ToString();
    }
}

/// An editor two lines high, as a grid of values is.
public sealed partial class TwoLineEditor : PropertyEditor
{
    public TwoLineEditor() => EditLayoutStyle(s => s.Height = LayoutLength.Px(50.0f));

    public override bool IsMultiline => true;

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
    }
}

/// The property grid: a source's properties as rows, categories first-seen and groups folded by
/// path, a search keeping what holds a match, only the rows in view realised, one label split
/// dragged at any row, the wheel scrolling and never editing, and an edit as the source's gesture,
/// its row not rebound from its own previews.
public class PropertyGridTests
{
    [Fact]
    public void WhatHasNoCategoryFirstThenCategoriesAsTheyFirstComeGroupsStartFolded()
    {
        GridBed bed = new GridBed();
        _ = bed.Add("name", PropertyKind.String, new Variant("Lamp"));
        _ = bed.Add("intensity", PropertyKind.Float, new Variant(1.0), "Light");
        _ = bed.Add("position", PropertyKind.Group, default, "Transform");
        _ = bed.Add("position.x", PropertyKind.Float, new Variant(0.0));
        _ = bed.Add("position.y", PropertyKind.Float, new Variant(0.0));
        _ = bed.Add("color", PropertyKind.Float, new Variant(0.5), "Light");
        bed.Add("secret", PropertyKind.Bool, new Variant(false)).Visible = false;
        bed.Show();
        Assert.True(bed.PathsAre("name #Light intensity color #Transform position"));
        Assert.True(bed.Grid.GetRow(1)!.Category);
        Assert.True(bed.Grid.GetRow(5)!.HasChildren);
        Assert.False(bed.Grid.GetRow(5)!.Open);
        Assert.NotNull(bed.Grid.FindEditor("intensity"));

        // A group opened shows its parts a level in; the folding is by path, so it stays when the
        // source's properties are read again.
        bed.Grid.SetOpen("position", true);
        Assert.True(
            bed.PathsAre(
                "name #Light intensity color #Transform position position.x position.y"));
        Assert.Equal(1, bed.Grid.GetRow(6)!.Depth);
        bed.Bag.Add("scale", PropertyKind.Float, new Variant(1.0)).Category = "Transform";

        // Its category, set after it was added.
        bed.Bag.PropertiesChanged();
        Assert.True(
            bed.PathsAre(
                "name #Light intensity color #Transform position position.x position.y scale"));

        // A category closed hides what is in it.
        bed.Grid.SetOpen("#Light", false);
        Assert.True(
            bed.PathsAre("name #Light #Transform position position.x position.y scale"));
    }

    [Fact]
    public void ACategoryWhoseRowsAreAllHiddenHasNoHeaderAndHasOneAgainWhenOneShows()
    {
        GridBed bed = new GridBed();
        _ = bed.Add("name", PropertyKind.String, new Variant("Lamp"));
        bed.Add("warning", PropertyKind.String, new Variant(""), "Check").Visible = false;
        _ = bed.Add("intensity", PropertyKind.Float, new Variant(1.0), "Light");
        bed.Show();
        Assert.True(bed.PathsAre("name #Light intensity"));
        bed.Bag.FindInfo("warning")!.Visible = true;
        bed.Bag.PropertiesChanged();
        Assert.True(bed.PathsAre("name #Check warning #Light intensity"));
    }

    [Fact]
    public void TheChevronAHeadersClickAndLeftAndRightFoldAndUnfold()
    {
        GridBed bed = new GridBed();
        _ = bed.Add("offset", PropertyKind.Group, default, "Physics");
        _ = bed.Add("offset.x", PropertyKind.Float, new Variant(0.0));
        bed.Show();
        Assert.Equal(2, bed.Grid.RowCount);

        ItemRow? header = bed.Grid.RowForItem(0);
        Assert.NotNull(header);
        _ = bed.D.InjectMouseDown(GridBed.Centre(header!), MouseButton.Left);
        _ = bed.D.InjectMouseUp(GridBed.Centre(header!), MouseButton.Left);
        Assert.False(bed.Grid.IsOpen("#Physics"));
        Assert.Equal(1, bed.Grid.RowCount);
        bed.Grid.SetOpen("#Physics", true);
        bed.Frame();

        // The chevron: one fold per click (its press folds; the click after it does not reach the
        // header, which would unfold it again).
        Node? arrow = Chevron(bed.Grid.RowForItem(0));
        Assert.NotNull(arrow);
        _ = bed.D.InjectMouseDown(GridBed.Centre(arrow!), MouseButton.Left);
        _ = bed.D.InjectMouseUp(GridBed.Centre(arrow!), MouseButton.Left);
        Assert.False(bed.Grid.IsOpen("#Physics"));
        bed.Frame();
        arrow = Chevron(bed.Grid.RowForItem(0));
        Assert.NotNull(arrow);
        _ = bed.D.InjectMouseDown(GridBed.Centre(arrow!), MouseButton.Left);
        _ = bed.D.InjectMouseUp(GridBed.Centre(arrow!), MouseButton.Left);
        Assert.True(bed.Grid.IsOpen("#Physics"));
        bed.Frame();

        // The group's row selected, Right opens it and Left closes it.
        bed.Grid.SelectedItem = 1;
        bed.Grid.RequestFocus();
        _ = bed.D.InjectKeyDown((uint)KeyCode.Right);
        Assert.True(bed.Grid.IsOpen("offset"));
        Assert.Equal(3, bed.Grid.RowCount);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Left);
        Assert.False(bed.Grid.IsOpen("offset"));
    }

    [Fact]
    public void AClosedGroupSaysWhatItHoldsInALineWhereAnEditorWouldBeOpenItDoesNot()
    {
        GridBed bed = new GridBed();
        PropertyInfo shape = bed.Add("shape", PropertyKind.Group);
        shape.Summary = "Box, 2 x 1 x 2";
        _ = bed.Add("shape.width", PropertyKind.Float, new Variant(2.0));

        // Nothing to say: no line.
        _ = bed.Add("plain", PropertyKind.Group);
        _ = bed.Add("plain.x", PropertyKind.Float, new Variant(0.0));
        bed.Show();
        PropertyRowContent? row = bed.Grid.FindRowContent("shape");
        Assert.NotNull(row);
        Assert.NotNull(row!.Summary);
        Assert.True(row.Summary.Displayed);
        Assert.Equal("Box, 2 x 1 x 2", row.Summary.Text);
        Assert.True(
            row.Summary.ScreenBounds.X
                >= (row.Label.ScreenBounds.X + row.Label.ScreenBounds.Width));
        PropertyRowContent? plain = bed.Grid.FindRowContent("plain");
        Assert.NotNull(plain);
        Assert.False(plain!.Summary.Displayed);

        bed.Grid.SetOpen("shape", true);
        bed.Frame();
        row = bed.Grid.FindRowContent("shape");
        Assert.NotNull(row);
        Assert.False(row!.Summary.Displayed);
    }

    [Fact]
    public void ANoteShowsAfterItsRowsEditorWhichThenTakesOnlyItsOwnWidthARowWithoutOneHasNone()
    {
        GridBed bed = new GridBed();
        PropertyInfo mono = bed.Add("mono", PropertyKind.Bool, new Variant(false));
        mono.Note = "It is mono already";
        mono.ReadOnly = true;
        _ = bed.Add("loop", PropertyKind.Bool, new Variant(false));
        bed.Show();
        PropertyRowContent? row = bed.Grid.FindRowContent("mono");
        Assert.NotNull(row);
        Assert.True(row!.Note.Displayed);
        Assert.Equal("It is mono already", row.Note.Text);
        Assert.NotNull(row.Editor);
        Assert.True(row.Editor!.IsReadOnly);
        Rect editor = row.Editor.ScreenBounds;
        Assert.True(
            row.Note.ScreenBounds.X >= (editor.X + editor.Width),
            "after the editor, not over it");
        Assert.True(row.Note.ScreenBounds.Width > 0.0f, "the rest of the row");
        PropertyRowContent? plain = bed.Grid.FindRowContent("loop");
        Assert.NotNull(plain);
        Assert.False(plain!.Note.Displayed);
    }

    [Fact]
    public void ANoteBesideAWideEditorKeepsItsOwnWidthTheEditorTakesWhatIsLeft()
    {
        CachedFont font = new CachedFont(new SixFont(), null!);
        GridBed bed = new GridBed();
        PropertyInfo scale = bed.Add("scale", PropertyKind.Float, new Variant(2.0));
        scale.Note = "Twice";
        bed.Show();
        PropertyRowContent? row = bed.Grid.FindRowContent("scale");
        Assert.NotNull(row);
        Assert.True(row!.Note.Displayed);
        Assert.NotNull(row.Editor);

        // The bed has no font; a note measured with one has a width to keep.
        row.Note.Font = font;
        bed.Frame();

        // A number field measures as wide as its column; the short note must still show whole.
        float wants = row.Note.Measure(
            new LayoutConstraints(
                new Float2(0.0f, 0.0f),
                new Float2(1000.0f, 40.0f),
                new Float2(1000.0f, -1.0f),
                false,
                false)).X;
        Assert.True(wants > 0.0f);
        Rect note = row.Note.ScreenBounds;
        Assert.True(note.Width + 0.5f >= wants, "its own width, not an ellipsis");
        Rect editor = row.Editor!.ScreenBounds;
        Assert.True(editor.Width > 0.0f, "the editor keeps the rest");
        Assert.True(note.X >= (editor.X + editor.Width), "after the editor, not over it");
    }

    [Fact]
    public void ASearchKeepsMatchesByNameOrPathWithWhatHoldsThemOpenedTheFoldingStays()
    {
        GridBed bed = new GridBed();
        _ = bed.Add("name", PropertyKind.String, new Variant("Lamp"));
        _ = bed.Add("position", PropertyKind.Group, default, "Transform");
        bed.Add("position.x", PropertyKind.Float, new Variant(0.0)).DisplayName = "Along";
        _ = bed.Add("position.y", PropertyKind.Float, new Variant(0.0));
        _ = bed.Add("intensity", PropertyKind.Float, new Variant(1.0), "Light");
        bed.Show();
        bed.Grid.SetOpen("#Light", false);

        // By shown name, either case.
        bed.Grid.Filter = "ALONG";
        Assert.True(bed.PathsAre("#Transform position position.x"));

        // By path.
        bed.Grid.Filter = "position.y";
        Assert.True(bed.PathsAre("#Transform position position.y"));

        // In a closed category: opened while searching.
        bed.Grid.Filter = "inten";
        Assert.True(bed.PathsAre("#Light intensity"));

        // A group that matches keeps its own folding.
        bed.Grid.Filter = "position";
        Assert.True(bed.PathsAre("#Transform position"));
        bed.Grid.Filter = "nothing";
        Assert.Equal(0, bed.Grid.RowCount);

        bed.Grid.Filter = "";
        Assert.True(bed.PathsAre("name #Transform position #Light"));
    }

    [Fact]
    public void OnlyTheRowsInViewAreRealised()
    {
        GridBed bed = new GridBed();
        for (int i = 0; i < 500; i++)
        {
            _ = bed.Bag.Add(
                string.Create(CultureInfo.InvariantCulture, $"p{i}"),
                PropertyKind.Float,
                new Variant((double)i));
        }

        bed.Show();
        Assert.Equal(500, bed.Grid.RowCount);
        Assert.True(bed.Grid.VisibleRowCount > 5);
        Assert.True(bed.Grid.VisibleRowCount < 20);
        Assert.NotNull(bed.Grid.FindEditor("p0"));
        Assert.Null(bed.Grid.FindEditor("p400"));
        bed.Grid.ScrollToItem(400);
        bed.Frame();
        Assert.NotNull(bed.Grid.FindEditor("p400"));
        NumberPropertyEditor? editor = bed.Grid.FindEditor("p400") as NumberPropertyEditor;
        Assert.NotNull(editor);

        // A pooled editor shows its row's value.
        CheckNear(editor!.Field.Value, 400.0);
    }

    [Fact]
    public void ABagsOwnerIsToldOfEachPreviewAndOfAGestureGivenUp()
    {
        PropertyBag bag = new PropertyBag();
        _ = bag.Add("rough", PropertyKind.Float, new Variant(0.25));
        List<string> told = [];
        bag.SetOnPreview(path => told.Add(
            string.Create(
                CultureInfo.InvariantCulture, $"preview {path}={bag.GetValue(path, 0)}")));
        bag.SetOnCancel(path => told.Add(
            string.Create(
                CultureInfo.InvariantCulture, $"cancel {path}={bag.GetValue(path, 0)}")));
        bag.BeginEdit("rough");
        bag.PreviewEdit("rough", new PropertyWrite(new Variant(0.5)));
        bag.CancelEdit("rough");
        Assert.Equal(2, told.Count);
        Assert.Equal("preview rough=0.5", told[0]);

        // The value back by then.
        Assert.Equal("cancel rough=0.25", told[1]);
    }

    [Fact]
    public void AnEditIsOneGestureOfTheSourceItsRowKeepsItsEditorWhileItPreviews()
    {
        GridBed bed = new GridBed(2);
        PropertyInfo info = bed.Add("speed", PropertyKind.Float, new Variant(2.0));
        info.Step = 1.0;
        bed.Bag.SetValue("speed", 1, new Variant(5.0));
        KeptCommits kept = new KeptCommits();
        bed.Bag.SetOnCommit(kept.Keep);
        List<PropertyBag.Commit> commits = kept.Commits;

        // What an owner showing them live reads.
        List<double> previews = [];
        bed.Bag.SetOnPreview(path => previews.Add(FloatOf(bed.Bag, path, 0)));
        bed.Show();

        NumberPropertyEditor? editor = bed.Grid.FindEditor("speed") as NumberPropertyEditor;
        Assert.NotNull(editor);
        NumberField field = editor!.Field;
        Assert.True(field.IsMixed);

        Float2 centre = GridBed.Centre(field);
        Float2 at = new Float2(centre.X - 30.0f, centre.Y);
        _ = bed.D.InjectMouseDown(at, MouseButton.Left);
        _ = bed.D.InjectMouseMove(new Float2(at.X + 8.0f, at.Y));
        bed.Frame();
        Assert.Equal("speed", bed.Grid.EditPath);

        // Previewed on both.
        CheckNear(FloatOf(bed.Bag, "speed", 1), 4.0);
        _ = bed.D.InjectMouseMove(new Float2(at.X + 16.0f, at.Y));
        bed.Frame();
        CheckNear(field.Value, 6.0);
        _ = bed.D.InjectMouseUp(new Float2(at.X + 16.0f, at.Y), MouseButton.Left);
        bed.Frame();
        Assert.Empty(bed.Grid.EditPath);
        Assert.Single(commits);
        CheckNear(commits[0].Before[0].AsFloat, 2.0);
        CheckNear(commits[0].Before[1].AsFloat, 5.0);
        CheckNear(commits[0].After[1].AsFloat, 6.0);

        // Told of each preview as it went.
        Assert.Equal(2, previews.Count);
        CheckNear(previews[0], 4.0);
        CheckNear(previews[1], 6.0);
        Assert.False(field.IsMixed);

        // A value changed elsewhere (an undo) shows.
        bed.Bag.SetValue("speed", 0, new Variant(9.0));
        bed.Frame();
        Assert.True(field.IsMixed);
    }

    [Fact]
    public void TheLabelSplitIsDraggedAtAnyRowForEveryRowMirroredRightToLeft()
    {
        GridBed bed = new GridBed();

        // The grid away from the origin.
        bed.Root.Padding = new Thickness(50.0f, 30.0f, 0.0f, 0.0f);
        _ = bed.Add("a", PropertyKind.Float, new Variant(1.0));
        _ = bed.Add("b", PropertyKind.Float, new Variant(2.0));
        bed.Show();
        PropertyEditor? a = bed.Grid.FindEditor("a");
        PropertyEditor? b = bed.Grid.FindEditor("b");
        Assert.NotNull(a);
        Assert.NotNull(b);
        float before = a!.ScreenBounds.X;

        PropertyRowContent? row = b!.Parent as PropertyRowContent;
        Assert.NotNull(row);
        Float2 grip = GridBed.Centre(row!.SplitHandle);
        _ = bed.D.InjectMouseMove(grip);
        Assert.Equal(Cursor.EwResize, bed.D.Cursor);
        _ = bed.D.InjectMouseDown(grip, MouseButton.Left);
        _ = bed.D.InjectMouseMove(new Float2(grip.X + 60.0f, grip.Y));
        _ = bed.D.InjectMouseUp(new Float2(grip.X + 60.0f, grip.Y), MouseButton.Left);
        bed.Frame();

        // The split follows the pointer: 60 pixels further along the rows' width.
        float rows = bed.Grid.ContentBounds.Width;
        CheckNear(bed.Grid.LabelRatio, 0.4f + (60.0f / rows), 0.02);

        // The other row's editor moved too.
        Assert.True(a.ScreenBounds.X > (before + 50.0f));

        bed.Grid.LabelRatio = 0.05f;
        CheckNear(bed.Grid.LabelRatio, 0.1f);

        // Right to left the labels are at the right, the editors at the left.
        bed.Grid.LabelRatio = 0.4f;
        bed.Root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        bed.Frame();
        Rect box = bed.Grid.ScreenBounds;
        Assert.True(a.ScreenBounds.X < (box.X + 10.0f));
    }

    [Fact]
    public void TheWheelOverAnEditorScrollsTheGridAndNeverChangesAValue()
    {
        GridBed bed = new GridBed();
        for (int i = 0; i < 60; i++)
        {
            _ = bed.Bag.Add(
                string.Create(CultureInfo.InvariantCulture, $"p{i}"),
                PropertyKind.Float,
                new Variant(1.0));
        }

        bed.Show();
        NumberPropertyEditor? editor = bed.Grid.FindEditor("p0") as NumberPropertyEditor;
        Assert.NotNull(editor);
        editor!.Field.RequestFocus();
        _ = bed.D.InjectMouseWheel(
            GridBed.Centre(editor.Field), new Float2(0.0f, -3.0f));
        bed.Frame();
        CheckNear(FloatOf(bed.Bag, "p0", 0), 1.0);
        Assert.True(bed.Grid.ScrollOffset.Y > 0.0f);
    }

    /// A grid in a column that grows beside a fixed one, as a dialog lays one out: its rows, a
    /// category's header among them, take the width they are given, so the column gets the rest of
    /// the row, not a width a flex row has to shrink from unbounded (which left it none).
    [Fact]
    public void InAColumnThatGrowsBesideAFixedOneTheGridGetsTheRestOfTheRow()
    {
        SceneRoot root = NewRoot(800.0f, 400.0f);
        Panel split = new Panel();
        split.EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Row;
            s.Grow = 1.0f;
        });

        Panel held = new Panel();
        held.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(250.0f);
            s.Shrink = 0.0f;
        });

        Panel column = new Panel();
        column.EditLayoutStyle(s =>
        {
            s.Grow = 1.0f;
            s.MinWidth = LayoutLength.Px(0.0f);
            s.Direction = FlexDirection.Column;
        });

        PropertyGrid grid = new PropertyGrid();
        grid.EditLayoutStyle(s => s.Grow = 1.0f);
        PropertyBag bag = new PropertyBag();
        _ = bag.Add("name", PropertyKind.String, new Variant("Linux"));
        bag.Add("stageSymbols", PropertyKind.Bool, new Variant(false)).Category = "Build";
        column.AddChild(grid);
        split.AddChild(held);
        split.AddChild(column);
        root.AddChild(split);
        grid.Source = bag;
        root.UpdateLayout();
        root.UpdateLayout();
        CheckNear(held.ScreenBounds.Width, 250.0f);
        CheckNear(column.ScreenBounds.Width, 550.0f);
        CheckNear(grid.ScreenBounds.Width, 550.0f);
        grid.Source = null;
    }

    /// A multi-line editor's row is as tall as the editor, its name in the first line; other rows
    /// are a line, and the row after it starts below it. Read again, it keeps its height.
    [Fact]
    public void AMultilineEditorsRowIsAsTallAsTheEditorItsNameInTheFirstLine()
    {
        GridBed bed = new GridBed();
        bed.Grid.Editors.RegisterHint("two-lines", () => new TwoLineEditor());
        _ = bed.Add("before", PropertyKind.Float, new Variant(1.0));
        bed.Add("grid", PropertyKind.Group).Hint = "two-lines";
        _ = bed.Add("after", PropertyKind.Float, new Variant(2.0));
        bed.Show();
        PropertyEditor? tall = bed.Grid.FindEditor("grid");
        PropertyEditor? before = bed.Grid.FindEditor("before");
        PropertyEditor? after = bed.Grid.FindEditor("after");
        Assert.True((tall is TwoLineEditor) && (before != null) && (after != null));
        PropertyRowContent? row = tall!.Parent as PropertyRowContent;
        Assert.NotNull(row);

        // The editor and its 1px above and below.
        CheckNear(row!.Size.Y, 52.0f);
        CheckNear(tall.Size.Y, 50.0f);
        CheckNear(row.Label.Size.Y, PropertyRowContent.Line);
        CheckNear(before!.Parent!.Size.Y, PropertyRowContent.Line);

        // The next row starts below it, not over its second line.
        Rect bounds = row.ScreenBounds;
        CheckNear(after!.Parent!.ScreenBounds.Y, bounds.Y + bounds.Height);

        // Read again (as every refresh does), it keeps its height.
        bed.Grid.Refresh();
        bed.Frame();
        PropertyEditor? again = bed.Grid.FindEditor("grid");
        Assert.NotNull(again);
        CheckNear(again!.Parent!.Size.Y, 52.0f);
        CheckNear(
            bed.Grid.FindEditor("after")!.Parent!.ScreenBounds.Y,
            again.Parent.ScreenBounds.Y + 52.0f);
    }

    [Fact]
    public void AnApplicationsEditorForAHintAHintNoneTakesAndMarkupMakesAGrid()
    {
        GridBed bed = new GridBed();
        bed.Add("look", PropertyKind.Float, new Variant(1.0)).Hint = "toggle";
        bed.Show();
        Assert.IsType<NumberPropertyEditor>(bed.Grid.FindEditor("look"));
        bed.Grid.Editors.RegisterHint("toggle", () => new BoolPropertyEditor());
        bed.Grid.Refresh();
        bed.Frame();
        Assert.IsType<BoolPropertyEditor>(bed.Grid.FindEditor("look"));

        // A group hinted for an editor no one registered says so (a hinted group with rows of its
        // own shows them instead); one with no hint has no editor.
        bed.Add("falloff", PropertyKind.Group).Hint = "curve";
        _ = bed.Add("plain", PropertyKind.Group);
        bed.Frame();
        UnknownPropertyEditor? unknown =
            bed.Grid.FindEditor("falloff") as UnknownPropertyEditor;
        Assert.NotNull(unknown);
        Assert.Equal("No editor for curve", unknown!.Message);
        Assert.Null(bed.Grid.FindEditor("plain"));

        Node? made = Load("<PropertyGrid label-ratio=\"0.3\" indent-width=\"20\"/>");
        Assert.NotNull(made);
        PropertyGrid? grid = made as PropertyGrid;
        Assert.NotNull(grid);
        CheckNear(grid!.LabelRatio, 0.3f);
        CheckNear(grid.IndentWidth, 20.0f);
    }

    [Fact]
    public void AFloat3IsOneRowOfAFieldPerPartEachMixedAndEditedOnItsOwn()
    {
        GridBed bed = new GridBed(2);
        bed.Add("position", PropertyKind.Group, default, "Transform").Hint = "Float3";
        bed.Add("position.x", PropertyKind.Float, new Variant(1.0)).DisplayName = "X";
        bed.Add("position.y", PropertyKind.Float, new Variant(2.0)).DisplayName = "Y";
        bed.Add("position.z", PropertyKind.Float, new Variant(3.0)).DisplayName = "Z";

        // The objects differ in Y alone.
        bed.Bag.SetValue("position.y", 1, new Variant(7.0));
        KeptCommits kept = new KeptCommits();
        bed.Bag.SetOnCommit(kept.Keep);
        List<PropertyBag.Commit> commits = kept.Commits;
        bed.Show();

        // One row, no chevron, nothing under it.
        Assert.True(bed.PathsAre("#Transform position"));
        Assert.False(bed.Grid.GetRow(1)!.HasChildren);
        FloatsPropertyEditor? editor = bed.Grid.FindEditor("position") as FloatsPropertyEditor;
        Assert.NotNull(editor);
        Assert.Equal(3, editor!.PartCount);
        Assert.Equal("X", editor.GetPartLabel(0)!.Text);
        Assert.Equal("Z", editor.GetPartLabel(2)!.Text);
        NumberField x = editor.GetPart(0)!.Field;
        Assert.False(x.IsMixed);
        CheckNear(x.Value, 1.0);
        Assert.True(editor.GetPart(1)!.Field.IsMixed);
        Assert.False(editor.GetPart(2)!.Field.IsMixed);

        // A scrub of X writes X alone, on both, and keeps the row while it goes.
        x.Step = 1.0;
        Float2 centre = GridBed.Centre(x);
        Float2 at = new Float2(centre.X - 10.0f, centre.Y);
        _ = bed.D.InjectMouseDown(at, MouseButton.Left);
        _ = bed.D.InjectMouseMove(new Float2(at.X + 8.0f, at.Y));
        bed.Frame();
        Assert.Equal("position.x", bed.Grid.EditPath);
        Assert.Same(editor, bed.Grid.FindEditor("position"));
        _ = bed.D.InjectMouseUp(new Float2(at.X + 8.0f, at.Y), MouseButton.Left);
        bed.Frame();
        Assert.Single(commits);
        Assert.Equal("position.x", commits[0].Path);
        CheckNear(FloatOf(bed.Bag, "position.x", 1), 3.0);

        // Y kept its differences.
        CheckNear(FloatOf(bed.Bag, "position.y", 1), 7.0);
        Assert.True(editor.GetPart(1)!.Field.IsMixed);

        // A search for a part shows the row that holds it.
        bed.Grid.Filter = "position.z";
        Assert.True(bed.PathsAre("#Transform position"));
    }

    [Fact]
    public void AListShowsItsElementsTheFewestAnyObjectHasAndItsCountMixed()
    {
        GridBed bed = new GridBed(2);
        _ = bed.Bag.AddList("weights", PropertyKind.Float, new Variant(0.5), 3);
        bed.Show();
        ListPropertyEditor? list = bed.Grid.FindEditor("weights") as ListPropertyEditor;
        Assert.NotNull(list);
        Assert.Equal("3 elements", list!.CountLabel.Text);

        // A list starts folded.
        Assert.True(bed.PathsAre("weights"));
        bed.Grid.SetOpen("weights", true);
        Assert.True(bed.PathsAre("weights weights.0 weights.1 weights.2"));
        Assert.True(bed.Grid.GetRow(1)!.Element);
        Assert.Equal(1, bed.Grid.GetRow(1)!.Depth);

        // The second object with one more: the count is mixed, and the three both have show.
        bed.Bag.ResizeList("weights", 1, 4);
        bed.Frame();
        list = bed.Grid.FindEditor("weights") as ListPropertyEditor;
        Assert.NotNull(list);
        Assert.Equal(Toolkit.MixedValueText(), list!.CountLabel.Text);
        Assert.True(bed.PathsAre("weights weights.0 weights.1 weights.2"));
    }

    [Fact]
    public void AddPutsAnElementAtTheEndOfEachObjectsListAndOpensItAFullListCannot()
    {
        GridBed bed = new GridBed(2);
        PropertyInfo info = bed.Bag.AddList(
            "tags", PropertyKind.String, new Variant("new"), 1);
        info.MaxCount = 3;
        bed.Show();
        ListPropertyEditor? list = bed.Grid.FindEditor("tags") as ListPropertyEditor;
        Assert.NotNull(list);
        Assert.Equal("1 element", list!.CountLabel.Text);
        _ = bed.D.InjectMouseMove(GridBed.Centre(list.AddButton));
        _ = bed.D.InjectMouseDown(GridBed.Centre(list.AddButton), MouseButton.Left);
        _ = bed.D.InjectMouseUp(GridBed.Centre(list.AddButton), MouseButton.Left);
        bed.Frame();
        Assert.Equal(2, bed.Bag.ElementCount("tags", 0));
        Assert.Equal(2, bed.Bag.ElementCount("tags", 1));
        Assert.True(bed.Grid.IsOpen("tags"));
        Assert.True(bed.Grid.FindRow("tags.1") >= 0);

        list = bed.Grid.FindEditor("tags") as ListPropertyEditor;
        Assert.NotNull(list);
        _ = bed.D.InjectMouseDown(GridBed.Centre(list!.AddButton), MouseButton.Left);
        _ = bed.D.InjectMouseUp(GridBed.Centre(list.AddButton), MouseButton.Left);
        bed.Frame();
        list = bed.Grid.FindEditor("tags") as ListPropertyEditor;
        Assert.NotNull(list);
        Assert.Equal(3, bed.Bag.ElementCount("tags", 0));

        // Its most.
        Assert.False(list!.AddButton.Enabled);
    }

    [Fact]
    public void ABagsListOfGroupsEachElementItsFieldsAddedEditedMovedAndRemovedWhole()
    {
        GridBed bed = new GridBed(1);
        PropertyInfo info = bed.Bag.AddList("variants", PropertyKind.Group, default);
        info.MaxCount = 3;
        PropertyInfo? clip = bed.Bag.AddElementField(
            "variants", "clip", PropertyKind.String, new Variant(""));
        PropertyInfo? weight = bed.Bag.AddElementField(
            "variants", "weight", PropertyKind.Float, new Variant(1.0));
        Assert.NotNull(clip);
        Assert.NotNull(weight);
        weight!.HasRange = true;
        weight.Max = 100.0;

        // No such list.
        Assert.Null(bed.Bag.AddElementField("nothing", "x", PropertyKind.Float));
        bed.Bag.ResizeList("variants", 0, 2);
        Assert.Equal(2, bed.Bag.ElementCount("variants", 0));
        Assert.Equal(2L, IntOf(bed.Bag, "variants", 0));
        bed.Bag.SetValue("variants.0.clip", 0, new Variant("step"));
        bed.Bag.SetValue("variants.1.clip", 0, new Variant("scuff"));
        bed.Bag.SetValue("variants.1.weight", 0, new Variant(3.0));

        // An element is a group; its fields are its rows, each with what it says.
        List<PropertyInfo> elements = [];
        bed.Bag.GetProperties("variants", elements);
        Assert.Equal(2, elements.Count);
        Assert.Equal(PropertyKind.Group, elements[1].Kind);
        List<PropertyInfo> fields = [];
        bed.Bag.GetProperties("variants.1", fields);
        Assert.Equal(2, fields.Count);
        Assert.Equal("clip", fields[0].Name);
        Assert.True(fields[1].HasRange);
        CheckNear(FloatOf(bed.Bag, "variants.1.weight", 0), 3.0);

        // The grid shows it as any list: the count with Add, an element a group of its rows.
        bed.Show();
        Assert.IsType<ListPropertyEditor>(bed.Grid.FindEditor("variants"));

        // A field edited as the grid commits one.
        bed.Bag.BeginEdit("variants.0.weight");
        bed.Bag.CommitEdit("variants.0.weight", new PropertyWrite(new Variant(5.0)));
        CheckNear(FloatOf(bed.Bag, "variants.0.weight", 0), 5.0);

        // Added with its fields' new values; moved and removed whole.
        Assert.True(
            bed.Bag.EditList("variants", new ListEdit(ListEdit.ListOp.Insert, 2)));
        Assert.Equal(3, bed.Bag.ElementCount("variants", 0));
        CheckNear(FloatOf(bed.Bag, "variants.2.weight", 0), 1.0);

        // Its most.
        Assert.False(
            bed.Bag.EditList("variants", new ListEdit(ListEdit.ListOp.Insert, 3)));
        Assert.True(
            bed.Bag.EditList("variants", new ListEdit(ListEdit.ListOp.Move, 1, 0)));
        Assert.True(TextIs(bed.Bag, "variants.0.clip", 0, "scuff"));
        CheckNear(FloatOf(bed.Bag, "variants.0.weight", 0), 3.0);
        Assert.True(TextIs(bed.Bag, "variants.1.clip", 0, "step"));
        Assert.True(
            bed.Bag.EditList("variants", new ListEdit(ListEdit.ListOp.Remove, 0)));
        Assert.Equal(2, bed.Bag.ElementCount("variants", 0));
        Assert.True(TextIs(bed.Bag, "variants.0.clip", 0, "step"));
        CheckNear(FloatOf(bed.Bag, "variants.0.weight", 0), 5.0);
    }

    [Fact]
    public void AListOfSeveralTypesAddsTheOnePickedFromAMenu()
    {
        GridBed bed = new GridBed();
        PropertyInfo info = bed.Bag.AddList("effects", PropertyKind.String, new Variant(""));
        info.ElementTypes.Add("Flicker");
        info.ElementTypes.Add("Pulse");
        string asked = string.Empty;
        bed.Bag.SetOnListEdited((path, edit) => asked = edit.ElementType);
        bed.Show();
        ListPropertyEditor? list = bed.Grid.FindEditor("effects") as ListPropertyEditor;
        Assert.NotNull(list);
        _ = bed.D.InjectMouseDown(GridBed.Centre(list!.AddButton), MouseButton.Left);
        _ = bed.D.InjectMouseUp(GridBed.Centre(list.AddButton), MouseButton.Left);
        bed.Frame();
        Assert.NotNull(list.TypeMenu);
        GridBed.Activate(list.TypeMenu!, "Pulse");
        Assert.Equal("Pulse", asked);
        Assert.Equal(1, bed.Bag.ElementCount("effects", 0));
    }

    [Fact]
    public void AnElementsMenuInsertsRemovesAndMovesIt()
    {
        GridBed bed = new GridBed();
        _ = bed.Bag.AddList("steps", PropertyKind.Integer, new Variant(0L), 3);
        for (long i = 0; i < 3; i++)
        {
            bed.Bag.SetValue(
                string.Create(CultureInfo.InvariantCulture, $"steps.{i}"),
                0,
                new Variant(i + 1));
        }

        bed.Show();
        bed.Grid.SetOpen("steps", true);
        bed.Frame();
        Assert.Equal("1 2 3", bed.Elements("steps", 0));

        Assert.True(
            bed.Grid.OpenRowMenu(bed.Grid.FindRow("steps.0"), new Float2(20.0f, 20.0f)));
        GridBed.Activate(bed.Grid.RowMenu!, "Move down");
        Assert.Equal("2 1 3", bed.Elements("steps", 0));
        Assert.True(
            bed.Grid.OpenRowMenu(bed.Grid.FindRow("steps.2"), new Float2(20.0f, 20.0f)));
        GridBed.Activate(bed.Grid.RowMenu!, "Remove");
        Assert.Equal("2 1", bed.Elements("steps", 0));
        Assert.True(
            bed.Grid.OpenRowMenu(bed.Grid.FindRow("steps.1"), new Float2(20.0f, 20.0f)));
        GridBed.Activate(bed.Grid.RowMenu!, "Insert above");
        Assert.Equal("2 0 1", bed.Elements("steps", 0));

        // A list that may not move: its elements' Move items are disabled, and they show no grip.
        bed.Bag.FindInfo("steps")!.ListOps =
            (byte)(Toolkit.PropertyListAdd | Toolkit.PropertyListRemove);
        bed.Bag.PropertiesChanged();
        bed.Frame();
        Assert.True(
            bed.Grid.OpenRowMenu(bed.Grid.FindRow("steps.0"), new Float2(20.0f, 20.0f)));
        Menu menu = bed.Grid.RowMenu!;
        for (int i = 0; i < menu.ChildCount; i++)
        {
            if ((menu.GetChildAt(i) is MenuItem item)
                && string.Equals(item.Text, "Move down", StringComparison.Ordinal))
            {
                Assert.False(item.Enabled);
            }
        }

        ItemRow? row = bed.Grid.RowForItem(bed.Grid.FindRow("steps.0"));
        Assert.NotNull(row);
        Assert.False(((PropertyRowContent)row!.Content!).Grip.Displayed);
    }

    [Fact]
    public void AnElementsGripDragsItToAnotherPlaceInItsList()
    {
        GridBed bed = new GridBed();
        _ = bed.Bag.AddList("steps", PropertyKind.Integer, new Variant(0L), 4);
        for (long i = 0; i < 4; i++)
        {
            bed.Bag.SetValue(
                string.Create(CultureInfo.InvariantCulture, $"steps.{i}"),
                0,
                new Variant(i + 1));
        }

        bed.Show();
        bed.Grid.SetOpen("steps", true);
        bed.Frame();

        PropertyGrip Grip(string path)
        {
            ItemRow? row = bed.Grid.RowForItem(bed.Grid.FindRow(path));
            Assert.NotNull(row);
            return ((PropertyRowContent)row!.Content!).Grip;
        }

        Float2 Lower(string path)
        {
            Rect r = bed.Grid.RowForItem(bed.Grid.FindRow(path))!.ScreenBounds;
            return new Float2(r.X + 100.0f, r.Y + (r.Height * 0.75f));
        }

        PropertyGrip first = Grip("steps.0");
        Assert.True(first.Displayed);
        Float2 from = GridBed.Centre(first);
        _ = bed.D.InjectMouseMove(from);
        _ = bed.D.InjectMouseDown(from, MouseButton.Left);

        // Below the third: it goes third.
        _ = bed.D.InjectMouseMove(Lower("steps.2"));
        Assert.Equal(2, bed.Grid.ReorderTarget);
        _ = bed.D.InjectMouseUp(Lower("steps.2"), MouseButton.Left);
        bed.Frame();
        Assert.Equal("2 3 1 4", bed.Elements("steps", 0));

        // Let go off the list: nothing moves.
        PropertyGrip last = Grip("steps.3");
        Float2 lastAt = GridBed.Centre(last);
        _ = bed.D.InjectMouseDown(lastAt, MouseButton.Left);
        _ = bed.D.InjectMouseMove(new Float2(lastAt.X, 400.0f));
        Assert.Equal(-1, bed.Grid.ReorderTarget);
        _ = bed.D.InjectMouseUp(new Float2(lastAt.X, 400.0f), MouseButton.Left);
        Assert.Equal("2 3 1 4", bed.Elements("steps", 0));
    }

    [Fact]
    public void ARowDifferingFromItsDefaultIsMarkedSoIsWhatHoldsItAndRevertPutsEachObjectsBack()
    {
        GridBed bed = new GridBed(2);
        _ = bed.Add("size", PropertyKind.Float, new Variant(1.0));
        _ = bed.Add("offset", PropertyKind.Group, default, "Shape");
        _ = bed.Add("offset.x", PropertyKind.Float, new Variant(0.0));
        bed.Bag.SetDefault("size", new Variant(1.0));
        bed.Bag.SetDefault("offset.x", new Variant(0.0), 0);

        // The second's default differs.
        bed.Bag.SetDefault("offset.x", new Variant(4.0), 1);
        bed.Show();
        Assert.False(bed.Grid.IsRowChanged("size"));

        // The second object's x is not its default.
        Assert.True(bed.Grid.IsRowChanged("offset"));
        bed.Grid.SetOpen("offset", true);
        Assert.True(bed.Grid.IsRowChanged("offset.x"));

        // Changed, the row's content says so.
        bed.Bag.SetValue("size", 0, new Variant(3.0));
        bed.Frame();
        Assert.True(bed.Grid.IsRowChanged("size"));
        ItemRow? row = bed.Grid.RowForItem(bed.Grid.FindRow("size"));
        Assert.NotNull(row);
        Assert.True(((PropertyRowContent)row!.Content!).IsChanged);

        // The group's Revert puts back each object's own default.
        Assert.True(
            bed.Grid.OpenRowMenu(bed.Grid.FindRow("offset"), new Float2(20.0f, 20.0f)));
        GridBed.Activate(bed.Grid.RowMenu!, "Revert to default");
        bed.Frame();
        CheckNear(FloatOf(bed.Bag, "offset.x", 1), 4.0);
        Assert.False(bed.Grid.IsRowChanged("offset"));

        // Unchanged, its Revert is disabled.
        Assert.True(
            bed.Grid.OpenRowMenu(bed.Grid.FindRow("offset.x"), new Float2(20.0f, 20.0f)));
        Menu menu = bed.Grid.RowMenu!;
        for (int i = 0; i < menu.ChildCount; i++)
        {
            if (menu.GetChildAt(i) is MenuItem item)
            {
                Assert.False(item.Enabled);
            }
        }
    }

    [Fact]
    public void CopyAndPasteGoThroughTheSourceFromTheMenuOrTheKeysARefusalSaysWhy()
    {
        GridBed bed = new GridBed(2);
        MemoryClipboard clipboard = new MemoryClipboard();
        bed.D.Clipboard = clipboard;
        _ = bed.Add("speed", PropertyKind.Float, new Variant(2.5));
        _ = bed.Add("slow", PropertyKind.Float, new Variant(0.5));
        _ = bed.Add("name", PropertyKind.String, new Variant("Lamp"));
        string said = string.Empty;
        bed.Grid.SetOnMessage(text => said = text);
        int commits = 0;
        bed.Bag.SetOnCommit(commit => commits++);
        bed.Show();

        Assert.True(
            bed.Grid.OpenRowMenu(bed.Grid.FindRow("speed"), new Float2(20.0f, 20.0f)));
        GridBed.Activate(bed.Grid.RowMenu!, "Copy");
        Assert.Equal("2.5", clipboard.Text);
        Assert.True(
            bed.Grid.OpenRowMenu(bed.Grid.FindRow("slow"), new Float2(20.0f, 20.0f)));
        GridBed.Activate(bed.Grid.RowMenu!, "Paste");

        // Into each object.
        CheckNear(FloatOf(bed.Bag, "slow", 1), 2.5);

        // One undo entry.
        Assert.Equal(1, commits);

        // The keys on the focused row: Ctrl+C on the name, Ctrl+V on the speed, which refuses it.
        bed.Grid.SelectedItem = bed.Grid.FindRow("name");
        bed.Grid.RequestFocus();
        _ = bed.D.InjectKeyDown((uint)KeyCode.C, Events.KeyModCtrl);
        Assert.Equal("Lamp", clipboard.Text);
        bed.Grid.SelectedItem = bed.Grid.FindRow("speed");
        _ = bed.D.InjectKeyDown((uint)KeyCode.V, Events.KeyModCtrl);
        CheckNear(FloatOf(bed.Bag, "speed", 0), 2.5);
        Assert.Equal("\"Lamp\" is no number", said);
        Assert.Equal(1, commits);
        bed.D.Clipboard = null;
    }

    [Fact]
    public void TheToolkitsSheetGivesTheRowBeingEditedTheQuietRowToneNotTheViewsFallbackBlue()
    {
        GridBed bed = new GridBed();
        _ = bed.Add("speed", PropertyKind.Float, new Variant(1.0));
        bed.Show();
        StyleManager styles = new StyleManager();
        StyleSheet sheet = new StyleSheet();
        string theme = string.Create(
            CultureInfo.InvariantCulture,
            $"{Theme.DefaultThemeCSS}\n{Toolkit.ToolkitSheetCSS()}\n:root {{ --row-hover: #102030; }}");
        CSSParser.Parse(theme, sheet);
        styles.UserAgentSheet = sheet;
        styles.ApplyTree(bed.Root);
        PartStyle current = bed.Grid.GetPartStyle("selection");
        Assert.True(current.HasBackground);
        CheckNear(current.Box.BackgroundColor.R, 0x10 / 255.0f, 0.01);
        CheckNear(current.Box.BackgroundColor.G, 0x20 / 255.0f, 0.01);
        CheckNear(current.Box.BackgroundColor.B, 0x30 / 255.0f, 0.01);
    }

    [Fact]
    public void TheRowWhoseEditorTakesTheFocusIsTheCurrentOneWhateverTheEditor()
    {
        GridBed bed = new GridBed();
        _ = bed.Add("name", PropertyKind.String, new Variant("Crate"));
        _ = bed.Add("speed", PropertyKind.Float, new Variant(1.0));
        bed.Show();

        // A text field's editor, a number field's: both are text fields underneath.
        Node Field(string path)
        {
            PropertyEditor? editor = bed.Grid.FindEditor(path);
            Assert.NotNull(editor);
            for (int i = 0; i < editor!.ChildCount; i++)
            {
                if (editor.GetChildAt(i) is TextField field)
                {
                    return field;
                }
            }

            Assert.Fail("no text field");
            return null!;
        }

        int RowOf(string path)
        {
            for (int i = 0; i < bed.Grid.RowCount; i++)
            {
                if (string.Equals(bed.Grid.GetRow(i)!.Path, path, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        Assert.False(bed.Grid.IsItemSelected(RowOf("name")));
        Field("name").RequestFocus();
        Assert.True(bed.Grid.IsItemSelected(RowOf("name")));
        Field("speed").RequestFocus();
        Assert.True(bed.Grid.IsItemSelected(RowOf("speed")));
        Assert.False(bed.Grid.IsItemSelected(RowOf("name")));
    }

    [Fact]
    public void AReferenceIsItsGuidsTextByDefaultAPasteTakesAGuidOrNothing()
    {
        GridBed bed = new GridBed();
        _ = bed.Add("mesh", PropertyKind.Reference, new Variant(""));
        bed.Show();

        // An application registers its slot.
        Assert.IsType<StringPropertyEditor>(bed.Grid.FindEditor("mesh"));
        Assert.True(
            bed.Bag.PasteValue(
                "mesh",
                " 00001234-0000-0000-0000-000000005678 ",
                out string reason));
        Assert.True(TextIs(bed.Bag, "mesh", 0, "00001234-0000-0000-0000-000000005678"));
        Assert.False(bed.Bag.PasteValue("mesh", "wood", out reason));
        Assert.Equal("\"wood\" is no guid", reason);

        // Nothing: cleared.
        Assert.True(bed.Bag.PasteValue("mesh", "", out reason));
        Assert.True(TextIs(bed.Bag, "mesh", 0, ""));
    }

    [Fact]
    public void TheApplicationAddsToARowsMenuAfterTheGridsItemsAHeadersMenuIsItsAlone()
    {
        GridBed bed = new GridBed();
        _ = bed.Add("intensity", PropertyKind.Float, new Variant(1.0), "Light");
        bed.Show();
        int header = bed.Grid.FindRow("#Light");
        Assert.True(header >= 0);

        // A header has no menu of its own.
        Assert.False(bed.Grid.OpenRowMenu(header, new Float2(20.0f, 20.0f)));

        string asked = string.Empty;
        bed.Grid.SetOnRowMenu((menu, row) =>
        {
            string path = row.Path;
            _ = row.Category
                ? menu.AddItem("Remove Component", () => asked = path)
                : menu.AddItem("Inspect", () => asked = path);
        });

        Assert.True(bed.Grid.OpenRowMenu(header, new Float2(20.0f, 20.0f)));
        GridBed.Activate(bed.Grid.RowMenu!, "Remove Component");
        Assert.Equal("#Light", asked);

        Assert.True(
            bed.Grid.OpenRowMenu(bed.Grid.FindRow("intensity"), new Float2(20.0f, 20.0f)));
        Menu rowMenu = bed.Grid.RowMenu!;
        MenuItem? last = null;
        for (int i = 0; i < rowMenu.ChildCount; i++)
        {
            if (rowMenu.GetChildAt(i) is MenuItem item)
            {
                last = item;
            }
        }

        Assert.NotNull(last);

        // After Copy, Paste and Revert.
        Assert.Equal("Inspect", last!.Text);
        GridBed.Activate(rowMenu, "Inspect");
        Assert.Equal("intensity", asked);
    }

    [Fact]
    public void AValueBeingTypedIsKeptAsTheSourcesValuesRefreshAndReturnCommitsIt()
    {
        GridBed bed = new GridBed();
        _ = bed.Add("speed", PropertyKind.Float, new Variant(1.0));
        bed.Show();
        ItemRow? row = bed.Grid.RowForItem(0);
        Assert.NotNull(row);
        NumberField? field = null;
        List<Node> stack = [row!];
        while ((stack.Count != 0) && (field == null))
        {
            Node node = stack[^1];
            stack.RemoveAt(stack.Count - 1);
            field = node as NumberField;
            for (int i = 0; i < node.ChildCount; i++)
            {
                Node? child = node.GetChildAt(i);
                if (child != null)
                {
                    stack.Add(child);
                }
            }
        }

        Assert.NotNull(field);
        _ = bed.D.InjectMouseDown(GridBed.Centre(field!), MouseButton.Left);
        _ = bed.D.InjectMouseUp(GridBed.Centre(field!), MouseButton.Left);
        _ = bed.D.InjectKeyDown((uint)KeyCode.A, Events.KeyModCtrl);
        _ = bed.D.InjectText("7.5");
        Assert.True(field!.IsEditing);

        // A refresh mid-typing (an inspector re-reads its values each frame): the text stays.
        bed.Bag.SetValue("speed", 0, new Variant(1.0));
        bed.Frame();
        Assert.Equal("7.5", field.Text);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Return);
        bed.Frame();
        CheckNear(FloatOf(bed.Bag, "speed", 0), 7.5);
    }

    // Further cases: a category's row is a header with no editor, the folded state reads back as
    // toggled, and the indent widens with depth.
    [Fact]
    public void ACategoryRowIsAHeaderAndTheIndentWidensANestedRow()
    {
        GridBed bed = new GridBed();
        _ = bed.Add("outer", PropertyKind.Group, default, "Shape");
        _ = bed.Add("outer.inner", PropertyKind.Group);
        _ = bed.Add("outer.inner.x", PropertyKind.Float, new Variant(1.0));
        bed.Show();
        Assert.True(bed.Grid.IsOpen("#Shape"));
        Assert.False(bed.Grid.IsOpen("outer"));
        bed.Grid.ToggleOpen("outer");
        bed.Grid.ToggleOpen("outer.inner");
        Assert.True(bed.PathsAre("#Shape outer outer.inner outer.inner.x"));
        Assert.Equal(2, bed.Grid.GetRow(3)!.Depth);
        ItemRow? header = bed.Grid.RowForItem(0);
        Assert.IsType<PropertyCategoryContent>(header!.Content);
        Assert.Null(bed.Grid.FindEditor("#Shape"));
        bed.Grid.IndentWidth = -5.0f;
        CheckNear(bed.Grid.IndentWidth, 0.0f);
    }

    [Fact]
    public void ASheetSetsTheColumnARowKeepsForAGroupsArrow()
    {
        GridBed bed = new GridBed();
        _ = bed.Add("speed", PropertyKind.Float, new Variant(1.0));
        bed.Show();
        StyleManager styles = new StyleManager();
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse("propertygrid { arrow-size: 10px; }", sheet);
        styles.StyleSheet = sheet;
        styles.ApplyTree(bed.Root);
        bed.Frame();
        CheckNear(bed.Grid.ArrowSize, 10.0f);
        PropertyEditor? editor = bed.Grid.FindEditor("speed");
        Assert.NotNull(editor);
        PropertyRowContent? content = editor!.Parent as PropertyRowContent;
        Assert.NotNull(content);
        Label name = content!.Label;
        Assert.Equal("propertyname", name.Tag);

        // The name after the 10 px column and its 2 px gap.
        CheckNear(
            name.ScreenBounds.X - content.ScreenBounds.X - content.Padding.Left, 12.0f);
    }

    [Fact]
    public void ANameLongerThanItsColumnEndsInAnEllipsisInsideTheColumn()
    {
        GridBed bed = new GridBed();
        _ = bed.Add(
            "aVeryLongPropertyNameThatCannotFitItsColumn",
            PropertyKind.Float,
            new Variant(1.0));
        bed.Show();
        PropertyEditor? editor = bed.Grid.FindEditor(
            "aVeryLongPropertyNameThatCannotFitItsColumn");
        Assert.NotNull(editor);
        PropertyRowContent? content = editor!.Parent as PropertyRowContent;
        Assert.NotNull(content);
        Label name = content!.Label;
        Assert.Equal("propertyname", name.Tag);
        Assert.Equal(TextOverflow.Ellipsis, name.TextOverflow);

        // Its box ends before the editor starts.
        Assert.True(
            (name.ScreenBounds.X + name.ScreenBounds.Width) <= editor.ScreenBounds.X);
    }

    /// A row bound again to the property it shows asks for no layout: what each read of the source
    /// does to every row.
    [Fact]
    public void ARowBoundAgainToThePropertyItShowsAsksForNoLayout()
    {
        GridBed bed = new GridBed();
        _ = bed.Add("name", PropertyKind.String, new Variant("Lamp"));
        _ = bed.Add("intensity", PropertyKind.Float, new Variant(1.0), "Light");
        bed.Show();
        PropertyRowContent? content = bed.Grid.FindRowContent("intensity");
        Assert.NotNull(content);
        PropertyRow? row = bed.Grid.GetRow(bed.Grid.FindRow("intensity"));
        Assert.NotNull(row);
        Assert.False(content!.IsLayoutDirty);
        content.Show(row!);
        Assert.False(content.IsLayoutDirty);
        Assert.False(bed.Root.HasLayoutDirtyDescendant);
    }

    // The first chevron in `node`'s subtree (depth first), or null.
    private static Node? Chevron(Node? node)
    {
        if (node == null)
        {
            return null;
        }

        if (node is TreeArrow)
        {
            return node;
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? found = Chevron(node.GetChildAt(i));
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }
}
