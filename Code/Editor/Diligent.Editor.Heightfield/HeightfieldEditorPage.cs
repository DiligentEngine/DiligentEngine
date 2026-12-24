using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Content;
using Diligent.Core.Logging;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Heightfield.Pipeline;
using Diligent.Image.IO;
using Diligent.Imaging;

namespace Diligent.Editor.Heightfield;

/// The heightfield page, on the image pages' markup (Data/Editor/ImagePage.xml): the source
/// heightmap in the picture, from its own lowest sample (black) to its highest (white), so a low
/// relief shows where the high byte alone was one flat grey; the readout says the height under the
/// pointer in metres. Beside it the asset's fields (its Y range among them), and its source's size
/// and range in metres, following an edit. What every asset page does is AssetObjectPage's.
public sealed class HeightfieldEditorPage : AssetObjectPage
{
    public const string MarkupPath = "Editor/ImagePage.xml";

    private readonly ImagePreview? m_preview;

    /// The source's samples, row by row.
    private readonly List<ushort> m_samples = [];

    private uint m_width;
    private uint m_height;
    private ushort m_low;
    private ushort m_high;

    /// It takes `services`.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches AssetObjectPage.AssetObjectPage, which reflects; see open question 6.")]
    public HeightfieldEditorPage(EditorContext context, AssetPageServices services,
        Instance instance)
        : base(context, services, instance, typeof(HeightfieldAsset), MarkupPath)
    {
        if (Content != null)
        {
            m_preview = new ImagePreview(Content);
            m_preview.SetDescribe((x, y, outText) =>
            {
                if (!SampleAt(x, y, out ushort sample))
                {
                    _ = outText.Append(CultureInfo.InvariantCulture, $"x {x}  y {y}");
                    return;
                }

                _ = outText.Append(CultureInfo.InvariantCulture, $"x {x}  y {y}  ·  ");
                Metres(HeightOf(sample), outText);
                _ = outText.Append(CultureInfo.InvariantCulture, $"  ({sample})");
            });
        }

        LoadPreview();
        ShowFacts();
    }

    // === For tests ===

    public ImagePreview? Preview => m_preview;

    /// "12.34 m", "-0.50 m": a height to the centimetre, appended.
    public static void Metres(float value, StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        long hundredths = (long)System.Math.Round(System.Math.Abs(value) * 100.0f);
        long cents = hundredths % 100;
        string sign = ((value < 0.0f) && (hundredths != 0)) ? "-" : string.Empty;
        _ = outText.Append(CultureInfo.InvariantCulture,
            $"{sign}{hundredths / 100}.{cents / 10}{cents % 10} m");
    }

    /// "12.34 m", as its own string.
    public static string MetresText(float value)
    {
        StringBuilder text = new StringBuilder();
        Metres(value, text);
        return text.ToString();
    }

    /// The source's height sample at (x, y) (0..65535); false off it.
    public bool SampleAt(int x, int y, out ushort outSample)
    {
        outSample = 0;
        if ((x < 0) || (y < 0) || ((uint)x >= m_width) || ((uint)y >= m_height))
        {
            return false;
        }

        outSample = m_samples[(y * (int)m_width) + x];
        return true;
    }

    /// What a sample is in metres: the asset's Y range spread over the samples.
    public float HeightOf(ushort sample)
    {
        HeightfieldAsset? asset = ObjectAs<HeightfieldAsset>();
        if (asset == null)
        {
            return 0.0f;
        }

        return asset.MinY + ((asset.MaxY - asset.MinY) * (sample / 65535.0f));
    }

    protected override void OnObjectChanged() => ShowFacts();

    /// Decodes the source heightmap (16-bit) and shows it, with its facts.
    private void LoadPreview()
    {
        HeightfieldAsset? asset = ObjectAs<HeightfieldAsset>();
        if (asset == null)
        {
            return;
        }

        if (asset.FileName.IsEmpty || (Context.Project == null))
        {
            m_preview?.ShowNone(
                "A blank heightfield: no source image, its heights flat until sculpted.");
            return;
        }

        string path = Context.Project.SourceFile(asset.FileName.Value);
        Imaging.Image source = new Imaging.Image();
        if (!ImageIO.LoadImage16(path, source).IsOk || (source.Width == 0)
            || (source.Height == 0))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Editor: heightfield source missing or undecodable: {path}");
            m_preview?.ShowNone(string.Create(CultureInfo.InvariantCulture,
                $"{asset.FileName.Value} is missing or did not decode."));
            return;
        }

        m_width = source.Width;
        m_height = source.Height;

        int count = (int)m_width * (int)m_height;
        ReadOnlySpan<ushort> samples = MemoryMarshal.Cast<byte, ushort>(source.PixelData);
        m_samples.Clear();
        m_low = 65535;
        m_high = 0;
        for (int i = 0; i < count; i++)
        {
            m_samples.Add(samples[i]);
            m_low = System.Math.Min(m_low, samples[i]);
            m_high = System.Math.Max(m_high, samples[i]);
        }

        // Its lowest to its highest as black to white: a low relief over a few hundred samples
        // shows, where the high byte alone was one flat grey.
        float span = (m_high > m_low) ? (m_high - m_low) : 1.0f;
        Imaging.Image grey = new Imaging.Image(m_width, m_height, PixelFormat.RGBA8);
        Span<byte> rgba = grey.PixelData;
        for (int i = 0; i < count; i++)
        {
            byte g = (byte)((255.0f * (m_samples[i] - m_low) / span) + 0.5f);
            rgba[(i * 4) + 0] = g;
            rgba[(i * 4) + 1] = g;
            rgba[(i * 4) + 2] = g;
            rgba[(i * 4) + 3] = 255;
        }

        m_preview?.Show(grey);
    }

    private void ShowFacts()
    {
        if ((ObjectAs<HeightfieldAsset>() == null) || (m_width == 0))
        {
            return;
        }

        SetFact("Source Size", string.Create(CultureInfo.InvariantCulture,
            $"{m_width} x {m_height}"));

        // The source's own range, in metres by the asset's Y range: what the black and the white
        // are.
        SetFact("Lowest", MetresText(HeightOf(m_low)));
        SetFact("Highest", MetresText(HeightOf(m_high)));
    }
}
