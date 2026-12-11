using Xunit;

namespace Diligent.GUI.Tests;

// Bindings: a node's bindings follow what they read, on the GUI's frame; any reflected property
// binds by name, converted to its type; a widget's user-set state writes back; the GUI's data model
// holds named values; nothing subscribes by hand.

/// Bindings by name: a bound property follows what it read on the GUI's frame, a widget's user-set
/// state writes back, the conversions bindings make between values and properties' types, and a
/// text field written back.
///
/// ALL EIGHT CASES OF THE BEEF SUITE. The Beef's System.Variant plumbing is gone, as Bindings.cs
/// states: a property value is `object?` throughout, so TextVariant(x) is x, ConvertVariant is
/// GuiValue.TryCoerce, FormatVariant is GuiValue.Format and VariantsEqual is GuiValue.AreEqual,
/// and nothing is disposed.
public class BindingTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    private static bool Near(double a, double b) => System.Math.Abs(a - b) < 1e-6;

    [Fact]
    public void ABoundLabelFollowsItsSourceOnTheGUIsFrame()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Label label = new Label();
        root.AddChild(label);
        DataModel data = root.Context.Data;
        _ = data.Set("score", 3);

        Assert.True(label.BindProperty("text", () => data.Get("score")));

        // Bound at once.
        Assert.Equal("3", label.Text);

        _ = data.Set("score", 4);
        _ = data.Set("score", 5);

        // Waits for the frame.
        Assert.Equal("3", label.Text);
        Assert.True(root.NeedsFrame());
        root.Context.Update(SceneFixtures.Frame);
        Assert.Equal("5", label.Text);

        // Two changes, one run.
        Assert.Equal(1u, root.Context.LastBindingCount);

        root.Context.Update(SceneFixtures.Frame);
        Assert.Equal(0u, root.Context.LastBindingCount);

        // The same number: no change.
        _ = data.Set("score", 5.0);
        root.Context.Update(SceneFixtures.Frame);
        Assert.Equal(0u, root.Context.LastBindingCount);
    }

    [Fact]
    public void OneWidgetsStateDrivesAnothersWithNoSubscription()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Slider slider = new Slider();
        Label label = new Label();
        ProgressBar bar = new ProgressBar();
        root.AddChild(slider);
        root.AddChild(label);
        root.AddChild(bar);
        Slider s = slider;
        Assert.True(label.BindProperty("text", () => (float)s.Value));
        Assert.True(bar.BindProperty("value", () => s.Value));

        slider.Value = 0.25;
        root.Context.Update(SceneFixtures.Frame);
        Assert.Equal("0.25", label.Text);
        Assert.True(Near((float)bar.Value, 0.25f));
    }

    [Fact]
    public void AWidgetTheUserChangesWritesBackBothWaysWithoutALoop()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Slider slider = new Slider();
        root.AddChild(slider);
        DataModel data = root.Context.Data;
        _ = data.Set("volume", 0.5);
        Assert.True(slider.BindProperty("value", () => data.Get("volume")));
        Assert.True(slider.BindPropertyBack("value", v => data.Set("volume", v)));
        Assert.True(Near((float)slider.Value, 0.5f));

        // The user drags it.
        slider.Value = 0.75;
        root.Context.Update(SceneFixtures.Frame);

        // A range's value is a double.
        Assert.IsType<double>(data.Get("volume"));
        Assert.True(Near((double)data.Get("volume")!, 0.75));
        root.Context.Update(SceneFixtures.Frame);

        // Settled.
        Assert.Equal(0u, root.Context.LastBindingCount);

        // The game sets it.
        _ = data.Set("volume", 0.1);
        root.Context.Update(SceneFixtures.Frame);
        Assert.True(Near((float)slider.Value, 0.1f));
    }

    [Fact]
    public void OutsideASceneABindingRunsAtOnceItEndsWithItsNode()
    {
        SceneRoot root = SceneFixtures.NewScene();
        DataModel data = root.Context.Data;

        // Not in the scene.
        Label label = new Label();
        Assert.True(label.BindProperty("text", () => data.Get("name")));
        _ = data.Set("name", "Ada");
        Assert.Equal("Ada", label.Text);

        label.ClearBindings();
        _ = data.Set("name", "Bo");
        Assert.Equal("Ada", label.Text);

        {
            Label gone = new Label();
            root.AddChild(gone);
            Assert.True(gone.BindProperty("text", () => data.Get("name")));

            // Queued.
            _ = data.Set("name", "Cy");

            // WHERE THE BEEF TOOK THE NODE'S LAST REFERENCE, which freed it and with it the
            // bindings it owned, the port disposes it, and Dispose ends them: the scheduler holds
            // an Effect, not its node, so nothing else would.
            gone.Dispose();
        }

        // The queued binding went with its node.
        root.Context.Update(SceneFixtures.Frame);
        Assert.Equal(0u, root.Context.LastBindingCount);
    }

    [Fact]
    public void AnUnknownOrReadOnlyPropertyDoesNotBind()
    {
        Label label = new Label();
        Assert.False(label.BindProperty("nonesuch", () => null));
        Assert.False(label.BindPropertyBack("nonesuch", v => { }));
        Assert.Equal(0, label.BindingCount);
    }

    [Fact]
    public void ANameReadBeforeItIsSetIsFollowedAndTakesItsFirstValue()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Label label = new Label();
        root.AddChild(label);
        DataModel data = root.Context.Data;
        Assert.True(label.BindProperty("text", () => data.Get("later")));
        Assert.False(data.Has("later"));
        _ = data.Set("later", 9);
        root.Context.Update(SceneFixtures.Frame);
        Assert.Equal("9", label.Text);
    }

    [Fact]
    public void ValuesConvertToThePropertysTypeAndCompareAcrossNumbers()
    {
        Assert.Equal("3", GuiValue.Format(3.0));
        Assert.Equal("0.25", GuiValue.Format(0.25f));

        // Not 0.4000000059604645.
        Assert.Equal("0.4", GuiValue.Format(0.4f));
        Assert.Equal("2", GuiValue.Format(2.0f));
        Assert.Equal("true", GuiValue.Format(true));
        Assert.True(GuiValue.TryCoerce(0.5, typeof(float), out object? f));
        Assert.IsType<float>(f);
        Assert.True(NodeFixtures.Near((float)f!, 0.5f));
        Assert.True(GuiValue.TryCoerce(" 42 ", typeof(int), out object? i));
        Assert.IsType<int>(i);
        Assert.Equal(42, (int)i!);
        Assert.False(GuiValue.TryCoerce("abc", typeof(float), out object? none));
        Assert.Null(none);
        Assert.True(GuiValue.AreEqual(2, 2.0));
        Assert.False(GuiValue.AreEqual(2, "2"));
    }

    [Fact]
    public void ATextFieldWrittenBackKeepsItsCaret()
    {
        TextField field = new TextField
        {
            Text = "hello",
            Caret = 2,
        };

        // A binding writing back what was typed.
        field.Text = "hello";
        Assert.Equal(2, field.Caret);
    }
}
