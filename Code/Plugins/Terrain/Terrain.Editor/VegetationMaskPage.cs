using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.GUI;
using Diligent.Image.IO;
using Diligent.Imaging;

namespace Terrain;

/// A vegetation mask on the GUI from the image pages' markup (Data/Editor/ImagePage.xml), new: no
/// editor had one, a mask opened on the generic page.
///
/// A mask is where each vegetation layer that places by Mask may grow, a density plane per layer;
/// the page shows one plane at a time (chosen on the picture's bar, in the channel's place: a
/// plane is one value, not colours), none to full as black to white, the pointer's density read
/// out, beside the mask's options on the grid, as the heightfield page shows its heights.
/// Painting stays the scene view's tool.
///
/// Its size and plane count, as the cook reads them: a painted mask's planes are kept at its
/// size, so once anything is painted its width and height are read only (a notice says why); its
/// plane count may change (the cook keeps the planes that still exist, a new one empty). An
/// imported mask is decoded from its image at its own size, a plane per channel (red, green,
/// blue, alpha) up to its plane count: its width and height are read only, its size a fact.
[SuppressMessage("Design", "CA1001",
    Justification = "The plane choice is a GUI node: the bar it sits on owns it, and a page is closed through OnClose, not disposed.")]
public sealed class VegetationMaskPage : AssetObjectPage
{
    public const string MarkupPath = "Editor/ImagePage.xml";

    /// An imported mask's planes at most: its image's channels.
    public const uint ImageChannels = 4;

    /// Every plane, plane after plane, row by row.
    private readonly List<byte> m_densities = [];

    private readonly ImagePreview? m_preview;
    private readonly ComboBox? m_planeChoice;

    private int m_width;
    private int m_height;

    /// The planes read.
    private uint m_planeCount;
    private uint m_plane;
    private bool m_painted;
    private bool m_imported;

    /// It takes `services`.
    [RequiresUnreferencedCode("Reads the asset's fields by reflection.")]
    public VegetationMaskPage(EditorContext context, AssetPageServices services,
        Instance instance)
        : base(context, services, instance, typeof(VegetationMaskAsset), MarkupPath)
    {
        ReadPlanes();

        // What the cook allows: a painted mask's size is its planes', an imported one's its
        // image's.
        if (Properties != null)
        {
            Properties.SetOnDescribe((path, info) =>
            {
                if ((path == "Width") || (path == "Height"))
                {
                    info.ReadOnly = info.ReadOnly || m_imported || m_painted;
                }

                if (path == "PlaneCount")
                {
                    info.HasRange = true;
                    info.Min = 1.0;
                    info.Max = m_imported ? ImageChannels : VegetationMask.MaxPlanes;
                }
            });

            // The grid listed the rows before the hook was set.
            Properties.Refresh();
        }

        if (Content != null)
        {
            m_preview = new ImagePreview(Content);
            m_preview.SetDescribe((x, y, outText) =>
            {
                if (!DensityAt(x, y, out byte density))
                {
                    _ = outText.Append(CultureInfo.InvariantCulture, $"x {x}  y {y}");
                    return;
                }

                _ = outText.Append(CultureInfo.InvariantCulture,
                    $"x {x}  y {y}  ·  {((density * 100) + 127) / 255}%");
            });

            // The plane in the channel's place: a plane is one value, not colours.
            Node? channel = Find<Node>("image-channel");
            if (channel != null)
            {
                channel.Displayed = false;
                m_planeChoice = new ComboBox
                {
                    Id = "mask-plane",
                    Tooltip = "The density plane shown: one per vegetation layer that places "
                        + "by this mask",
                };

                m_planeChoice.AddClass("image-channel");
                m_planeChoice.SetOnSelectionChanged(
                    index => ShowPlane((uint)System.Math.Max(0, index)));
                Node? bar = channel.Parent;
                bar?.AddChildAt(m_planeChoice, bar.GetChildIndex(channel) + 1);
            }
        }

        ShowChoices();
        ShowPlanePicture();
        ShowFacts();
    }

    // === For tests ===

    public uint ShownPlane => m_plane;

    public uint PlaneCount => m_planeCount;

    public bool Painted => m_painted;

    public bool Imported => m_imported;

    public ComboBox? PlaneChoice => m_planeChoice;

    public ImagePreview? Preview => m_preview;

    /// Shows plane `plane` (from 0), as its choice on the picture's bar does.
    public void ShowPlane(uint plane)
    {
        m_plane = (m_planeCount > 0) ? System.Math.Min(plane, m_planeCount - 1) : 0;
        if ((m_planeChoice != null) && (m_planeChoice.SelectedIndex != (int)m_plane))
        {
            m_planeChoice.SelectedIndex = (int)m_plane;
        }

        ShowPlanePicture();
        ShowFacts();
    }

    /// The density at (x, y) of the plane shown, 0 to 255; false off the mask or with nothing
    /// read.
    public bool DensityAt(int x, int y, out byte outDensity)
    {
        outDensity = 0;
        if ((x < 0) || (y < 0) || (x >= m_width) || (y >= m_height)
            || (m_plane >= m_planeCount) || (m_densities.Count == 0))
        {
            return false;
        }

        int planeBytes = m_width * m_height;
        outDensity = m_densities[((int)m_plane * planeBytes) + (y * m_width) + x];
        return true;
    }

    protected override void OnObjectChanged()
    {
        // A plane count changed (or its undo): the planes as the cook would now read them.
        uint shown = m_plane;
        ReadPlanes();
        m_plane = (m_planeCount > 0) ? System.Math.Min(shown, m_planeCount - 1) : 0;
        ShowChoices();
        ShowPlanePicture();
        ShowFacts();
    }

    /// "Plane 1 (red)": an imported mask's planes are its image's channels.
    private static string PlaneName(uint plane, bool imported)
    {
        string[] channels = ["red", "green", "blue", "alpha"];
        return (imported && (plane < 4))
            ? $"Plane {plane + 1} ({channels[(int)plane]})"
            : $"Plane {plane + 1}";
    }

    // The planes as the cook would read them: the painted stream, or the imported image.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads the asset's fields by reflection; the editor is not trimmed.")]
    private void ReadPlanes()
    {
        m_densities.Clear();
        m_width = 0;
        m_height = 0;
        m_planeCount = 0;
        m_painted = false;
        m_imported = false;
        VegetationMaskAsset? asset = ObjectAs<VegetationMaskAsset>();
        if ((asset == null) || (Context.Project == null))
        {
            return;
        }

        uint planes = (asset.PlaneCount == 0) ? 1 : asset.PlaneCount;
        if (!asset.FileName.IsEmpty)
        {
            ReadImportedPlanes(asset, planes);
            return;
        }

        // Painted: its stream, at the asset's size (absent: never painted, nothing grows yet).
        m_width = System.Math.Max(asset.Width, 1);
        m_height = System.Math.Max(asset.Height, 1);
        m_planeCount = System.Math.Clamp(planes, 1, VegetationMask.MaxPlanes);
        int planeBytes = m_width * m_height;
        for (int i = 0; i < (planeBytes * (int)m_planeCount); i++)
        {
            m_densities.Add(0);
        }

        Instance? instance = Context.Project.SourceDb.GetInstance(InstanceId);
        IStream? stream = instance?.ReadData(VegetationMaskSource.DensityStream);
        if (stream == null)
        {
            return;
        }

        try
        {
            long size = stream.Size();
            if ((size <= 0) || ((size % planeBytes) != 0))
            {
                return;
            }

            // The planes it has (the count may have changed since: the cook keeps those that
            // remain).
            byte[] painted = new byte[(int)size];
            if (stream.Read(painted) != painted.Length)
            {
                return;
            }

            m_painted = true;
            int kept = System.Math.Min(painted.Length, m_densities.Count);
            for (int i = 0; i < kept; i++)
            {
                m_densities[i] = painted[i];
            }
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }

    /// Imported: its image at its own size, a plane per channel up to its plane count, as the
    /// cook decodes it.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads the asset's fields by reflection; the editor is not trimmed.")]
    private void ReadImportedPlanes(VegetationMaskAsset asset, uint planes)
    {
        m_imported = true;
        string path = Context.Project!.SourceFile(asset.FileName.Value);
        Diligent.Imaging.Image source = new Diligent.Imaging.Image();
        if (ImageIO.LoadImage(path, source).IsError || (source.Format != PixelFormat.RGBA8)
            || (source.Width == 0))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Editor: vegetation mask source missing or not 8-bit RGBA: {path}");
            return;
        }

        m_width = (int)source.Width;
        m_height = (int)source.Height;
        m_planeCount = System.Math.Clamp(planes, 1, ImageChannels);
        int texels = m_width * m_height;
        ReadOnlySpan<byte> rgba = source.PixelData;
        for (uint plane = 0; plane < m_planeCount; plane++)
        {
            for (int i = 0; i < texels; i++)
            {
                m_densities.Add(rgba[(i * (int)ImageChannels) + (int)plane]);
            }
        }

        m_painted = true;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads the asset's fields by reflection; the editor is not trimmed.")]
    private void ShowPlanePicture()
    {
        if (m_preview == null)
        {
            return;
        }

        if (m_imported && (m_densities.Count == 0))
        {
            VegetationMaskAsset? asset = ObjectAs<VegetationMaskAsset>();
            string named = (asset != null) ? asset.FileName.Value : string.Empty;
            m_preview.ShowNone($"{named} is missing or is not an 8-bit RGBA image.");
            return;
        }

        if (!m_painted)
        {
            m_preview.ShowNone("Nothing painted yet: the scene view's Paint Vegetation tool "
                + "paints it, over a terrain whose vegetation uses it.");
            return;
        }

        // None to full as black to white.
        int planeBytes = m_width * m_height;
        Diligent.Imaging.Image grey = new Diligent.Imaging.Image((uint)m_width, (uint)m_height,
            PixelFormat.RGBA8);
        Span<byte> rgba = grey.PixelData;
        int start = (int)m_plane * planeBytes;
        for (int i = 0; i < planeBytes; i++)
        {
            byte d = m_densities[start + i];
            rgba[(i * 4) + 0] = d;
            rgba[(i * 4) + 1] = d;
            rgba[(i * 4) + 2] = d;
            rgba[(i * 4) + 3] = 255;
        }

        m_preview.Show(grey);
    }

    private void ShowChoices()
    {
        if (m_planeChoice == null)
        {
            return;
        }

        string items = string.Empty;
        for (uint plane = 0; plane < System.Math.Max(m_planeCount, 1); plane++)
        {
            if (items.Length != 0)
            {
                items += "|";
            }

            items += PlaneName(plane, m_imported);
        }

        m_planeChoice.ItemsText = items;
        m_planeChoice.SelectedIndex = (int)m_plane;
    }

    private void ShowFacts()
    {
        if (m_imported)
        {
            SetFact("Source Size",
                (m_width > 0) ? $"{m_width} x {m_height}" : "Not read");
        }

        SetFact("Painted", m_painted ? "Yes" : "Not yet");
        if (m_painted && (m_plane < m_planeCount))
        {
            // How much of the plane shown lets anything grow.
            int planeBytes = m_width * m_height;
            int start = (int)m_plane * planeBytes;
            int covered = 0;
            for (int i = 0; i < planeBytes; i++)
            {
                covered += (m_densities[start + i] != 0) ? 1 : 0;
            }

            int percent = (planeBytes > 0)
                ? (((covered * 100) + (planeBytes / 2)) / planeBytes)
                : 0;
            SetFact("Covered", $"{percent}%");
        }
        else
        {
            SetFact("Covered", "None");
        }

        SetNotice("size", (m_painted && !m_imported)
            ? "Its width and height are fixed once painted: its planes are kept at that size."
            : string.Empty);
    }
}

/// Opens a VegetationMaskAsset in its page; a page asks for its services when it is made.
public sealed class VegetationMaskPageFactory : IEditorPageFactory
{
    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    /// `services` is borrowed and outlives it.
    public VegetationMaskPageFactory(AssetPageServicesSource services) =>
        m_services = services;

    public Type PrimaryType => typeof(VegetationMaskAsset);

    /// The page reads the asset's fields by reflection; a factory is reached through the
    /// registry's interface, which cannot carry the attribute.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads the asset's fields by reflection; the editor is not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new VegetationMaskPage(context, m_services.Make(), instance);
}
