using System;
using System.Globalization;
using Diligent.Content;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.GUI;
using Diligent.Image.IO;
using Diligent.Imaging;
using Diligent.Textures.Pipeline;

namespace Diligent.Editor.Texture;

/// The texture page, on the image pages' markup (Data/Editor/ImagePage.xml): the source, or the
/// embedded pixels, in the picture, beside the asset's import settings; its presets in a menu on the
/// bar, each one undo step however many settings it moves; a usage edit sets the colour space with
/// it, as one step, and a colour space that disagrees with the usage is a notice over the rows. What
/// it says of the source (its size, its mip chain, what it cooks to) is read only. What every asset
/// page does is AssetObjectPage's.
public sealed class TextureEditorPage : AssetObjectPage
{
    public const string MarkupPath = "Editor/ImagePage.xml";

    /// The presets, in their menu's order.
    public static readonly TexturePreset[] Presets =
    [
        new TexturePreset("UI", asset => asset.SetupForUI()),
        new TexturePreset("Sprite", asset => asset.SetupForSprite()),
        new TexturePreset("3D Surface", asset => asset.SetupFor3D()),
        new TexturePreset("Normal Map", asset => asset.SetupForNormalMap()),
        new TexturePreset("Data Mask", asset => asset.SetupForDataMask()),
        new TexturePreset("Equirect Sky", asset => asset.SetupForEquirectangularSkybox()),
        new TexturePreset("Cubemap Sky", asset => asset.SetupForCubemapSkybox()),
    ];

    private readonly ImagePreview? m_preview;

    /// The markup's bar owns it, as it owns every node added to the tree.
    private readonly ToolMenuButton? m_presets;

    /// The source's format, before the preview's conversion.
    private PixelFormat m_sourceFormat = PixelFormat.RGBA8;

    /// It takes `services`.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches AssetObjectPage.AssetObjectPage, which reflects; see open question 6.")]
    public TextureEditorPage(EditorContext context, AssetPageServices services, Instance instance)
        : base(context, services, instance, typeof(TextureAsset), MarkupPath)
    {
        if (Content != null)
        {
            m_preview = new ImagePreview(Content);
            m_presets = AddPresets();
        }

        LoadPreview(instance);
        ShowFacts();
    }

    // === For tests ===

    public ImagePreview? Preview => m_preview;

    public ToolMenuButton? PresetButton => m_presets;

    /// Applies the preset `label`, one undo step; false when there is none by that name.
    public bool ApplyPreset(string label)
    {
        foreach (TexturePreset preset in Presets)
        {
            if (preset.Label != label)
            {
                continue;
            }

            Action<TextureAsset> setup = preset.Setup;
            EditWhole("texture_preset", value => setup((TextureAsset)value));
            return true;
        }

        return false;
    }

    /// "Cooks to": the compression policy for desktop (and mobile when it differs) from the asset's
    /// usage, colour space and compression and the source's facts.
    public string ResolvedFormatText()
    {
        ImageData? pixels = ((m_preview != null) && m_preview.View.HasImage)
            ? m_preview.View.Pixels
            : null;
        return TextureAssetEdit.ResolvedFormatText(ObjectAs<TextureAsset>(), pixels,
            m_sourceFormat);
    }

    /// Usage is the question; the colour space follows it (data is linear, colour sRGB), so the two
    /// change as one step. Colour Space stays its own row for the rare override.
    protected override bool FollowEdit(string path, ISerializable value)
    {
        if (path != "Usage")
        {
            return false;
        }

        TextureAsset asset = (TextureAsset)value;
        asset.ColorSpace = TextureAssetEdit.ColorSpaceFor(asset.Usage);
        return true;
    }

    protected override void OnObjectChanged() => ShowFacts();

    /// The presets' menu after the bar's own separator: the page's own controls follow Save, Undo
    /// and Redo.
    private ToolMenuButton? AddPresets()
    {
        Node? own = Find<Node>("page-own");
        Node? bar = own?.Parent;
        if ((bar == null) || LoadFailed)
        {
            return null;
        }

        ToolMenuButton presets = new ToolMenuButton
        {
            Id = "texture-presets",
            Text = "Preset",
            Tooltip = "Set what a kind of texture needs (usage, colour space, shape, filters, "
                + "wraps, mips) in one step",
        };

        foreach (TexturePreset preset in Presets)
        {
            string label = preset.Label;
            presets.Menu.AddItem(label, () => ApplyPreset(label));
        }

        bar.AddChildAt(presets, bar.GetChildIndex(own!) + 1);
        return presets;
    }

    /// The embedded pixels when there is no source file, else the decoded source (the +X face
    /// stands in for a cubemap's).
    private void LoadPreview(Instance instance)
    {
        TextureAsset? asset = ObjectAs<TextureAsset>();
        if (asset == null)
        {
            return;
        }

        // Embedded (a model's import): the "pixels" stream, raw RGBA8 at EmbeddedWidth x Height.
        if (asset.FileName.IsEmpty && (asset.EmbeddedWidth > 0) && (asset.EmbeddedHeight > 0))
        {
            int expected = (int)asset.EmbeddedWidth * (int)asset.EmbeddedHeight * 4;
            Diligent.Core.IO.IStream? stream = instance.ReadData("pixels");
            try
            {
                Imaging.Image pixels = new Imaging.Image(asset.EmbeddedWidth,
                    asset.EmbeddedHeight, PixelFormat.RGBA8);
                if ((stream == null) || (stream.Size() < expected)
                    || (stream.Read(pixels.PixelData[..expected]) != expected))
                {
                    m_preview?.ShowNone("Its embedded pixels did not read.");
                    return;
                }

                m_sourceFormat = PixelFormat.RGBA8;
                m_preview?.Show(pixels);
            }
            finally
            {
                (stream as IDisposable)?.Dispose();
            }

            return;
        }

        if (asset.FileName.IsEmpty || (Context.Project == null))
        {
            m_preview?.ShowNone("This texture names no source file.");
            return;
        }

        string path = Context.Project.SourceFile(asset.FileName.Value);
        Imaging.Image source = new Imaging.Image();
        Imaging.Image? shown = ImageIO.LoadImage(path, source).IsOk
            ? TexturePreview.From(source)
            : null;
        if (shown == null)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Editor: texture source missing or undecodable: {path}");
            m_preview?.ShowNone(string.Create(CultureInfo.InvariantCulture,
                $"{asset.FileName.Value} is missing or did not decode."));
            return;
        }

        m_sourceFormat = source.Format;
        m_preview?.Show(shown);
    }

    private void ShowFacts()
    {
        TextureAsset? asset = ObjectAs<TextureAsset>();
        if (asset == null)
        {
            return;
        }

        // Data stored as sRGB warps its values; colour stored as linear is unusual.
        SetNotice("colorSpace", TextureAssetEdit.Lint(asset.Usage, asset.ColorSpace));
        if (asset.FileName.IsEmpty && (asset.EmbeddedWidth > 0))
        {
            SetFact("Pixels", "Embedded in the asset (a model's import)");
        }

        if (asset.SourceHint.Length > 0)
        {
            SetFact("Imported From", asset.SourceHint);
        }

        ImageData? pixels = ((m_preview != null) && m_preview.View.HasImage)
            ? m_preview.View.Pixels
            : null;
        if (pixels == null)
        {
            return;
        }

        SetFact("Size", string.Create(CultureInfo.InvariantCulture,
            $"{pixels.Width} x {pixels.Height}  ({((m_sourceFormat == PixelFormat.RGBA32F) ? "HDR" : "LDR")})"));

        // The mip chain the cook makes: down to 1x1 when it makes one.
        uint mips = asset.GenerateMipmaps
            ? TextureAssetEdit.MipLevels(pixels.Width, pixels.Height)
            : 1;
        SetFact("Mip Levels", mips.ToString(CultureInfo.InvariantCulture));
        SetFact("Cooks To", ResolvedFormatText());
    }
}

/// A preset: what its menu item says, and what it sets.
public sealed class TexturePreset
{
    public TexturePreset(string label, Action<TextureAsset> setup)
    {
        Label = label;
        Setup = setup;
    }

    public string Label { get; }

    public Action<TextureAsset> Setup { get; }
}
