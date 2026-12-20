using System;
using System.Text;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Look;
using Diligent.Fonts;
using Diligent.Fonts.TrueType;
using Diligent.GUI;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.TestSupport;

/// The editor's own sheet (the default density's) as the window makes it, from the repository's
/// Data, for a case whose behaviour only the sheet shows (the sizes it gives, the bars it holds).
///
/// The Beef deleted it while the tree it styled was still there, in an order of its own: the
/// styles first, then the files they read and the fonts they chose. Nothing is deleted here, so
/// the fixture is what it was minus that order, and a case lets it go when it is done.
public sealed class EditorSheet
{
    private readonly string m_dataRoot;

    public EditorSheet(bool withFonts = false)
    {
        m_dataRoot = TestPaths.DataRoot();
        Assert.NotEqual(string.Empty, m_dataRoot);

        // The editor's folder alone, as the window watches.
        Resources = new EditorResources(m_dataRoot, EditorLookHost.EditorFolder);

        EditorLook look = new EditorLook { Density = "default" };
        StringBuilder text = new StringBuilder();
        EditorLookHost.SheetFor(Resources, look, text);

        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(text.ToString(), EditorLookHost.SheetPath, sheet);
        Styles = new StyleManager(sheet)
        {
            // Its @import of the tokens.
            ResourceProvider = Resources,
        };

        if (withFonts)
        {
            Fonts = new TrueTypeFontService();
            Styles.FontService = Fonts;
            Styles.SetFontFaceLoader(LoadFontFace);
        }
    }

    public EditorResources Resources { get; }

    /// The sheet's faces (its @font-face), as the window loads them; null without `withFonts`,
    /// when no label has a font and text measures nothing (a case about padding needs none).
    public TrueTypeFontService? Fonts { get; }

    public StyleManager Styles { get; }

    /// Styles `root`'s tree, then lays it out (the root's own pass, which places its popups too).
    public void Apply(SceneRoot root)
    {
        ArgumentNullException.ThrowIfNull(root);
        Styles.ApplyTree(root);
        root.UpdateLayout();
    }

    /// A face the sheet's @font-face names, from its file under the data root, at the options the
    /// window's own loader bakes it with.
    private bool LoadFontFace(ReadOnlySpan<char> face, ReadOnlySpan<char> source)
    {
        FontLoadOptions options = FontLoadOptions.ExtendedLatin();
        options.PixelHeight = 16.0f;
        options.LastCodepoint = 0x17F;

        string name = new string(face);
        string file = new string(source);
        bool loaded = Fonts!.LoadFont(name, CorePath.Join(m_dataRoot, file), options)
            == FontLoadResult.Success;
        Assert.True(loaded, $"the @font-face {name} ({file}) loads");
        return loaded;
    }
}
