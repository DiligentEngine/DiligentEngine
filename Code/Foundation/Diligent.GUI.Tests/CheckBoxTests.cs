using Diligent.Core;
using Diligent.VG;
using Xunit;

namespace Diligent.GUI.Tests;

/// CheckBox and ToggleSwitch: the button core as a toggle with an indicator part; a click toggles
/// and reports, code does not report; and the mixed state settles on a click.
///
/// ALL FIVE CASES OF THE BEEF SUITE, and both of RadioTests'.
public class CheckBoxTests
{
    private static bool Near(float a, float b) => TextFixtures.Near(a, b);

    /// A root 100 by 100 whose children each keep their own size.
    private static SceneRoot NewRoot()
    {
        SceneRoot root = SceneFixtures.NewScene(100.0f, 100.0f);

        // Each at its own size, rather than stretched.
        root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        return root;
    }

    private static void Click(EventDispatcher d)
    {
        d.InjectMouseDown(new Float2(10.0f, 10.0f), MouseButton.Left);
        d.InjectMouseUp(new Float2(10.0f, 10.0f), MouseButton.Left);
    }

    /// How many vertices `root` draws, laid out first.
    private static int Vertices(SceneRoot root)
    {
        root.UpdateLayout();
        VGContext canvas = new VGContext();
        root.Draw(new DrawContext(canvas));
        return canvas.GetBatch().Vertices.Count;
    }

    [Fact]
    public void Defaults()
    {
        CheckBox cb = new CheckBox();
        Assert.False(cb.Checked);
        Assert.True(cb.IsToggle);
        Assert.True(cb.TabFocusable);
        Assert.Equal("checkbox", cb.Tag);
        Assert.NotNull(cb.IndicatorPart);
    }

    [Fact]
    public void AClickTogglesItAndReportsCodesChangesDoNotReport()
    {
        SceneRoot root = NewRoot();
        CheckBox cb = new CheckBox();
        root.AddChild(cb);
        root.UpdateLayout();

        int changes = 0;
        bool last = false;
        cb.SetOnToggled(on =>
        {
            changes++;
            last = on;
        });

        EventDispatcher d = root.EventDispatcher;

        Click(d);
        Assert.True(cb.Checked);
        Assert.Equal(1, changes);
        Assert.True(last);

        Click(d);
        Assert.False(cb.Checked);
        Assert.Equal(2, changes);

        // Code's changes report nothing but to bindings.
        cb.Toggle();
        cb.Checked = false;
        Assert.Equal(2, changes);
    }

    [Fact]
    public void TheMixedStateShowsUntilSetAndAClickOnItChecksIt()
    {
        SceneRoot root = NewRoot();
        CheckBox cb = new CheckBox();
        root.AddChild(cb);
        root.UpdateLayout();

        cb.Indeterminate = true;
        Assert.True(cb.Indeterminate);
        Assert.NotEqual(0u, cb.WidgetStateFlags & WidgetStates.Indeterminate);

        // A click from the mixed state goes to CHECKED, not to unchecked.
        Click(root.EventDispatcher);
        Assert.True(cb.Checked);
        Assert.False(cb.Indeterminate);

        cb.Indeterminate = true;

        // A choice settles it, though the state was already checked.
        cb.Checked = true;
        Assert.False(cb.Indeterminate);
    }

    [Fact]
    public void ItsIndicatorDrawsTheBoxATickWhenCheckedABarWhenMixed()
    {
        SceneRoot root = NewRoot();
        CheckBox cb = new CheckBox();
        root.AddChild(cb);

        // The outline alone.
        int plain = Vertices(root);
        Assert.True(plain > 0);

        // The outline and the bar.
        cb.Indeterminate = true;
        int mixed = Vertices(root);
        Assert.True(mixed > plain);

        // The outline and the tick.
        cb.Checked = true;
        int ticked = Vertices(root);
        Assert.True(ticked > plain);

        // A STROKED TICK, NOT THE BAR'S RECTANGLE, so checked never reads as mixed.
        Assert.NotEqual(mixed, ticked);
    }

    [Fact]
    public void ASwitchTogglesLikeACheckBoxItsKnobMovingAlongTheTrack()
    {
        SceneRoot root = NewRoot();
        ToggleSwitch sw = new ToggleSwitch();
        root.AddChild(sw);
        root.UpdateLayout();

        Assert.Equal("switch", sw.Tag);
        Assert.True(Near(sw.Size.X, 36.0f));

        int off = Vertices(root);
        Assert.True(off > 0);

        Click(root.EventDispatcher);
        Assert.True(sw.Checked);

        // The same track and knob, the knob simply at the other end.
        Assert.Equal(off, Vertices(root));
    }

    [Fact]
    public void ARadiosClickChecksItAndASecondLeavesItChecked()
    {
        SceneRoot root = SceneFixtures.NewScene(100.0f, 100.0f);
        RadioButton r = new RadioButton();
        root.AddChild(r);
        root.UpdateLayout();

        int changes = 0;
        r.SetOnToggled(on => changes++);

        EventDispatcher d = root.EventDispatcher;
        Assert.Equal("radio", r.Tag);

        Click(d);
        Assert.True(r.Checked);
        Assert.NotEqual(0u, r.WidgetStateFlags & WidgetStates.Checked);

        // A SECOND CLICK LEAVES IT CHECKED, which is what makes it a radio.
        Click(d);
        Assert.True(r.Checked);
        Assert.Equal(1, changes);

        // Code may still clear it.
        r.Checked = false;
        Assert.False(r.Checked);
    }

    [Fact]
    public void ARadioDrawsItsRingPlusTheDotWhenChecked()
    {
        SceneRoot root = SceneFixtures.NewScene(100.0f, 100.0f);
        RadioButton r = new RadioButton();
        root.AddChild(r);

        int ring = Vertices(root);
        Assert.True(ring > 0);

        r.Checked = true;
        Assert.True(Vertices(root) > ring);
    }
}
