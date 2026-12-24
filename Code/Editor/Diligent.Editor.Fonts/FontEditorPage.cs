using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Fonts.DistanceField.Baker;
using Diligent.Fonts.Pipeline;
using Diligent.GUI;
using Diligent.Imaging;

namespace Diligent.Editor.Fonts;

/// The font page, on the image pages' markup (Data/Editor/ImagePage.xml): the baked atlas in the
/// picture, beside the asset's fields and, in a section of its own, the raster ramp's sizes as one
/// row of text ("12, 16, 24"), validated, one undo step. What it says of the bake (its glyphs, its
/// atlas) is read only. What every asset page does is AssetObjectPage's.
///
/// The preview bake runs OFF the UI thread (a distance field over the whole codepoint range takes
/// long enough to hitch the editor), on the task pool's light lane; the work fills a slot and the
/// completion, on the main thread, applies it. Latest wins: edits during a bake stash the newest
/// request, a stale outcome is dropped and the stash bakes. The old atlas stays on screen until its
/// replacement is ready.
public sealed class FontEditorPage : AssetObjectPage
{
    public const string MarkupPath = "Editor/ImagePage.xml";

    private const string SizesPath = "sizes";

    private readonly ImagePreview? m_preview;

    /// The page's own rows: the sizes.
    private readonly PropertyBag m_ramp = new PropertyBag();

    private int m_previewGlyphs;
    private float m_previewSize;
    private bool m_bakeBusy;
    private ulong m_bakeGeneration;

    /// The newest request stashed while a bake is in flight.
    private FontBakeRequest? m_pendingRequest;

    /// The in flight slot; the completion reads its PageAlive flag.
    private FontBakeSlot? m_activeSlot;

    /// The bake running or last run, cancelled as the page closes.
    private TaskHandle? m_bake;

    /// It takes `services`.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches AssetObjectPage.AssetObjectPage, which reflects; see open question 6.")]
    public FontEditorPage(EditorContext context, AssetPageServices services, Instance instance)
        : base(context, services, instance, typeof(FontAsset), MarkupPath)
    {
        if (Content != null)
        {
            m_preview = new ImagePreview(Content);
        }

        FontAsset? asset = ObjectAs<FontAsset>();
        if (asset != null)
        {
            PropertyInfo info = m_ramp.Add(SizesPath, PropertyKind.String,
                new Variant(FontSizes.Format(asset.Sizes)));
            info.DisplayName = "Sizes";
            info.Description =
                "The pixel sizes a raster ramp bakes, one atlas each: \"12, 16, 24\"";
            m_ramp.SetOnCommit(commit =>
            {
                if (commit.After.Count > 0)
                {
                    _ = SetSizes(commit.After[0].AsString);
                }
            });

            AddSection("ramp", "Raster Ramp", m_ramp);
            ShowRamp();
        }

        RebakePreview();
    }

    // === For tests ===

    public ImagePreview? Preview => m_preview;

    public PropertyBag Ramp => m_ramp;

    public int PreviewGlyphs => m_previewGlyphs;

    /// A font's source relinks to another font file of the project's (Browse on its row).
    public override void SourceExtensions(List<string> outExtensions)
    {
        ArgumentNullException.ThrowIfNull(outExtensions);

        outExtensions.Add(".ttf");
        outExtensions.Add(".otf");
        outExtensions.Add(".ttc");
    }

    /// Sets the raster ramp's sizes from text ("10, 12.5 24"), one undo step; false, with the row
    /// put back and a notice saying why, when it is not a list of sizes from 1 to 512.
    public bool SetSizes(string text)
    {
        List<float> sizes = [];
        if (!FontSizes.Parse(text, sizes))
        {
            SetNotice("sizes", "Sizes are numbers from 1 to 512, apart by commas or spaces: "
                + "the row keeps what it had.");
            ShowRamp();
            return false;
        }

        SetNotice("sizes", string.Empty);
        EditWhole("font_sizes", value =>
        {
            FontAsset asset = (FontAsset)value;
            asset.Sizes.Clear();
            asset.Sizes.AddRange(sizes);
        });

        return true;
    }

    public override void OnClose()
    {
        // The ramp's section goes before the base lets go of it.
        ClearSections();

        if (m_activeSlot != null)
        {
            // The completion still runs; the flag is its guard (set and read on the main thread).
            m_activeSlot.PageAlive = false;
            m_activeSlot = null;
        }

        // Its completion never reaches a closed page.
        m_bake?.Cancel();
        m_bake = null;

        base.OnClose();
    }

    protected override void OnObjectChanged()
    {
        ShowRamp();
        RebakePreview();
    }

    /// The ramp's row as the asset has it, shown only for a raster ramp.
    private void ShowRamp()
    {
        FontAsset? asset = ObjectAs<FontAsset>();
        if (asset == null)
        {
            return;
        }

        // A distance field bakes one size; the ramp is a raster's alone.
        bool raster = asset.Mode == FontBakeMode.RasterRamp;
        PropertyInfo? info = m_ramp.FindInfo(SizesPath);
        if ((info != null) && (info.Visible != raster))
        {
            info.Visible = raster;
            m_ramp.PropertiesChanged();
        }

        string text = FontSizes.Format(asset.Sizes);
        if (m_ramp.GetValue(SizesPath, 0).AsString != text)
        {
            m_ramp.SetValue(SizesPath, 0, new Variant(text));
        }
    }

    /// The bake parameters from the asset, on the UI thread; the largest ramp size stands in for
    /// the ramp.
    private FontBakeRequest CaptureBakeRequest()
    {
        FontBakeRequest request = new FontBakeRequest();
        FontAsset? asset = ObjectAs<FontAsset>();
        if ((asset == null) || asset.FileName.IsEmpty || (Context.Project == null))
        {
            return request;
        }

        request.Valid = true;
        request.Path = Context.Project.SourceFile(asset.FileName.Value);
        request.DistanceField = asset.Mode == FontBakeMode.DistanceField;
        request.Size = asset.DistanceFieldSize;
        request.DistanceFieldRange = asset.DistanceFieldRange;
        if (!request.DistanceField)
        {
            request.Size = 14.0f;
            foreach (float s in asset.Sizes)
            {
                request.Size = System.Math.Max(request.Size, s);
            }
        }

        request.FirstCodepoint = asset.FirstCodepoint;
        request.LastCodepoint = asset.LastCodepoint;
        request.AtlasWidth = asset.AtlasWidth;
        request.AtlasHeight = asset.AtlasHeight;
        if (request.DistanceField)
        {
            // Idempotent; the registration happens on the UI thread.
            DistanceFieldFonts.Initialize();
        }

        return request;
    }

    /// Bakes on a light task, with the newest request winning. THE BEEF ALSO HAD AN IN PLACE PATH
    /// for a context without a job service; here EditorContext always has its task pool, and a
    /// test drains it (Tasks.Finish) instead.
    private void RebakePreview()
    {
        FontBakeRequest request = CaptureBakeRequest();
        request.Generation = ++m_bakeGeneration;
        if (m_bakeBusy)
        {
            // Latest wins; submitted when the flight lands.
            m_pendingRequest = request;
            return;
        }

        StartBake(request);
    }

    private void StartBake(FontBakeRequest request)
    {
        FontBakeSlot slot = new FontBakeSlot
        {
            Request = request,
        };

        m_activeSlot = slot;
        m_bakeBusy = true;
        SetFact("Atlas", "Baking...");
        m_bake = Context.Tasks.Submit("Baking a font atlas",
            task =>
            {
                FontBake.Run(slot.Request, slot.Outcome);
                return Result.Ok;
            },
            result =>
            {
                // The main thread. The page may have closed mid flight; the slot's flag is the
                // guard (set and read on the main thread only).
                if (!slot.PageAlive)
                {
                    return;
                }

                m_activeSlot = null;
                m_bakeBusy = false;
                ApplyBakeOutcome(slot.Outcome);
                if (m_pendingRequest != null)
                {
                    FontBakeRequest next = m_pendingRequest;
                    m_pendingRequest = null;
                    StartBake(next);
                }
            },
            Context.LightLane);
    }

    /// Shows a bake's atlas, unless a newer request has since been made (a stale outcome never
    /// reaches the screen; the stash is already on its way).
    private void ApplyBakeOutcome(FontBakeOutcome outcome)
    {
        if (outcome.Generation != m_bakeGeneration)
        {
            return;
        }

        m_previewGlyphs = outcome.Glyphs;
        m_previewSize = outcome.Size;

        OwnedImageData? baked = outcome.Image;
        if ((baked == null) || (baked.Width == 0))
        {
            SetFact("Atlas", "Not baked");
            m_preview?.ShowNone("No atlas: the source file is missing or unreadable, or the atlas "
                + "is too small for the range.");
            return;
        }

        SetFact("Glyphs", string.Create(CultureInfo.InvariantCulture,
            $"{m_previewGlyphs} at {(int)m_previewSize} px"));
        SetFact("Atlas", string.Create(CultureInfo.InvariantCulture,
            $"{baked.Width} x {baked.Height}"));
        m_preview?.Show(new Imaging.Image(baked.Width, baked.Height, PixelFormat.RGBA8,
            baked.PixelData));
    }
}
