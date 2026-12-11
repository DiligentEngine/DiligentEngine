using System;
using System.Text;
using Diligent.Fonts;
using Diligent.Imaging;
using Diligent.VG.SVG;
using Xunit;

namespace Diligent.GUI.Tests;

/// A resource provider that hands out one image, recording the requested path.
internal sealed class ThemeResources : ResourceProvider
{
    public ThemeResources()
    {
        byte[] pixels = [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 255, 255, 255, 255];
        Img = new OwnedImageData(2, 2, PixelFormat.RGBA8, pixels);
    }

    public OwnedImageData Img { get; }

    public string LastPath { get; set; } = string.Empty;

    public override ImageData? LoadImage(ReadOnlySpan<char> path)
    {
        LastPath = path.ToString();
        return Img;
    }

    public override bool LoadText(ReadOnlySpan<char> path, StringBuilder outText) => false;

    public override SVGDocument? LoadSvg(ReadOnlySpan<char> path) => null;
}

/// A font service that hands out one font (the mock's), recording the requested family and size.
internal sealed class ThemeFontService : IFontService
{
    public CachedFont Font { get; } = new CachedFont(new MockFont(), null!);

    public string LastFamily { get; set; } = string.Empty;

    public float LastSize { get; set; }

    public string DefaultFontFamily => "mock";

    public CachedFont? GetFont(float pixelHeight) => Font;

    public CachedFont? GetFont(string familyName, float pixelHeight)
    {
        LastFamily = familyName;
        LastSize = pixelHeight;
        return Font;
    }

    public ImageData? GetAtlasTexture(CachedFont? font) => null;

    public ImageData? GetAtlasTexture(string familyName, float pixelHeight) => null;

    public void ReleaseFont(CachedFont? font)
    {
    }

    public bool HasFamily(string familyName) => false;
}

/// The theme's sheets: a widget part's (::part) rules resolved apart from the widget's own, a
/// sheet's colours, pictures and fonts reaching a label, every widget with text, and the faces
/// widgets draw for themselves; the default theme restyling the standard widgets, its tokens
/// following the user's scheme, and a skin's radius token rounding its control.
///
/// ALL FIFTEEN CASES OF THE BEEF SUITE.
public class ThemeTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    /// A new label styled by `css` (with `resources` when given).
    private static Label ApplyCSS(string css, ResourceProvider? resources = null)
    {
        Label label = new Label();
        StyleManager manager = new StyleManager();
        WidgetFixtures.UseSheet(manager, css);
        if (resources != null)
        {
            manager.ResourceProvider = resources;
        }

        manager.ApplyTo(label);
        return label;
    }

    [Fact]
    public void PseudoElementPartRulesResolveSeparatelyFromTheElementStyle()
    {
        UIWidget w = new UIWidget
        {
            Tag = "slider",
        };

        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "slider { background-color: #00ff00; } "
            + "slider::fill { background-color: #ff0000; } "
            + "slider::thumb { background-color: #0000ff; }", sheet);

        // The element's own style has only the non-pseudo declaration.
        ResolvedStyle main = new ResolvedStyle();
        sheet.Resolve(w, main);
        Assert.Equal("#00ff00", main.Get("background-color"));

        // Each part resolves its own cascade.
        ResolvedStyle fill = new ResolvedStyle();
        sheet.Resolve(w, new MediaContext(), true, "fill", null, fill);
        Assert.Equal("#ff0000", fill.Get("background-color"));
        ResolvedStyle thumb = new ResolvedStyle();
        sheet.Resolve(w, new MediaContext(), true, "thumb", null, thumb);
        Assert.Equal("#0000ff", thumb.Get("background-color"));

        // A part with no rule resolves to nothing.
        ResolvedStyle none = new ResolvedStyle();
        sheet.Resolve(w, new MediaContext(), true, "track", null, none);
        Assert.False(none.Has("background-color"));
    }

    [Fact]
    public void TheDefaultThemeCarriesPseudoElementPartRules()
    {
        // Sanity: the built-in themes actually contain ::part rules a Slider/Window can pick up. A
        // part inherits its widget's style (its tokens, from :root).
        StyleSheet dark = new StyleSheet();
        CSSParser.Parse(Theme.DefaultThemeCSS, dark);
        UIWidget slider = new UIWidget
        {
            Tag = "slider",
        };

        ResolvedStyle sliderStyle = new ResolvedStyle();
        dark.Resolve(slider, new MediaContext(), sliderStyle);
        ResolvedStyle fill = new ResolvedStyle();
        dark.Resolve(slider, new MediaContext(), true, "fill", sliderStyle, fill);
        Assert.True(fill.Has("background-color"));

        UIWidget window = new UIWidget
        {
            Tag = "window",
        };

        ResolvedStyle windowStyle = new ResolvedStyle();
        dark.Resolve(window, new MediaContext(), windowStyle);
        ResolvedStyle title = new ResolvedStyle();
        dark.Resolve(window, new MediaContext(), true, "title", windowStyle, title);
        Assert.True(title.Has("background-color"));
    }

    [Fact]
    public void ParseUrlStripsTheUrlWrapperAndQuotes()
    {
        Assert.Equal("panel", StyleApplier.ParseUrl("url(panel)").ToString());
        Assert.Equal("a/b.png", StyleApplier.ParseUrl("url('a/b.png')").ToString());
        Assert.Equal("plain", StyleApplier.ParseUrl("plain").ToString());
    }

    [Fact]
    public void ColorStylesALabelsTextColor()
    {
        Label label = ApplyCSS("label { color: #ff8800; }");
        Assert.True(Near(label.TextColor.R, 1.0f));
        Assert.True(Near(label.TextColor.G, 0x88 / 255.0f));
        Assert.True(Near(label.TextColor.B, 0.0f));
    }

    [Fact]
    public void BackgroundImageLoadsViaTheProviderIntoABoxLayer()
    {
        ThemeResources res = new ThemeResources();
        Label label = ApplyCSS("label { background-image: url(panel); }", res);
        Assert.Equal("panel", res.LastPath);

        // The provider's raw image becomes a layer of the label's box.
        Assert.Single(label.Box.Layers);
        Assert.True(label.Box.Layers[0].IsImage);
        Assert.Same(res.Img, label.Box.Layers[0].Image);
    }

    [Fact]
    public void FontFamilyAndFontSizeResolveAFontViaTheFontService()
    {
        ThemeFontService fs = new ThemeFontService();
        Label label = new Label();
        StyleManager manager = new StyleManager();
        WidgetFixtures.UseSheet(manager, "label { font-family: Roboto; font-size: 18; }");
        manager.FontService = fs;
        manager.ApplyTo(label);

        Assert.Equal("Roboto", fs.LastFamily);
        Assert.True(Near(fs.LastSize, 18.0f));
        Assert.Same(fs.Font, label.Font);
    }

    [Fact]
    public void WithoutProvidersResourcePropertiesAreSkippedNoCrash()
    {
        Label label = ApplyCSS(
            "label { background-image: url(panel); font-family: Roboto; color: #ffffff; }");

        // No provider: background-image ignored; colour still applied.
        Assert.Empty(label.Box.Layers);
        Assert.True(Near(label.TextColor.R, 1.0f));
    }

    [Fact]
    public void APartTakesAColourForAPartThatIsTextACodeEditorsKeyword()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Slider slider = new Slider();
        root.AddChild(slider);
        StyleManager manager = new StyleManager();
        WidgetFixtures.UseSheet(manager, "slider::thumb { color: #ff8000; }");
        manager.ApplyTree(root);
        PartStyle thumb = slider.GetPartStyle("thumb");
        Assert.True(thumb.HasColor);
        Assert.True(Near(thumb.TextColor.R, 1.0f));
        Assert.True(NodeFixtures.Near(thumb.TextColor.G, 0x80 / 255.0f, 0.01f));
        Assert.False(slider.GetPartStyle("fill").HasColor);
    }

    [Fact]
    public void TokensRetintEverythingASubtreeOverridesThemAndAWidgetTokenChangesOneControl()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Panel page = new Panel();
        Button inside = new Button();
        Button outside = new Button();
        Slider slider = new Slider();
        root.AddChild(page);
        root.AddChild(outside);
        root.AddChild(slider);
        page.AddChild(inside);
        page.AddClass("special");
        StyleManager mgr = new StyleManager();
        StyleSheet theme = new StyleSheet();
        CSSParser.Parse(Theme.DefaultThemeCSS, theme);
        mgr.UserAgentSheet = theme;

        // A game's sheet: the base accent retinted, a subtree's own accent, and one widget token.
        WidgetFixtures.UseSheet(
            mgr,
            ":root { --accent: #ff0000; --slider-fill: #00ff00; } .special { --accent: #0000ff; }");

        mgr.ApplyTree(root);
        Assert.True(NodeFixtures.Near(outside.Box.BackgroundColor.R, 1.0f));

        // The subtree's, then one control's token.
        Assert.True(NodeFixtures.Near(inside.Box.BackgroundColor.B, 1.0f));
        Assert.True(NodeFixtures.Near(
            slider.GetPartStyle("fill").Box.BackgroundColor.G, 1.0f));

        // A part with no override reads its widget token through to the base one.
        Assert.True(slider.GetPartStyle("track").HasBackground);
    }

    [Fact]
    public void EveryWidgetWithTextTakesTheSheetsFont()
    {
        // A widget that keeps its text in parts (rows, a title, tab buttons) still takes
        // font-family: the sandbox's list showed empty rows when its ListBox did not.
        ThemeFontService fs = new ThemeFontService();
        StyleManager mgr = new StyleManager();
        WidgetFixtures.UseSheet(
            mgr,
            "listbox, menubar, tabview, window, messagebox, tooltip"
            + " { font-family: Roboto; font-size: 15; }");

        mgr.FontService = fs;
        ListBox list = new ListBox();
        MenuBar bar = new MenuBar();
        TabView tabs = new TabView();
        _ = tabs.AddPage("One");
        Window window = new Window();
        MessageBox dialog = new MessageBox();
        Tooltip tip = new Tooltip();
        UIWidget[] widgets = [list, bar, tabs, window, dialog, tip];
        foreach (UIWidget widget in widgets)
        {
            mgr.ApplyTo(widget);
        }

        Assert.Same(fs.Font, list.Font);
        Assert.Same(fs.Font, bar.Font);
        Assert.Same(fs.Font, tabs.Font);

        // Its tabs take it.
        Assert.Same(fs.Font, tabs.Bar.GetTab(0)!.Font);
        Assert.Same(fs.Font, window.Font);
        Assert.Same(fs.Font, dialog.Font);
        Assert.Same(fs.Font, tip.Font);
    }

    [Fact]
    public void AWidgetsOwnFaceGivesWayToASheetsMenusTheirBarTooltipsScrollbars()
    {
        // Their faces were drawings over the box, so a theme's colour (the light theme's) lay
        // beneath them unseen; each is now its own box, which a sheet's replaces.
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        Menu menu = new Menu();
        MenuBar bar = new MenuBar();
        Tooltip tooltip = new Tooltip();
        ScrollBar scrollbar = new ScrollBar();
        UIWidget[] widgets = [menu, bar, tooltip, scrollbar];
        foreach (UIWidget w in widgets)
        {
            root.AddChild(w);

            // Its own face, unstyled.
            Assert.True(w.BoxFills);
        }

        StyleManager mgr = new StyleManager();
        WidgetFixtures.UseSheet(
            mgr, "menu, menubar, tooltip, scrollbar { background-color: #ff0000; }");

        mgr.ApplyTree(root);
        foreach (UIWidget w in widgets)
        {
            Assert.True(Near(w.Box.BackgroundColor.R, 1.0f), w.Tag);
            Assert.True(Near(w.Box.BackgroundColor.G, 0.0f), w.Tag);
        }
    }

    [Fact]
    public void TheBuiltInDefaultThemeRestylesTheStandardWidgets()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Button button = new Button();
        TextField textfield = new TextField();
        root.AddChild(button);
        root.AddChild(textfield);

        StyleManager mgr = new StyleManager();
        WidgetFixtures.UseSheet(mgr, Theme.DefaultThemeCSS);
        mgr.ApplyTree(root);

        // The theme gives the button a background and padding, and the field padding.
        Assert.True(button.Box.BackgroundColor.A > 0.0f);
        Assert.True(Near(button.Padding.Left, 9.0f));
        Assert.True(textfield.Box.BackgroundColor.A > 0.0f);
        Assert.True(Near(textfield.Padding.Left, 6.0f));

        // Its tokens: the dark accent, then (the user's scheme light) the light one, from the same
        // sheet.
        Assert.True(NodeFixtures.Near(button.Box.BackgroundColor.R, 0x33 / 255.0f, 0.01f));
        MediaContext light = new MediaContext
        {
            DarkScheme = false,
        };

        mgr.MediaContext = light;
        mgr.ApplyTree(root);
        Assert.True(NodeFixtures.Near(button.Box.BackgroundColor.R, 0xcd / 255.0f, 0.01f));
    }

    [Fact]
    public void ASkinsRadiusTokenRoundsItsControlSoTheFocusRingFollowsTheArt()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Button button = new Button();
        TextField field = new TextField();
        ComboBox combo = new ComboBox();
        root.AddChild(button);
        root.AddChild(field);
        root.AddChild(combo);
        StyleManager mgr = new StyleManager();
        StyleSheet theme = new StyleSheet();
        CSSParser.Parse(Theme.DefaultThemeCSS, theme);
        mgr.UserAgentSheet = theme;
        mgr.ApplyTree(root);

        // Square by default.
        Assert.True(button.Box.Radii.IsZero);
        Assert.True(field.Box.Radii.IsZero);

        WidgetFixtures.UseSheet(mgr, ":root { --button-radius: 6px; --field-radius: 4px; }");
        mgr.ApplyTree(root);
        Assert.True(Near(button.Box.Radii.TopLeft, 6.0f));
        Assert.True(Near(field.Box.Radii.BottomRight, 4.0f));

        // A combo box follows the fields.
        Assert.True(Near(combo.Box.Radii.TopLeft, 4.0f));
    }

    // The first widget in `node`'s subtree (`node` first) tagged `tag`, or null.
    private static UIWidget? FindTagged(Node node, string tag)
    {
        if ((node is UIWidget widget) && (widget.Tag == tag))
        {
            return widget;
        }

        for (int i = 0; i < node.ChildCount; ++i)
        {
            UIWidget? found = FindTagged(node.GetChildAt(i)!, tag);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    [Fact]
    public void AListsRowsShowThePointerOverThemAComboBoxsPopupIsAListBox()
    {
        StringListModel model = new StringListModel(["a", "b"]);
        SceneRoot root = SceneFixtures.NewScene(300.0f, 300.0f);
        ListBox box = new ListBox();
        box.AddItem("one");
        box.AddItem("two");
        ListView view = new ListView
        {
            Size = new Diligent.Core.Float2(200.0f, 100.0f),
            RowHeight = 20.0f,
        };

        root.AddChild(box);
        root.AddChild(view);
        view.Model = model;
        _ = root.UpdateLayout();

        StyleManager mgr = new StyleManager();
        WidgetFixtures.UseSheet(mgr, Theme.DefaultThemeCSS);
        mgr.ApplyTree(root);
        UIWidget? item = FindTagged(box, "listboxitem");
        Assert.NotNull(item);
        UIWidget? row = FindTagged(view, "listviewrow");
        Assert.NotNull(row);
        Assert.True(Near(item.Box.BackgroundColor.A, 0.0f));
        Assert.True(Near(row.Box.BackgroundColor.A, 0.0f));

        item.Hovered = true;
        row.Hovered = true;
        mgr.ApplyTree(root);
        Assert.True(item.Box.BackgroundColor.A > 0.0f);
        Assert.True(row.Box.BackgroundColor.A > 0.0f);

        // Still the label's text colour.
        Assert.True(item.TextColor.A > 0.0f);

        // A sheet retints the hover with one token.
        WidgetFixtures.UseSheet(mgr, ":root { --list-hover: #ff0000; }");
        StyleSheet theme = new StyleSheet();
        CSSParser.Parse(Theme.DefaultThemeCSS, theme);
        mgr.UserAgentSheet = theme;
        mgr.ApplyTree(root);
        Assert.True(Near(item.Box.BackgroundColor.R, 1.0f));
    }

    [Fact]
    public void ADisabledControlFadesAnEnabledOneBesideItDoesNot()
    {
        // Only menu items and tool buttons faded: a disabled button, check or field looked usable.
        SceneRoot root = SceneFixtures.NewScene();
        Button button = new Button
        {
            Enabled = false,
        };

        CheckBox check = new CheckBox
        {
            Enabled = false,
        };

        TextField field = new TextField
        {
            Enabled = false,
        };

        Button enabled = new Button();
        root.AddChild(button);
        root.AddChild(check);
        root.AddChild(field);
        root.AddChild(enabled);

        StyleManager mgr = new StyleManager();
        WidgetFixtures.UseSheet(mgr, Theme.DefaultThemeCSS);
        mgr.ApplyTree(root);

        Assert.True(Near(button.Alpha, 0.45f));
        Assert.True(Near(check.Alpha, 0.45f));
        Assert.True(Near(field.Alpha, 0.45f));
        Assert.True(Near(enabled.Alpha, 1.0f));
    }
}
