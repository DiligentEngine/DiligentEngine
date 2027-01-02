namespace Diligent.Editor.App;

using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.GUI;
using Diligent.Image.IO;
using Diligent.Image;
using Diligent.Pipeline.Importer;

// The import window's preview of a picture file: the image pages' ImagePreview over a bar of its own
// (Fit, 1:1, the zoom, the channels, the pixel under the pointer), with the facts the file's header
// gives: its size, its channels and depth as stored, and whether its alpha is used. It decodes the
// file as a task on the editor's pool, saying it is reading meanwhile. A domain whose importer makes
// an asset from a picture registers it for that asset type (ImageFilePreviewFactory.Register).

public sealed class ImageFilePreview : IImportPreview
{
    private readonly Node m_root;

    private readonly ImagePreview m_picture;

    private readonly List<string> m_facts = [];

    private System.Action? m_onChanged;

    /// The read it started, cancelled as it goes.
    private TaskHandle? m_read;

    /// Shows that it is reading `path` and submits the read to `tasks` (borrowed: it outlives this);
    /// the picture and its facts show when it comes back, or why it did not decode.
    public ImageFilePreview(string path, TaskPool tasks)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        m_root = BuildImageView();
        m_picture = new ImagePreview(m_root);
        m_picture.ShowNone(string.Create(CultureInfo.InvariantCulture,
            $"Reading {ImportPaths.FileNameOf(path)}..."));

        // What the worker reads, for the main thread to show: nothing else touches it until it is
        // back. A plain object shared between the two halves of one task, where the Beef counted its
        // references because each half owned one.
        Decoded decoded = new Decoded();
        m_read = tasks.Submit(string.Create(CultureInfo.InvariantCulture,
                $"Reading {ImportPaths.FileNameOf(path)}"),

            // On the worker: only the file and `decoded`.
            context =>
            {
                Decode(path, decoded);

                // Show says when it did not decode.
                return Result.Ok;
            },

            // On the main thread, and only while this preview lives (it cancels its task as it
            // goes).
            status => Show(decoded));
    }

    public Node View => m_root;

    public IReadOnlyList<string> Facts => m_facts;

    public ImagePreview Picture => m_picture;

    /// The picture's view: its bar (Fit, 1:1, the zoom, the channel, the pixel under the pointer) and
    /// the stage it shows in, with the ids an ImagePreview binds (as the image pages' markup has
    /// them), for a preview that shows a picture (a picture file's, a model's texture).
    public static Node BuildImageView()
    {
        Panel root = new Panel();
        root.AddClass("import-image");
        Panel bar = new Panel();
        bar.AddClasses("panel-toolbar image-bar");
        ToolButton fit = new ToolButton
        {
            Id = "image-fit",
            Icon = "Editor/Icons/maximize.svg",
            Tooltip = "Fit the picture (double click)",
        };
        ToolButton actual = new ToolButton
        {
            Id = "image-actual",
            Text = "1:1",
            Tooltip = "One pixel to one pixel",
        };
        Label zoom = new Label { Id = "image-zoom" };
        zoom.AddClasses("mono image-zoom");
        ComboBox channel = new ComboBox
        {
            Id = "image-channel",
            Tooltip = "The channels shown",
        };
        channel.AddClass("image-channel");

        // ImageChannel's order.
        foreach (string item in (string[])["RGBA", "RGB", "Red", "Green", "Blue", "Alpha"])
        {
            channel.AddItem(item);
        }

        channel.SelectedIndex = 0;
        Label readout = new Label { Id = "image-readout" };
        readout.AddClasses("mono image-readout");
        bar.AddChild(fit);
        bar.AddChild(actual);
        bar.AddChild(zoom);
        bar.AddChild(channel);
        bar.AddChild(new Spacer());
        bar.AddChild(readout);
        Panel stage = new Panel { Id = "image-stage" };
        stage.AddClass("image-stage");
        Panel empty = new Panel { Id = "image-empty" };
        empty.AddClasses("state-box image-empty");
        Label why = new Label { Id = "image-empty-text" };
        why.AddClass("state-text");
        empty.AddChild(why);
        root.AddChild(bar);
        root.AddChild(stage);
        root.AddChild(empty);
        return root;
    }

    public void SetOnChanged(System.Action? onChanged) => m_onChanged = onChanged;

    /// What the Beef's destructor did: the read no longer shows into a preview that has gone.
    public void StopReading()
    {
        m_read?.Cancel();
        m_read = null;
    }

    /// On the worker: the picture at `file` into `decoded`, as RGBA8, and its facts.
    private static void Decode(string file, Decoded decoded)
    {
        Diligent.Image.Image shown = new Diligent.Image.Image();
        if (ImageIO.LoadImage(file, shown).IsError || (shown.Width == 0)
            || (shown.Height == 0))
        {
            return;
        }

        // The display is 8-bit: converted through the image library (floats clamp).
        if (shown.Format != PixelFormat.RGBA8)
        {
            shown = shown.ConvertFormat(PixelFormat.RGBA8);
        }

        decoded.Pixels = shown;
        decoded.Facts.Add(string.Create(CultureInfo.InvariantCulture,
            $"{shown.Width} × {shown.Height}"));
        if (ImageIO.ReadImageFileInfo(file, out ImageFileInfo info))
        {
            decoded.Facts.Add(ChannelsText(info));
            if ((info.Channels == 2) || (info.Channels == 4))
            {
                decoded.Facts.Add(UsesAlpha(shown) ? "Uses alpha" : "Alpha unused");
            }
        }

        decoded.Ok = true;
    }

    /// The channels as the file stores them, and their depth: "RGBA, 8-bit".
    private static string ChannelsText(ImageFileInfo info)
    {
        string channels = info.Channels switch
        {
            1 => "Grey",
            2 => "Grey and alpha",
            3 => "RGB",
            _ => "RGBA",
        };
        string depth = info.Hdr ? "HDR" : (info.SixteenBit ? "16-bit" : "8-bit");
        return string.Create(CultureInfo.InvariantCulture, $"{channels}, {depth}");
    }

    /// Whether any pixel of an RGBA8 picture is less than opaque.
    private static bool UsesAlpha(Diligent.Image.Image pixels)
    {
        Span<byte> bytes = pixels.PixelData;
        for (int i = 3; i < bytes.Length; i += 4)
        {
            if (bytes[i] != 255)
            {
                return true;
            }
        }

        return false;
    }

    /// On the main thread: the read's result shown, or why there is none; the window told.
    private void Show(Decoded decoded)
    {
        if (!decoded.Ok)
        {
            m_picture.ShowNone("This file did not decode as a picture.");
        }
        else
        {
            m_facts.AddRange(decoded.Facts);
            decoded.Facts.Clear();
            m_picture.Show(decoded.Pixels!);
            decoded.Pixels = null;
        }

        m_onChanged?.Invoke();
    }

    /// What the worker reads, for the main thread to show.
    private sealed class Decoded
    {
        /// RGBA8, shown as is; Show takes it.
        public Diligent.Image.Image? Pixels;

        public bool Ok;

        public List<string> Facts { get; } = [];
    }
}

/// Previews the picture files an importer lists by one asset type.
public sealed class ImageFilePreviewFactory : IImportPreviewFactory
{
    public ImageFilePreviewFactory(Type type) => AssetType = type;

    public Type AssetType { get; }

    /// Registers the picture preview for the files listed by `type`.
    public static void Register(EditorContext context, Type type)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.ImportPreviews.Register(new ImageFilePreviewFactory(type));
    }

    public IImportPreview? Create(ImportPreviewSource file, TaskPool tasks) =>
        new ImageFilePreview(file.Path, tasks);
}
