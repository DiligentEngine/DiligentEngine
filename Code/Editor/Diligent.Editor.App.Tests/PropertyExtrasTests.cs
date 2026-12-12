using Diligent.GUI;
using Xunit;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.App.Tests;

/// A grid's rows besides values: a notice row shows what its value says; an action row is a button
/// its value names, whose click commits the row as it is (the source's keeper runs the action),
/// and a read-only one neither enables its button nor commits.
public class PropertyExtrasTests
{
    [Fact]
    public void ANoticeSaysItsValueAnActionsClickCommitsItsRowAReadOnlyOneDoesNot()
    {
        PropertyBag bag = new PropertyBag(1);
        bag.Add("note", PropertyKind.String, new Variant("It has no collider")).Hint =
            NoticePropertyEditor.Hint;

        PropertyInfo bake = bag.Add("bake", PropertyKind.String, new Variant("Bake"));
        bake.Hint = ActionPropertyEditor.Hint;
        bake.Description = "Bakes the zone";

        bag.Add("locked", PropertyKind.String, new Variant("Clear")).Hint =
            ActionPropertyEditor.Hint;
        bag.FindInfo("locked")!.ReadOnly = true;

        int commits = 0;
        string committed = string.Empty;
        bag.SetOnCommit(commit =>
        {
            commits++;
            committed = commit.Path;
        });

        SceneRoot root = GuiFixtures.NewScene(400.0f, 300.0f);
        root.EditLayoutStyle(s => s.AlignItems = Align.Start);

        PropertyGrid grid = new PropertyGrid();
        grid.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(300.0f);
            s.Height = LayoutLength.Px(240.0f);
        });

        root.AddChild(grid);
        PropertyExtras.Register(grid.Editors);
        grid.Source = bag;
        root.UpdateLayout();

        NoticePropertyEditor? note = grid.FindEditor("note") as NoticePropertyEditor;
        Assert.NotNull(note);
        Assert.Equal("It has no collider", note.Text);

        ActionPropertyEditor? action = grid.FindEditor("bake") as ActionPropertyEditor;
        Assert.NotNull(action);
        Assert.Equal("Bake", action.Button.Text);
        Assert.Equal("Bakes the zone", action.Button.Tooltip);
        Assert.True(action.Button.Enabled);

        action.Run();
        Assert.Equal(1, commits);
        Assert.Equal("bake", committed);

        // Committed as it is.
        Assert.Equal("Bake", bag.GetValue("bake", 0).AsString);

        ActionPropertyEditor? locked = grid.FindEditor("locked") as ActionPropertyEditor;
        Assert.NotNull(locked);
        Assert.False(locked.Button.Enabled);
        locked.Run();
        Assert.Equal(1, commits);

        grid.Source = null;
    }
}
