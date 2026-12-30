using System;
using System.Collections.Generic;
using Diligent.GUI;
using Diligent.Render;
using Diligent.RHI;
using Diligent.Scenes;

namespace Diligent.Engine.GUI;

/// The GUI's GPU side: the VG shaders from the data mount, the pass renderer that draws both
/// tiers, what PrepareOverlay recorded for the screen tier and for which view, and the textures
/// canvases and world panels draw into.
public sealed class GuiRenderState : IDisposable
{
    /// sRGB, as the window's: the shaders write linear light, the texture encodes it, the scene
    /// samples linear light back.
    public const TextureFormat TargetTextureFormat = TextureFormat.RGBA8UnormSrgb;

    /// One per size a preview draws at, the least recently used let go past this.
    public const int PreviewStencilCount = 4;

    private bool m_previewStencilProbed;
    private ulong m_previewUses;

    /// BORROWED: whoever owns graphics outlives the subsystem's render state.
    public IDevice? Device;

    /// Owns the shader modules the renderer draws with: it goes after the renderer.
    public VgShaderLibrary Shaders { get; } = new VgShaderLibrary();

    /// Null when the shaders did not resolve.
    public GuiPassRenderer? Renderer;

    /// What PrepareOverlay recorded: the shared tier, and the drawn run's under it.
    public GuiPassRenderer.Prepared Screen = new GuiPassRenderer.Prepared();

    public GuiPassRenderer.Prepared RunScreen = new GuiPassRenderer.Prepared();

    public bool HasRunScreen;

    public ScreenOverlayView ScreenView = new ScreenOverlayView();

    public bool ScreenPrepared;

    /// What PrepareOverlay recorded for each scene view this frame, until its Render draws it.
    public List<(SceneOverlayView View, GuiPassRenderer.Prepared Prepared)> Scenes { get; } = [];

    /// The textures canvases and world panels draw into, one per texture root.
    public List<GuiTextureTarget> Targets { get; } = [];

    /// The previews' stencil attachments, single-sampled as the screen overlay's is, so a preview
    /// clips to rounded corners and fills complex paths as the game draws them. One per size a
    /// preview draws at (two previews of different sizes may draw in one frame, and an attachment
    /// must match its pass's size), the least recently used let go past PreviewStencilCount.
    public List<PreviewStencil> PreviewStencils { get; } = [];

    public TextureFormat PreviewStencilFormat = TextureFormat.Undefined;

    /// The textures first (the GPU waited for: the scene may still sample them), then the renderer
    /// (it waits for the GPU and lets its renderers go), then the modules it drew with.
    ///
    /// A BEEF DESTRUCTOR, so it is Dispose here and the subsystem's own teardown calls it: the
    /// ORDER is what the comment above is about, and a collector promises none of it.
    public void Dispose()
    {
        if ((Device != null) && ((Targets.Count != 0) || (PreviewStencils.Count != 0)))
        {
            Device.WaitIdle();
            foreach (GuiTextureTarget target in Targets)
            {
                Release(target);
            }

            foreach (PreviewStencil stencil in PreviewStencils)
            {
                Release(stencil);
            }
        }

        Targets.Clear();
        PreviewStencils.Clear();
        Renderer?.Dispose();
        Renderer = null;
        Shaders.Dispose();
    }

    /// `target`'s GPU objects let go; it stays, to be made again or dropped. Frames in flight may
    /// still sample or draw into them: the device keeps them until those frames are done.
    public void Release(GuiTextureTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);

        target.Pass.Destroy();
        if (target.View.IsValid)
        {
            Device!.DestroyTextureView(ref target.View);
        }

        if (target.Texture.IsValid)
        {
            Device!.DestroyTexture(ref target.Texture);
        }

        target.View = TextureViewHandle.Invalid;
        target.Texture = TextureHandle.Invalid;
    }

    public void Release(PreviewStencil stencil)
    {
        ArgumentNullException.ThrowIfNull(stencil);

        if (stencil.View.IsValid)
        {
            Device!.DestroyTextureView(ref stencil.View);
        }

        if (stencil.Texture.IsValid)
        {
            Device!.DestroyTexture(ref stencil.Texture);
        }

        stencil.View = TextureViewHandle.Invalid;
        stencil.Texture = TextureHandle.Invalid;
    }

    /// The stencil attachment for a preview of `width` x `height`, made at first use of that size;
    /// null when the device takes no stencil format or makes no texture (the preview then draws the
    /// plain pass, its clip paths as scissors).
    public PreviewStencil? EnsurePreviewStencil(uint width, uint height)
    {
        if (!m_previewStencilProbed)
        {
            PreviewStencilFormat = StencilFormatProbe.PickStencilFormat(Device!);
            m_previewStencilProbed = true;
        }

        if (PreviewStencilFormat == TextureFormat.Undefined)
        {
            return null;
        }

        m_previewUses++;
        foreach (PreviewStencil known in PreviewStencils)
        {
            if ((known.Width == width) && (known.Height == height))
            {
                known.Used = m_previewUses;
                return known;
            }
        }

        if (PreviewStencils.Count >= PreviewStencilCount)
        {
            // Frames in flight may still use the one let go: the device keeps it until they end.
            int oldest = 0;
            for (int i = 1; i < PreviewStencils.Count; i++)
            {
                if (PreviewStencils[i].Used < PreviewStencils[oldest].Used)
                {
                    oldest = i;
                }
            }

            Release(PreviewStencils[oldest]);
            PreviewStencils.RemoveAt(oldest);
        }

        TextureDesc desc = new TextureDesc
        {
            Dimension = TextureDimension.Texture2D,
            Format = PreviewStencilFormat,
            Width = width,
            Height = height,
            Depth = 1,
            Usage = TextureUsage.DepthStencil,
            Label = "GUI preview stencil",
        };
        if (!Device!.CreateTexture(desc).TryGetValue(out TextureHandle texture))
        {
            return null;
        }

        PreviewStencil made = new PreviewStencil
        {
            Width = width,
            Height = height,
            Used = m_previewUses,
            Texture = texture,
        };
        if (!Device.CreateTextureView(texture, new TextureViewDesc())
            .TryGetValue(out TextureViewHandle view))
        {
            Release(made);
            return null;
        }

        made.View = view;
        PreviewStencils.Add(made);
        return made;
    }

    /// `root`'s texture at `width` x `height`, made or made again at that size (the old one
    /// destroyed; the device keeps it while the scene's frames in flight sample it); null when the
    /// device makes none.
    public GuiTextureTarget? EnsureTarget(SceneRoot root, Scene scene, EntityHandle entity,
        uint width, uint height)
    {
        GuiTextureTarget? found = null;
        foreach (GuiTextureTarget target in Targets)
        {
            if (ReferenceEquals(target.Root, root))
            {
                found = target;
            }
        }

        if (found == null)
        {
            found = new GuiTextureTarget
            {
                Root = root,
                Scene = scene,
                Entity = entity,
            };
            Targets.Add(found);
        }

        found.Seen = true;
        if (found.Texture.IsValid && (found.Width == width) && (found.Height == height))
        {
            return found;
        }

        if (found.Texture.IsValid)
        {
            Release(found);
        }

        if (!Device!.CreateTexture(TextureDesc.RenderTarget(TargetTextureFormat, width, height, 1,
            "GUI texture")).TryGetValue(out TextureHandle texture))
        {
            found.Texture = TextureHandle.Invalid;
            return null;
        }

        found.Texture = texture;
        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TargetTextureFormat,
        };
        if (!Device.CreateTextureView(found.Texture, viewDesc)
            .TryGetValue(out TextureViewHandle view))
        {
            Device.DestroyTexture(ref found.Texture);
            found.Texture = TextureHandle.Invalid;
            found.View = TextureViewHandle.Invalid;
            return null;
        }

        found.View = view;
        found.Pass.Configure(Device);
        found.Multisampled = found.Pass.Create(TargetTextureFormat, width, height);
        found.Width = width;
        found.Height = height;
        found.State = ResourceState.Undefined;
        return found;
    }

    /// A preview's stencil attachment, for one size it draws at.
    public sealed class PreviewStencil
    {
        public uint Width;

        public uint Height;

        public TextureHandle Texture = TextureHandle.Invalid;

        public TextureViewHandle View = TextureViewHandle.Invalid;

        public ulong Used;
    }
}
