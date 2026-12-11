using System;
using System.Text;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.Imaging;
using Diligent.VG;
using Diligent.VG.SVG;
using Xunit;

namespace Diligent.GUI.Tests;

/// One picture under one path, every load counted.
internal sealed class OnePicture : ResourceProvider
{
    public OwnedImageData Img { get; } = WidgetFixtures.MakeImage();

    public int Loads { get; set; }

    /// "later.png": a picture that arrives after it was first asked for.
    public bool LateReady { get; set; }

    public override ImageData? LoadImage(ReadOnlySpan<char> path)
    {
        ++Loads;
        if (path.Equals("later.png", StringComparison.Ordinal))
        {
            return LateReady ? Img : null;
        }

        return path.Equals("pic.png", StringComparison.Ordinal) ? Img : null;
    }

    public override bool LoadText(ReadOnlySpan<char> path, StringBuilder outText) => false;

    public override SVGDocument? LoadSvg(ReadOnlySpan<char> path) => null;
}

/// The simple widgets beyond the ported tests: each element type built by its tag through its GUI
/// table and its reflected properties set by a sheet's CSS names; the reflection's flags and access
/// names and each widget's role; a label's text followed by a binding and its access key underlined
/// only while access keys show; an image's `src` loaded once when first needed; an exponential
/// slider's press and its keys at the ends; a scroll bar's thumb no shorter than its least, dragged
/// from where it was grabbed; a splitter handle's value read and written as a separator's; Node's
/// default tooltip, drop hint and drag preview, and the preview's badge; the disclosure chevron
/// mirrored in right to left.
///
/// ALL ELEVEN CASES OF THE BEEF SUITE.
public class SimpleWidgetsTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    private static bool Near(double a, double b, double epsilon = 1.2e-5) =>
        System.Math.Abs(a - b)
            < epsilon * (1.0 + System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)));

    /// A new instance of `info`'s type made by its creator; null when it has none.
    private static Node? Make(GuiTypeInfo info) => info.Create() as Node;

    [Fact]
    public void EachElementTypeIsMadeByItsCreatorUnderItsTypesNameTheRestHaveNone()
    {
        GuiTypeInfo[] elements =
        [
            Label.StaticGuiType, RichText.StaticGuiType, Diligent.GUI.Image.StaticGuiType,
            Panel.StaticGuiType, ScrollView.StaticGuiType, Separator.StaticGuiType,
            Spacer.StaticGuiType, Splitter.StaticGuiType, Slider.StaticGuiType,
            ProgressBar.StaticGuiType, ScrollBar.StaticGuiType, ListBox.StaticGuiType,
        ];

        string[] tags =
        [
            "Label", "RichText", "Image", "Panel", "ScrollView", "Separator", "Spacer", "Splitter",
            "Slider", "ProgressBar", "ScrollBar", "ListBox",
        ];

        string[] cssTags =
        [
            "label", "richtext", "image", "panel", "scrollview", "separator", "spacer", "splitter",
            "slider", "progressbar", "scrollbar", "listbox",
        ];

        for (int i = 0; i < elements.Length; i++)
        {
            GuiTypeInfo info = elements[i];
            Assert.True(info.Tag == tags[i], $"{tags[i]}: tagged {info.Tag}");
            Assert.True(info.CanCreate);
            Node? made = Make(info);
            Assert.NotNull(made);
            Assert.Equal(info.Type, made.GetType());

            // An instance answers for its own type.
            Assert.Same(info, made.GuiType);

            // What a sheet selects it by.
            Assert.Equal(cssTags[i], ((UIWidget)made).Tag);
        }

        // Reflected, but no element: markup builds none of them by a tag.
        Assert.False(RangeWidget.StaticGuiType.CanCreate);
        Assert.False(SplitterHandle.StaticGuiType.CanCreate);
        Assert.False(DragPreview.StaticGuiType.CanCreate);
        Assert.Null(RangeWidget.StaticGuiType.Create());

        // Each answers for its own type, its base's table after it.
        Assert.True(Slider.StaticGuiType.Is(RangeWidget.StaticGuiType));
        Assert.True(RichText.StaticGuiType.Is(Label.StaticGuiType));
        Assert.True(DragPreview.StaticGuiType.Is(Label.StaticGuiType));
        Assert.False(Panel.StaticGuiType.Is(Label.StaticGuiType));
    }

    [Fact]
    public void ASheetSetsEachWidgetsReflectedPropertiesByTheirCSSNames()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        Label label = (Label)Make(Label.StaticGuiType)!;
        Separator separator = (Separator)Make(Separator.StaticGuiType)!;
        Spacer spacer = (Spacer)Make(Spacer.StaticGuiType)!;
        Splitter splitter = (Splitter)Make(Splitter.StaticGuiType)!;
        Slider slider = (Slider)Make(Slider.StaticGuiType)!;
        ProgressBar bar = (ProgressBar)Make(ProgressBar.StaticGuiType)!;
        ScrollBar scrollBar = (ScrollBar)Make(ScrollBar.StaticGuiType)!;
        ListBox list = (ListBox)Make(ListBox.StaticGuiType)!;
        Diligent.GUI.Image image =
            (Diligent.GUI.Image)Make(Diligent.GUI.Image.StaticGuiType)!;

        Node[] all = [label, separator, spacer, splitter, slider, bar, scrollBar, list, image];
        foreach (Node node in all)
        {
            root.AddChild(node);
        }

        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(
            styles,
            "label { text-overflow: ellipsis-start; line-clamp: 2; } "
            + "separator { thickness: 3; } spacer { size: 8; } "
            + "splitter { axis: vertical; weights: 1 3; } "
            + "slider { min: 10; max: 20; step: 2; page: 4; orientation: vertical; ticks: 5; } "
            + "progressbar { indeterminate: true; max: 4; value: 1; } "
            + "scrollbar { orientation: horizontal; page: 25; } "
            + "listbox { items: One|Two|Three; } "
            + "image { src: pic.png; object-fit: cover; object-position: right top;"
            + " image-color: #ff000080; }");

        styles.ApplyTree(root);

        Assert.Equal(TextOverflow.EllipsisStart, label.TextOverflow);
        Assert.Equal("ellipsis-start", label.TextOverflowName);
        Assert.Equal(2, label.LineClamp);
        Assert.True(Near(separator.Thickness, 3.0f));
        Assert.True(Near(spacer.Space, 8.0f));
        Assert.Equal(SplitterAxis.Vertical, splitter.Axis);
        Assert.Equal("1 3", splitter.WeightsText);
        Assert.True(Near(slider.Min, 10.0));
        Assert.True(Near(slider.Max, 20.0));
        Assert.True(Near(slider.Step, 2.0));

        // Into the new range.
        Assert.True(Near(slider.Value, 10.0));
        Assert.True(Near(slider.Page, 4.0));
        Assert.Equal(Orientation.Vertical, slider.Orientation);
        Assert.Equal(5, slider.Ticks);
        Assert.True(bar.Indeterminate);
        Assert.True(Near(bar.Ratio, 0.25));
        Assert.Equal(Orientation.Horizontal, scrollBar.Orientation);
        Assert.True(Near(scrollBar.Page, 25.0));

        // The page passes the range of 1.
        Assert.True(Near(scrollBar.ThumbProportion, 1.0f));
        Assert.Equal(3, list.ItemCount);
        Assert.Equal("Three", list.GetItem(2));
        Assert.Equal("One|Two|Three", list.ItemsText);
        Assert.Equal("pic.png", image.Source);
        Assert.Equal(ObjectFit.Cover, image.Fit);
        Assert.Equal("100% 0%", image.ObjectPositionName);
        Assert.True(Near(image.ImageColor.A, 128.0f / 255.0f));

        // The rule gone, each takes back its own.
        WidgetFixtures.UseSheet(styles, "panel { opacity: 1; }");
        styles.ApplyTree(root);
        Assert.Equal(TextOverflow.Clip, label.TextOverflow);
        Assert.True(Near(separator.Thickness, 1.0f));
        Assert.Equal(SplitterAxis.Horizontal, splitter.Axis);
        Assert.Equal(Orientation.Horizontal, slider.Orientation);
        Assert.False(bar.Indeterminate);
        Assert.Equal(ObjectFit.Fill, image.Fit);
        Assert.Equal("50% 50%", image.ObjectPositionName);
    }

    [Fact]
    public void TheReflectionCarriesEachPropertysFlagsAndAccessNameAndEachWidgetItsRole()
    {
        GuiPropertyInfo? text = Label.StaticGuiType.Find("text");
        Assert.NotNull(text);
        Assert.True(text.IsTranslatable);
        Assert.Equal("name", text.Access);

        // A tween's and a binding's name for it.
        Assert.NotNull(Label.StaticGuiType.Find("textColor"));
        Assert.NotNull(Label.StaticGuiType.FindCss("line-clamp"));

        // The range's, through the slider.
        GuiPropertyInfo? value = Slider.StaticGuiType.Find("value");
        Assert.NotNull(value);
        Assert.True(value.IsTwoWay);
        Assert.Equal("value", value.Access);
        Assert.Equal(typeof(double), value.ValueType);
        Assert.NotNull(Slider.StaticGuiType.FindCss("allow-greater"));

        // A progress bar hides its page.
        Assert.Null(ProgressBar.StaticGuiType.Find("page"));
        GuiPropertyInfo? handleMax = SplitterHandle.StaticGuiType.Find("max");
        Assert.NotNull(handleMax);
        Assert.False(handleMax.CanWrite);
        Assert.Equal("max", handleMax.Access);
        Assert.Equal("Space", Spacer.StaticGuiType.FindCss("size")!.Name);

        UIWidget[] widgets =
        [
            new Label(), new Diligent.GUI.Image(), new ScrollView(), new Separator(),
            new SplitterHandle(), new Slider(), new ProgressBar(), new ScrollBar(), new ListBox(),
            new Panel(), new RichText(), new DragPreview(),
        ];

        string[] roles =
        [
            "label", "image", "scrollview", "separator", "separator", "slider", "progress",
            "scrollbar", "list", "", "label", "label",
        ];

        for (int i = 0; i < widgets.Length; i++)
        {
            Assert.True(
                widgets[i].AccessRoleName == roles[i],
                $"{widgets[i].Tag}: {widgets[i].AccessRoleName}");
        }
    }

    [Fact]
    public void ALabelsTextIsFollowedByABindingAndItsAccessKeyUnderlinedOnlyWhileAccessKeysShow()
    {
        CachedFont font = new CachedFont(new MockFont(), null!);
        SceneRoot root = SceneFixtures.NewScene(200.0f, 100.0f);
        Label label = new Label
        {
            Font = font,
            Size = new Float2(100.0f, 20.0f),
        };

        root.AddChild(label);

        int runs = 0;
        string seen = string.Empty;
        using Effect effect = new Effect(() =>
        {
            runs++;
            seen = label.Text;
        });

        Assert.Equal(1, runs);
        label.Text = "File";

        // Its read followed it.
        Assert.Equal(2, runs);
        Assert.Equal("File", seen);

        // The same text: nothing to follow.
        label.Text = "File";
        Assert.Equal(2, runs);
        Assert.Equal(2u, effect.RunCount);

        // The F.
        label.SetMnemonicRange(0, 1);
        Rect area = new Rect(0.0f, 0.0f, 100.0f, 20.0f);
        _ = WidgetFixtures.DrawnVertices(label);

        // Access keys hidden.
        Assert.Empty(label.GetTextLayout().LayoutFor(area).Underlines);
        root.EventDispatcher.MnemonicsAlwaysShown = true;
        _ = WidgetFixtures.DrawnVertices(label);
        TextLayout shown = label.GetTextLayout().LayoutFor(area);
        Assert.Single(shown.Underlines);

        // One 6-wide glyph.
        Assert.True(Near(shown.Underlines[0].Rect.Width, 6.0f));

        // None.
        label.SetMnemonicRange(0, 0);
        Assert.Empty(label.GetTextLayout().LayoutFor(area).Underlines);
    }

    [Fact]
    public void AnImagesSrcLoadsThroughTheGUIsResourcesOnceWhenFirstNeeded()
    {
        OnePicture resources = new OnePicture();
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        root.Context.ResourceProvider = resources;
        Diligent.GUI.Image w = new Diligent.GUI.Image
        {
            Source = "pic.png",
        };

        // Not yet in a GUI.
        Assert.Equal(0, resources.Loads);
        Assert.False(w.IntrinsicSize.HasValue);
        root.AddChild(w);
        _ = root.UpdateLayout();
        Assert.Equal(1, resources.Loads);
        Assert.True(Near(w.Size.X, 4.0f));
        Assert.True(Near(w.Size.Y, 2.0f));
        _ = root.UpdateLayout();

        // Once.
        Assert.Equal(1, resources.Loads);

        // A path it has none for: no picture, asked again until one comes.
        w.Source = "other.png";
        _ = root.UpdateLayout();
        Assert.True(resources.Loads >= 2, $"loads {resources.Loads}");
        Assert.Null(w.Drawable);
        Assert.True(Near(w.Size.X, 0.0f));
    }

    [Fact]
    public void AnExponentialSlidersPressGoesByLogarithmAndItsKeysStopAtItsEnds()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        Slider s = new Slider
        {
            // The thumb's centre within x 10 to 90.
            Size = new Float2(100.0f, 20.0f),
            Min = 1.0,
            Max = 100.0,
            Exponential = true,
        };

        root.AddChild(s);
        EventDispatcher d = root.EventDispatcher;

        // Half way: the geometric middle.
        _ = d.InjectMouseDown(new Float2(50.0f, 10.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(50.0f, 10.0f), MouseButton.Left);
        Assert.True(Near(s.Value, 10.0, 1.0e-4));
        Assert.True(Near(s.Ratio, 0.5, 1.0e-4));
        s.RequestFocus();
        Assert.True(d.InjectKeyDown((uint)KeyCode.End));
        Assert.True(Near(s.Value, 100.0));

        // At its end: still its key.
        Assert.True(d.InjectKeyDown((uint)KeyCode.Right));
        Assert.True(Near(s.Value, 100.0));
        Assert.True(s.IsFocused);

        // With a modifier: not its.
        _ = d.InjectKeyDown((uint)KeyCode.Left, Events.KeyModShift);
        Assert.True(Near(s.Value, 100.0));
        Assert.True(d.InjectKeyDown((uint)KeyCode.Home));
        Assert.True(Near(s.Value, 1.0));
    }

    [Fact]
    public void AScrollBarsThumbIsNoShorterThanItsLeastAndDragsFromWhereItWasGrabbed()
    {
        SceneRoot root = SceneFixtures.NewScene(300.0f, 100.0f);
        ScrollBar bar = new ScrollBar
        {
            Orientation = Orientation.Horizontal,
            Size = new Float2(200.0f, 12.0f),
            Max = 1000.0,

            // A hundredth: 2 pixels, held at 16.
            Page = 10.0,
        };

        root.AddChild(bar);
        Assert.True(Near(bar.ThumbProportion, 0.01f));
        EventDispatcher d = root.EventDispatcher;

        // On the thumb (0 to 16): grabbed, no page.
        _ = d.InjectMouseDown(new Float2(8.0f, 6.0f), MouseButton.Left);
        Assert.True(Near(bar.Value, 0.0));

        // 92 of the 184 it travels: half the range less the page.
        _ = d.InjectMouseMove(new Float2(100.0f, 6.0f));
        Assert.True(Near(bar.Value, 495.0));
        _ = d.InjectMouseUp(new Float2(100.0f, 6.0f), MouseButton.Left);

        // Beyond the thumb a press pages: by its page, but never less than a key's step (a
        // twentieth of the range).
        _ = d.InjectMouseDown(new Float2(190.0f, 6.0f), MouseButton.Left);
        Assert.True(Near(bar.Value, 545.0));
        _ = d.InjectMouseUp(new Float2(190.0f, 6.0f), MouseButton.Left);
    }

    [Fact]
    public void ASplitterHandleReadsAsASeparatorWhoseValueIsWhereItStandsAndWritingItMovesIt()
    {
        SceneRoot root = SceneFixtures.NewScene(800.0f, 600.0f);
        root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        Splitter splitter = new Splitter();
        splitter.EditLayoutStyle(s =>
        {
            // 200 for the panes, beside one 6-wide handle.
            s.Width = LayoutLength.Px(206.0f);
            s.Height = LayoutLength.Px(100.0f);
        });

        Panel a = new Panel();
        Panel b = new Panel();
        splitter.AddChild(a);
        splitter.AddChild(b);
        root.AddChild(splitter);
        _ = root.UpdateLayout();
        SplitterHandle? handle = splitter.GetHandle(0);
        Assert.NotNull(handle);
        Assert.Equal(0, handle.Index);
        Assert.Same(splitter, handle.Splitter);
        Assert.True(handle.TabFocusable);
        Assert.True(handle.HasClass("horizontal"));
        Assert.Equal(Cursor.EwResize, handle.Cursor);
        Assert.True(Near(handle.Value, 50.0));
        int resized = 0;
        splitter.SetOnResized(() => resized++);
        handle.Value = 25.0;
        _ = root.UpdateLayout();
        Assert.True(Near(a.Size.X, 50.0f));
        Assert.True(Near(b.Size.X, 150.0f));
        Assert.True(Near(handle.Value, 25.0));
        Assert.Equal(1, resized);

        // Through the reflection, as a screen reader's value change comes.
        Assert.True(SplitterHandle.StaticGuiType.Find("value")!.Set(handle, 75.0));
        _ = root.UpdateLayout();
        Assert.True(Near(a.Size.X, 150.0f));
        splitter.Axis = SplitterAxis.Vertical;
        Assert.True(handle.HasClass("vertical"));
        Assert.False(handle.HasClass("horizontal"));
        Assert.Equal(Cursor.NsResize, handle.Cursor);
    }

    [Fact]
    public void NodesDefaultTooltipDropHintAndDragPreviewAreTheWidgetsOnes()
    {
        CachedFont font = new CachedFont(new MockFont(), null!);
        Label source = new Label
        {
            Font = font,
        };

        Tooltip? tip = source.CreateTooltipContent("Saves the file") as Tooltip;
        Assert.NotNull(tip);
        Assert.Equal("Saves the file", tip.Text);
        Assert.Equal("tooltip", tip.Tag);

        // Never steals pointer events.
        Assert.False(tip.HitTestVisible);
        Assert.True(Near(tip.Padding.Left, 6.0f));

        // Its own face.
        Assert.True(tip.BoxFills);

        Tooltip? hint = source.CreateDropHint("No room", true) as Tooltip;
        Assert.NotNull(hint);
        Assert.Equal("No room", hint.Text);
        Assert.True(hint.HasClass("drophint"));
        Assert.True(hint.HasClass("refused"));

        // In the source's font.
        Assert.Same(font, hint.Font);
        Node taken = source.CreateDropHint("Paint it", false);
        Assert.False(((UIWidget)taken).HasClass("refused"));

        DragPayload payload = new DragPayload();
        payload.Label = "Ace of spades";
        DragPreview? preview = source.CreateDragPreview(payload) as DragPreview;
        Assert.NotNull(preview);
        Assert.Equal("Ace of spades", preview.Text);
        Assert.Equal("dragpreview", preview.Tag);
        Assert.Same(font, preview.Font);
        Assert.Equal(DropEffect.Move, preview.Effect);

        // No text style to share: the preview keeps its own.
        Node plain = new Node();
        DragPreview? bare = plain.CreateDragPreview(payload) as DragPreview;
        Assert.NotNull(bare);
        Assert.Null(bare.Font);
    }

    [Fact]
    public void ADragPreviewsBadgeShowsWhatADropWouldDoAndNothingForAMove()
    {
        DragPreview preview = new DragPreview
        {
            Size = new Float2(120.0f, 24.0f),
        };

        // A move: no badge (and no text without a font).
        Assert.Equal(0, WidgetFixtures.DrawnVertices(preview));
        preview.OnDragPreviewEffect(DropEffect.Copy);
        Assert.Equal(DropEffect.Copy, preview.Effect);
        int copy = WidgetFixtures.DrawnVertices(preview);
        Assert.True(copy > 0);
        preview.OnDragPreviewEffect(DropEffect.None);

        // A barred circle draws more than a plus.
        Assert.True(WidgetFixtures.DrawnVertices(preview) > copy);
        preview.OnDragPreviewEffect(DropEffect.Move);
        Assert.Equal(0, WidgetFixtures.DrawnVertices(preview));
    }

    /// How far left, right, up and down the vertices `draw` makes reach (their fringe included).
    private static Rect Extent(Action<DrawContext> draw)
    {
        VGContext canvas = new VGContext();
        DrawContext dc = new DrawContext(canvas);
        draw(dc);
        Rect area = new Rect();
        bool first = true;
        foreach (VGVertex v in canvas.GetBatch().Vertices)
        {
            Rect p = new Rect(v.Position.X, v.Position.Y, 0.0f, 0.0f);
            area = first ? p : Rect.Merge(area, p);
            first = false;
        }

        return area;
    }

    [Fact]
    public void TheDisclosureChevronPointsTowardTheInlineEndClosedAndDownOpen()
    {
        // Centred on 10, 4 its half size.
        Rect area = new Rect(0.0f, 0.0f, 20.0f, 20.0f);
        Rect ltr = Extent(ctx => Disclosure.Draw(ctx, area, false, Color.White, false));
        Rect rtl = Extent(ctx => Disclosure.Draw(ctx, area, false, Color.White, true));
        Rect open = Extent(ctx => Disclosure.Draw(ctx, area, true, Color.White, false));
        Assert.True(ltr.Width > 0.0f);

        // Closed, its point (three quarters of a size ahead) reaches further than its back (half one
        // behind): it points right, and in right to left its mirror, left.
        Assert.True(ltr.Right - 10.0f > 10.0f - ltr.Left);
        Assert.True(Near(rtl.Left, 20.0f - ltr.Right));
        Assert.True(Near(rtl.Right, 20.0f - ltr.Left));
        Assert.True(Near(rtl.Y, ltr.Y));

        // Open, it is as wide as it is across both sides of its centre, and reaches further down
        // (three quarters of a size) than up (a half).
        Assert.True(Near(open.Left + open.Right, 20.0f));
        Assert.True(open.Bottom - 10.0f > 10.0f - open.Top);
        Assert.True(open.Width > ltr.Width);
    }
}
