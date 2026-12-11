using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.Imaging;
using Diligent.RHI;
using Diligent.VG;
using Diligent.VG.Renderer;
using Diligent.VG.SVG;

namespace Diligent.GUI;

// GpuPictureBaker: the GUI's IPictureBaker on the GPU.
//
// A picture the GUI asks for (an SVG at a size in device pixels) is queued; the host's frame
// records the queue (Record, on the frame's own command encoder, before the passes that sample
// it): each picture drawn through a VG renderer of its own into a texture of its own, which every
// window's renderer (its targets) is told to sample under the picture's key
// (RegisterExternalTexture), so a picture baked once shows in any window. Nothing is read back, so
// nothing waits: the frame that asked draws the picture as paths, and the next one draws it from
// the texture. The texture holds premultiplied colour in the canvas's blend space, as a layer's
// target does, so the GUI draws it with VGContext.DrawImagePremultiplied.
//
// A bake no draw has asked for in KeepFrames frames goes (the GUI's renderer forgets it first):
// that long unasked, no frame still in flight samples it. A window that goes takes its renderer
// out of the targets first (RemoveTarget), which forgets every bake. Bakes draw without stencil
// fills (the bake targets have no depth-stencil), as a context without a stencil-capable renderer
// does.
//
// Small pictures (icons) go into an atlas instead (AtlasRegion): pages of AtlasPageSize pixels,
// each picture in a place of its own with a transparent gutter round it, so pictures drawn one
// after another from a page are one draw. The pictures asked for since the last frame are drawn
// into their pages, one pass a page, each clipped to its place; a mask picture is drawn white, to
// take its tint when it is drawn. A page only fills: when no page has room, the atlas is packed
// anew from the pictures asked for in the last RecentFrames frames, its pages cleared and those
// pictures drawn again (meanwhile drawn as paths), and one more page is added while there are
// fewer than MostAtlasPages.

/// What a baker's renderer draws with: the VG shaders the GUI's renderer has (gradients and boxes
/// as it draws them; none of them but the first two required), the format and blend space of the
/// GUI's target (a bake holds colour as that target's layers do), and the frames in flight. The
/// modules are borrowed.
public struct PictureBakerSetup
{
    public ShaderModuleHandle VertexShader = ShaderModuleHandle.Invalid;
    public ShaderModuleHandle FragmentShader = ShaderModuleHandle.Invalid;
    public ShaderModuleHandle GradientRadialShader = ShaderModuleHandle.Invalid;
    public ShaderModuleHandle GradientConicShader = ShaderModuleHandle.Invalid;
    public ShaderModuleHandle DistanceFieldShader = ShaderModuleHandle.Invalid;
    public TextureFormat Format = TextureFormat.RGBA8UnormSrgb;
    public VGBlendSpace BlendSpace = VGBlendSpace.Linear;
    public int FrameCount = 2;

    /// Declared so the field initializers run: a defaulted setup would say RGBA8Unorm (the zero
    /// format) and no frames, where the Beef's constructor taking nothing said sRGB and two.
    public PictureBakerSetup()
    {
    }
}

public sealed class GpuPictureBaker : IPictureBaker, IDisposable
{
    /// Frames a bake stays after a draw last asked for it.
    public const ulong KeepFrames = 600;

    /// An atlas page's side, the gutter round each picture on it, and the most pages.
    public const uint AtlasPageSize = 1024;
    public const uint AtlasGutter = 1;
    public const int MostAtlasPages = 4;

    /// Packing a full atlas anew keeps the pictures asked for in this many frames.
    public const ulong RecentFrames = 60;

    /// The bakes' own renderer: its frame buffers are not the GUI's.
    private readonly VGRenderer m_renderer = new VGRenderer();

    private readonly VGContext m_canvas;

    /// The windows' renderers, which sample the bakes; borrowed.
    private readonly List<VGRenderer> m_targets = [];

    private readonly List<Entry> m_entries = [];
    private readonly List<AtlasPage> m_pages = [];
    private readonly List<AtlasEntry> m_atlas = [];

    /// Borrowed.
    private readonly IDevice m_device;

    private TextureFormat m_format = TextureFormat.RGBA8UnormSrgb;
    private bool m_packedThisFrame;
    private ulong m_frame;
    private ulong m_generation;

    /// `fonts` draws an SVG's text. The renderers that sample the bakes are its targets. Both
    /// borrowed.
    public GpuPictureBaker(IDevice device, IFontService? fonts)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_canvas = new VGContext(fonts);
    }

    public ulong Generation => m_generation;

    /// The bakes kept (drawn or waiting).
    public int BakeCount => m_entries.Count;

    /// The atlas's pictures kept (drawn or waiting) and its pages.
    public int AtlasPictureCount => m_atlas.Count;

    public int AtlasPageCount => m_pages.Count;

    public Result Initialize(PictureBakerSetup setup)
    {
        if (!setup.VertexShader.IsValid || !setup.FragmentShader.IsValid)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        m_format = setup.Format;
        VGTargetConfig config = new VGTargetConfig
        {
            BlendSpace = setup.BlendSpace,
        };

        Result started = m_renderer.Initialize(
            m_device,
            setup.VertexShader,
            setup.FragmentShader,
            setup.Format,
            setup.FrameCount,
            setup.DistanceFieldShader,
            setup.GradientRadialShader,
            setup.GradientConicShader,
            config);

        if (started.IsError)
        {
            return started;
        }

        m_canvas.SetPerPixelGradients(
            setup.GradientRadialShader.IsValid && setup.GradientConicShader.IsValid);
        return Result.Ok;
    }

    /// Forgets every bake (its targets first) and releases the renderer. The GPU must be done with
    /// them (a host disposes after its device is idle).
    public void Dispose()
    {
        foreach (Entry entry in m_entries)
        {
            Release(entry);
        }

        m_entries.Clear();
        foreach (AtlasPage page in m_pages)
        {
            Release(page);
        }

        m_pages.Clear();
        m_atlas.Clear();
        m_targets.Clear();
        if (m_renderer.IsInitialized)
        {
            m_renderer.Dispose();
        }
    }

    /// The fonts an SVG's text draws with from now on (the host's changed: a project's own).
    /// Borrowed.
    public void SetFontService(IFontService? fonts) => m_canvas.SetFontService(fonts);

    /// A renderer that samples the bakes (a window's): every bake drawn is registered with it,
    /// those drawn before too. Borrowed: RemoveTarget before it goes.
    public void AddTarget(VGRenderer target)
    {
        ArgumentNullException.ThrowIfNull(target);

        foreach (VGRenderer known in m_targets)
        {
            if (ReferenceEquals(known, target))
            {
                return;
            }
        }

        m_targets.Add(target);
        foreach (Entry entry in m_entries)
        {
            if (entry.View.IsValid)
            {
                target.RegisterExternalTexture(entry.Key, entry.View);
            }
        }

        foreach (AtlasPage page in m_pages)
        {
            if (page.View.IsValid)
            {
                target.RegisterExternalTexture(page.Key, page.View);
            }
        }
    }

    /// A renderer that goes (its window's): it forgets every bake, and is told of no more.
    public void RemoveTarget(VGRenderer target)
    {
        for (int i = 0; i < m_targets.Count; i++)
        {
            if (!ReferenceEquals(m_targets[i], target))
            {
                continue;
            }

            foreach (Entry entry in m_entries)
            {
                if (entry.View.IsValid)
                {
                    target.UnregisterExternalTexture(entry.Key);
                }
            }

            foreach (AtlasPage page in m_pages)
            {
                if (page.View.IsValid)
                {
                    target.UnregisterExternalTexture(page.Key);
                }
            }

            m_targets.RemoveAt(i);
            return;
        }
    }

    public ImageData? Baked(SVGDocument document, uint width, uint height)
    {
        ArgumentNullException.ThrowIfNull(document);

        foreach (Entry known in m_entries)
        {
            if (ReferenceEquals(known.Document, document) && (known.Width == width)
                && (known.Height == height))
            {
                known.LastAsked = m_frame;
                return known.View.IsValid ? known.Key : null;
            }
        }

        Entry entry = new Entry
        {
            Document = document,
            Width = width,
            Height = height,
            LastAsked = m_frame,
            Key = new ImageDataRef(width, height),
        };

        m_entries.Add(entry);
        return null;
    }

    public PictureRegion? AtlasRegion(SVGDocument document, uint width, uint height, bool mask)
    {
        ArgumentNullException.ThrowIfNull(document);

        if ((width == 0) || (height == 0) || (width > PictureRegion.LargestAtlasPicture)
            || (height > PictureRegion.LargestAtlasPicture))
        {
            return null;
        }

        foreach (AtlasEntry known in m_atlas)
        {
            if (ReferenceEquals(known.Document, document) && (known.Width == width)
                && (known.Height == height) && (known.Mask == mask))
            {
                known.LastAsked = m_frame;
                if (!known.Baked)
                {
                    return null;
                }

                return new PictureRegion(
                    m_pages[known.Page].Key,
                    new Rectangle(known.X, known.Y, width, height));
            }
        }

        AtlasEntry entry = new AtlasEntry
        {
            Document = document,
            Width = width,
            Height = height,
            Mask = mask,
            LastAsked = m_frame,
        };

        if (!Place(entry) && !(PackAnew() && Place(entry)))
        {
            // No room even packed anew: drawn as paths.
            return null;
        }

        m_atlas.Add(entry);
        return null;
    }

    /// Draws the pictures asked for since the last frame into textures, on `encoder` before the
    /// frame's passes that sample them, after the host waited for `frameIndex`'s last use (as it
    /// does before its own renderer's BeginFrame); and lets the bakes go that no draw has asked
    /// for in KeepFrames frames. True when any baked: the GUI redraws (Generation).
    public bool Record(ICommandEncoder encoder, int frameIndex)
    {
        ArgumentNullException.ThrowIfNull(encoder);

        m_frame++;
        for (int i = m_entries.Count; i > 0; i--)
        {
            Entry entry = m_entries[i - 1];
            if (m_frame - entry.LastAsked > KeepFrames)
            {
                Release(entry);
                m_entries.RemoveAt(i - 1);
            }
        }

        for (int i = m_atlas.Count; i > 0; i--)
        {
            if (m_frame - m_atlas[i - 1].LastAsked > KeepFrames)
            {
                // Its place stays empty until the atlas is packed anew.
                m_atlas.RemoveAt(i - 1);
            }
        }

        m_packedThisFrame = false;
        bool begun = false;
        bool baked = false;
        foreach (Entry entry in m_entries)
        {
            if (entry.View.IsValid || !m_renderer.IsInitialized)
            {
                continue;
            }

            Begin(frameIndex, ref begun);
            baked = Bake(encoder, frameIndex, entry) || baked;
        }

        for (int page = 0; (page < m_pages.Count) && m_renderer.IsInitialized; page++)
        {
            bool waiting = false;
            foreach (AtlasEntry entry in m_atlas)
            {
                waiting = waiting || ((entry.Page == page) && !entry.Baked);
            }

            if (!waiting)
            {
                continue;
            }

            Begin(frameIndex, ref begun);
            baked = BakePage(encoder, frameIndex, page) || baked;
        }

        if (baked)
        {
            m_generation++;
        }

        return baked;
    }

    private bool Bake(ICommandEncoder encoder, int frameIndex, Entry entry)
    {
        TextureDesc desc = new TextureDesc
        {
            Dimension = TextureDimension.Texture2D,
            Format = m_format,
            Width = entry.Width,
            Height = entry.Height,
            Depth = 1,
            Usage = TextureUsage.RenderTarget | TextureUsage.Sampled,
            Label = "picture bake",
        };

        Result<TextureHandle> texture = m_device.CreateTexture(desc);
        if (texture.IsOk)
        {
            entry.Texture = texture.Value;
        }

        if (entry.Texture.IsValid)
        {
            Result<TextureViewHandle> view =
                m_device.CreateTextureView(entry.Texture, new TextureViewDesc());
            if (view.IsOk)
            {
                entry.View = view.Value;
            }
        }

        if (!entry.View.IsValid)
        {
            Release(entry);
            return false;
        }

        m_canvas.Clear();
        SVGRenderer.Render(
            m_canvas, entry.Document!, new Rectangle(0.0f, 0.0f, entry.Width, entry.Height));
        VGRenderSlice slice =
            m_renderer.Prepare(m_canvas.GetBatch(), frameIndex, entry.Width, entry.Height);
        encoder.TransitionTexture(
            entry.Texture, ResourceState.Undefined, ResourceState.RenderTarget);

        RenderPassDesc pass = new RenderPassDesc
        {
            Label = "picture bake",
        };

        pass.ColorAttachments.Add(new ColorAttachment
        {
            View = entry.View,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = new ClearColor(0.0f, 0.0f, 0.0f, 0.0f),
        });

        IRenderPassEncoder? encoderPass = encoder.BeginRenderPass(pass);
        if (encoderPass != null)
        {
            if (slice.IsValid)
            {
                m_renderer.Render(encoderPass, entry.Width, entry.Height, frameIndex, slice);
            }

            encoderPass.End();
        }

        encoder.TransitionTexture(
            entry.Texture, ResourceState.RenderTarget, ResourceState.ShaderRead);
        foreach (VGRenderer target in m_targets)
        {
            target.RegisterExternalTexture(entry.Key, entry.View);
        }

        return true;
    }

    // The pictures waiting on page `index`, drawn into it in one pass, each clipped to its place.
    private bool BakePage(ICommandEncoder encoder, int frameIndex, int index)
    {
        AtlasPage page = m_pages[index];
        bool fresh = !page.Texture.IsValid;
        if (fresh)
        {
            TextureDesc desc = new TextureDesc
            {
                Dimension = TextureDimension.Texture2D,
                Format = m_format,
                Width = AtlasPageSize,
                Height = AtlasPageSize,
                Depth = 1,
                Usage = TextureUsage.RenderTarget | TextureUsage.Sampled,
                Label = "picture atlas",
            };

            Result<TextureHandle> texture = m_device.CreateTexture(desc);
            if (texture.IsOk)
            {
                page.Texture = texture.Value;
            }

            if (page.Texture.IsValid)
            {
                Result<TextureViewHandle> view =
                    m_device.CreateTextureView(page.Texture, new TextureViewDesc());
                if (view.IsOk)
                {
                    page.View = view.Value;
                }
            }

            if (!page.View.IsValid)
            {
                Release(page);
                return false;
            }
        }

        m_canvas.Clear();
        foreach (AtlasEntry entry in m_atlas)
        {
            if ((entry.Page != index) || entry.Baked)
            {
                continue;
            }

            Rectangle place = new Rectangle(entry.X, entry.Y, entry.Width, entry.Height);
            m_canvas.PushClipRect(place);
            Color? tint = entry.Mask ? Color.White : null;
            SVGRenderer.Render(m_canvas, entry.Document!, place, tint);
            m_canvas.PopClip();
        }

        VGRenderSlice slice =
            m_renderer.Prepare(m_canvas.GetBatch(), frameIndex, AtlasPageSize, AtlasPageSize);
        encoder.TransitionTexture(
            page.Texture,
            fresh ? ResourceState.Undefined : ResourceState.ShaderRead,
            ResourceState.RenderTarget);

        RenderPassDesc pass = new RenderPassDesc
        {
            Label = "picture atlas",
        };

        pass.ColorAttachments.Add(new ColorAttachment
        {
            View = page.View,
            LoadOp = page.Clear ? LoadOp.Clear : LoadOp.Load,
            StoreOp = StoreOp.Store,
            ClearValue = new ClearColor(0.0f, 0.0f, 0.0f, 0.0f),
        });

        IRenderPassEncoder? encoderPass = encoder.BeginRenderPass(pass);
        if (encoderPass != null)
        {
            if (slice.IsValid)
            {
                m_renderer.Render(encoderPass, AtlasPageSize, AtlasPageSize, frameIndex, slice);
            }

            encoderPass.End();
        }

        encoder.TransitionTexture(
            page.Texture, ResourceState.RenderTarget, ResourceState.ShaderRead);
        page.Clear = false;
        if (fresh)
        {
            foreach (VGRenderer target in m_targets)
            {
                target.RegisterExternalTexture(page.Key, page.View);
            }
        }

        foreach (AtlasEntry entry in m_atlas)
        {
            if (entry.Page == index)
            {
                entry.Baked = true;
            }
        }

        return true;
    }

    // The bakes' renderer's frame, begun once for the first bake the frame draws.
    private void Begin(int frameIndex, ref bool begun)
    {
        if (begun)
        {
            return;
        }

        m_renderer.BeginFrame(frameIndex);
        begun = true;
    }

    // A place on a page for `entry`, a page added when none has room and the atlas may grow.
    private bool Place(AtlasEntry entry)
    {
        uint width = entry.Width + (2 * AtlasGutter);
        uint height = entry.Height + (2 * AtlasGutter);
        for (int i = 0; i <= m_pages.Count; i++)
        {
            if (i == m_pages.Count)
            {
                if (m_pages.Count >= MostAtlasPages)
                {
                    return false;
                }

                m_pages.Add(new AtlasPage());
            }

            PackedPlace? at = m_pages[i].Packer.Place(width, height);
            if (at.HasValue)
            {
                entry.Page = i;
                entry.X = at.Value.X + AtlasGutter;
                entry.Y = at.Value.Y + AtlasGutter;
                entry.Baked = false;
                return true;
            }
        }

        return false;
    }

    // The atlas full: its pages emptied, the pictures asked for lately placed again (to be drawn
    // again), the rest forgotten. Once a frame at most; false when it already was.
    private bool PackAnew()
    {
        if (m_packedThisFrame)
        {
            return false;
        }

        m_packedThisFrame = true;
        foreach (AtlasPage page in m_pages)
        {
            page.Packer.Reset();
            page.Clear = true;
        }

        for (int i = m_atlas.Count; i > 0; i--)
        {
            AtlasEntry entry = m_atlas[i - 1];
            if ((m_frame - entry.LastAsked > RecentFrames) || !Place(entry))
            {
                m_atlas.RemoveAt(i - 1);
            }
        }

        return true;
    }

    private void Release(AtlasPage page)
    {
        if (page.View.IsValid)
        {
            foreach (VGRenderer target in m_targets)
            {
                target.UnregisterExternalTexture(page.Key);
            }

            TextureViewHandle view = page.View;
            m_device.DestroyTextureView(ref view);
            page.View = TextureViewHandle.Invalid;
        }

        if (page.Texture.IsValid)
        {
            TextureHandle texture = page.Texture;
            m_device.DestroyTexture(ref texture);
            page.Texture = TextureHandle.Invalid;
        }
    }

    private void Release(Entry entry)
    {
        if (entry.View.IsValid)
        {
            foreach (VGRenderer target in m_targets)
            {
                target.UnregisterExternalTexture(entry.Key);
            }

            TextureViewHandle view = entry.View;
            m_device.DestroyTextureView(ref view);
            entry.View = TextureViewHandle.Invalid;
        }

        if (entry.Texture.IsValid)
        {
            TextureHandle texture = entry.Texture;
            m_device.DestroyTexture(ref texture);
            entry.Texture = TextureHandle.Invalid;
        }
    }

    private sealed class Entry
    {
        /// The key, with the size; borrowed.
        public SVGDocument? Document { get; set; }

        public uint Width { get; set; }

        public uint Height { get; set; }

        public ulong LastAsked { get; set; }

        /// What the GUI's renderer knows the texture by.
        public ImageDataRef? Key { get; set; }

        public TextureHandle Texture { get; set; } = TextureHandle.Invalid;

        /// Set once drawn.
        public TextureViewHandle View { get; set; } = TextureViewHandle.Invalid;
    }

    private sealed class AtlasPage
    {
        public ShelfPacker Packer { get; } = new ShelfPacker(AtlasPageSize, AtlasPageSize);

        /// What the GUI's renderer knows the page by.
        public ImageDataRef Key { get; } = new ImageDataRef(AtlasPageSize, AtlasPageSize);

        public TextureHandle Texture { get; set; } = TextureHandle.Invalid;

        public TextureViewHandle View { get; set; } = TextureViewHandle.Invalid;

        /// Drawn into next with the page cleared first (new, or packed anew).
        public bool Clear { get; set; } = true;
    }

    private sealed class AtlasEntry
    {
        /// The key, with the size and mask; borrowed.
        public SVGDocument? Document { get; set; }

        public uint Width { get; set; }

        public uint Height { get; set; }

        public bool Mask { get; set; }

        public ulong LastAsked { get; set; }

        public int Page { get; set; }

        /// Its place on the page, inside its gutter.
        public uint X { get; set; }

        public uint Y { get; set; }

        public bool Baked { get; set; }
    }
}
