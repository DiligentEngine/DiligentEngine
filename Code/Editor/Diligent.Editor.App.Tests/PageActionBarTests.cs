using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.GUI;
using Xunit;

namespace Diligent.Editor.App.Tests;

/// A page's bar bound to the actions over that page: a click runs the action with the page as its
/// subject (not the active page); Sync shows the action's label and keys in the tooltip, enabled
/// and checked as the action answers over the page, two pages' bars each their own.
public class PageActionBarTests
{
    [Fact]
    public void AClickRunsTheActionOverItsOwnPageSyncShowsItsLabelKeysEnabledAndChecked()
    {
        EditorActionRegistry actions = new EditorActionRegistry();
        EditorActionDeclaration toggle = new EditorActionDeclaration("page.toggle", "Toggle")
        {
            Kind = EditorActionKind.Toggle,
            Shortcut = EditorShortcut.Of("ctrl-t"),
            Enabled = page => (page is BarPage ready) && ready.Ready,
            Checked = page => (page is BarPage on) && on.On,
        };

        toggle.Execute = page =>
        {
            BarPage bar = (BarPage)page!;
            bar.On = !bar.On;
            bar.Runs++;
        };

        Assert.True(actions.Register(toggle));

        BarPage first = new BarPage();
        BarPage second = new BarPage();
        ToolButton firstButton = new ToolButton { IsToggle = true };
        ToolButton secondButton = new ToolButton { IsToggle = true };

        PageActionBar firstBar = new PageActionBar(actions, first);
        PageActionBar secondBar = new PageActionBar(actions, second);
        firstBar.Bind(firstButton, "page.toggle");
        secondBar.Bind(secondButton, "page.toggle");

        // No such button in the markup: nothing bound.
        firstBar.Bind(null, "page.toggle");
        Assert.Equal(1, firstBar.Count);

        Assert.Equal("Toggle (Ctrl+T)", firstButton.TooltipText);
        Assert.False(firstButton.Enabled);

        first.Ready = true;
        firstBar.Sync();
        secondBar.Sync();
        Assert.True(firstButton.Enabled);

        // The other page's answer.
        Assert.False(secondButton.Enabled);

        Assert.True(firstButton.HandleActivate());
        Assert.Equal(1, first.Runs);
        Assert.Equal(0, second.Runs);
        firstBar.Sync();
        Assert.True(firstButton.Checked);
        Assert.False(secondButton.Checked);

        // The page's state, not the button's own toggle on a click: turned off on the page, the
        // next Sync unchecks it.
        first.On = false;
        firstBar.Sync();
        Assert.False(firstButton.Checked);
    }

    private sealed class BarPage : EditorPage
    {
        public bool Ready;

        public bool On;

        public int Runs;

        public override string Title => "bar";

        public override Result Save() => Result.Ok;
    }
}
