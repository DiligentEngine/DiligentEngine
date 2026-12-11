using Diligent.Core;
using Diligent.Engine.Render;
using Diligent.GUI;
using Diligent.RHI;
using Diligent.Scenes;
using Diligent.VG.Renderer;

namespace Diligent.Engine.GUI;

/// The textures: a canvas in RenderTexture mode and a world panel each draw into a texture of their
/// own once a frame, before the scene, after the frame's bakes; their entity's sprite (or decal)
/// shows it, and a world panel drives its entity's sprite outright.
public sealed partial class GuiSubsystem
{
    /// The transparent edge a world panel's texture keeps on each side: the quad's own edge falls
    /// in clear texels, smoothed by sampling, and the quad grows by the same share so the content
    /// keeps its authored size.
    private const uint PanelEdge = 2;

    /// How many textures canvases and panels draw into now.
    public int TextureCount => (m_renderState != null) ? m_renderState.Targets.Count : 0;

    /// The textures: the frame's bakes, then every render-texture canvas and world panel drawn into
    /// its texture, made or resized as it asks and left ready to sample; their entities' sprites
    /// (and a canvas's decal) shown them. By the host on its encoder before the scene draws, so the
    /// scene samples this frame's. Once a frame: a second call does nothing.
    public void RenderTextures(ICommandEncoder encoder, uint frameIndex)
    {
        if (!IsRenderReady || (m_texturesSerial == m_frameSerial))
        {
            return;
        }

        // Several pages of an editor share one GUI: once a frame.
        m_texturesSerial = m_frameSerial;
        GuiPassRenderer renderer = m_renderState!.Renderer!;

        // Before any pass samples them.
        _ = renderer.RecordBakes(encoder, frameIndex);
        foreach (GuiTextureTarget target in m_renderState.Targets)
        {
            target.Seen = false;
        }

        foreach (GuiSceneTier tier in m_sceneTiers)
        {
            SpriteComponentManager? sprites = tier.Scene!.GetSystem<SpriteComponentManager>();
            DecalComponentManager? decals = tier.Scene.GetSystem<DecalComponentManager>();
            GuiCanvasComponentManager? canvases =
                tier.Scene.GetSystem<GuiCanvasComponentManager>();
            canvases?.ForEachEdit((ref GuiCanvasComponent c, EntityHandle entity) =>
            {
                if ((c.RenderMode != GuiCanvasRenderMode.RenderTexture) || (c.RenderRoot == null))
                {
                    return;
                }

                TextureViewHandle was = c.RenderTextureView;
                GuiTextureTarget? target = m_renderState.EnsureTarget(c.RenderRoot, tier.Scene!,
                    entity, System.Math.Max(c.RenderTextureWidth, 1u),
                    System.Math.Max(c.RenderTextureHeight, 1u));
                c.RenderTexture = (target != null) ? target.Texture : TextureHandle.Invalid;
                c.RenderTextureView = (target != null) ? target.View : TextureViewHandle.Invalid;
                ShowTexture(sprites, decals, entity, was, c.RenderTextureView);
                if ((target == null) || !c.Visible || !tier.Scene!.IsEffectivelyActive(entity))
                {
                    // The texture kept, not drawn.
                    return;
                }

                StyleAndLayOut(c.RenderRoot, new Float2(target.Width, target.Height));
                DrawTexture(renderer, encoder, target, c.RenderRoot, 0, frameIndex);
            });

            // A world panel's sprite is driven outright: the quad in its entity's plane, a little
            // larger than the panel for the transparent edge its texture keeps, drawn after the
            // tone mapping so the panel keeps its authored colours, as the screen's GUI does.
            GuiWorldPanelComponentManager? panels =
                tier.Scene.GetSystem<GuiWorldPanelComponentManager>();
            panels?.ForEachEdit((ref GuiWorldPanelComponent c, EntityHandle entity) =>
            {
                if (c.RenderRoot == null)
                {
                    return;
                }

                Float2 pixels = GuiWorldMath.WorldPanelPixels(c);
                uint width = (uint)pixels.X + (2 * PanelEdge);
                uint height = (uint)pixels.Y + (2 * PanelEdge);
                GuiTextureTarget? target = m_renderState.EnsureTarget(c.RenderRoot, tier.Scene!,
                    entity, width, height);
                c.RenderTexture = (target != null) ? target.Texture : TextureHandle.Invalid;
                c.RenderTextureView = (target != null) ? target.View : TextureViewHandle.Invalid;
                bool shown = c.Visible && tier.Scene!.IsEffectivelyActive(entity);
                if (sprites != null)
                {
                    ref SpriteComponent sprite = ref sprites.Edit(entity);
                    if (System.Runtime.CompilerServices.Unsafe.IsNullRef(ref sprite))
                    {
                        sprite = ref sprites.Add(entity);
                    }

                    sprite.Orientation = SpriteOrientation.EntityOriented;
                    sprite.Size = new Float2(c.SizeMeters.X * width / pixels.X,
                        c.SizeMeters.Y * height / pixels.Y);
                    sprite.Texture = c.RenderTextureView;
                    sprite.Visible = shown && (target != null);
                    sprite.PostTonemap = true;
                }

                if ((target == null) || !shown)
                {
                    return;
                }

                StyleAndLayOut(c.RenderRoot, pixels);
                DrawTexture(renderer, encoder, target, c.RenderRoot, PanelEdge, frameIndex);
            });
        }

        // The textures whose canvas or panel went: a sprite or decal of a scene still here that
        // shows one lets it go, then it is destroyed (the device keeps it while a frame in flight
        // samples it).
        for (int i = m_renderState.Targets.Count - 1; i >= 0; i--)
        {
            GuiTextureTarget target = m_renderState.Targets[i];
            if (target.Seen)
            {
                continue;
            }

            bool sceneHere = false;
            foreach (GuiSceneTier tier in m_sceneTiers)
            {
                sceneHere = sceneHere || ReferenceEquals(tier.Scene, target.Scene);
            }

            if (sceneHere && target.View.IsValid)
            {
                SpriteComponentManager? sprites =
                    target.Scene!.GetSystem<SpriteComponentManager>();
                if (sprites != null)
                {
                    ref SpriteComponent sprite = ref sprites.Edit(target.Entity);
                    if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref sprite)
                        && (sprite.Texture == target.View))
                    {
                        sprite.Texture = TextureViewHandle.Invalid;
                    }
                }

                DecalComponentManager? decals = target.Scene.GetSystem<DecalComponentManager>();
                if (decals != null)
                {
                    ref DecalComponent decal = ref decals.Edit(target.Entity);
                    if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref decal)
                        && (decal.Texture == target.View))
                    {
                        decal.Texture = TextureViewHandle.Invalid;
                    }
                }
            }

            m_renderState.Release(target);
            m_renderState.Targets.RemoveAt(i);
        }
    }

    /// A render-texture canvas's entity's own sprite and decal shown its texture; one that showed
    /// the old one lets it go.
    private static void ShowTexture(SpriteComponentManager? sprites,
        DecalComponentManager? decals, EntityHandle entity, TextureViewHandle was,
        TextureViewHandle now)
    {
        if (sprites != null)
        {
            ref SpriteComponent sprite = ref sprites.Edit(entity);
            if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref sprite)
                && (now.IsValid || (sprite.Texture == was)))
            {
                sprite.Texture = now;
            }
        }

        if (decals != null)
        {
            ref DecalComponent decal = ref decals.Edit(entity);
            if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref decal)
                && (now.IsValid || (decal.Texture == was)))
            {
                decal.Texture = now;
            }
        }
    }

    /// A texture's content drawn into it: laid out at its size already (inset by `padding` on each
    /// side, left clear), offscreen layers first, then its pass, the texture left ready to sample.
    private static void DrawTexture(GuiPassRenderer renderer, ICommandEncoder encoder,
        GuiTextureTarget target, SceneRoot root, uint padding, uint frameIndex)
    {
        GuiPassView view = new GuiPassView
        {
            X = (int)padding,
            Y = (int)padding,
            Width = target.Width - (2 * padding),
            Height = target.Height - (2 * padding),
            Format = GuiRenderState.TargetTextureFormat,
            FrameIndex = frameIndex,
        };
        if (target.Multisampled)
        {
            VGTargetConfig config = target.Pass.ConfigFor();
            view.SampleCount = config.SampleCount;
            view.DepthStencilFormat = config.DepthStencilFormat;
        }

        GuiPassRenderer.Prepared prepared = renderer.Prepare(root, view, encoder);
        encoder.TransitionTexture(target.Texture, target.State, ResourceState.RenderTarget);
        ClearColor clear = new ClearColor(0.0f, 0.0f, 0.0f, 0.0f);
        RenderPassDesc pass = new RenderPassDesc();
        if (target.Multisampled)
        {
            pass = target.Pass.BeginPass(encoder, target.View, clear, "GUI texture");
        }
        else
        {
            ColorAttachment color = new ColorAttachment
            {
                View = target.View,
                LoadOp = LoadOp.Clear,
                StoreOp = StoreOp.Store,
                ClearValue = clear,
            };
            pass.ColorAttachments.Add(color);
        }

        IRenderPassEncoder? passEncoder = encoder.BeginRenderPass(pass);
        if (passEncoder != null)
        {
            renderer.Draw(passEncoder, prepared);
            passEncoder.End();
        }

        encoder.TransitionTexture(target.Texture, ResourceState.RenderTarget,
            ResourceState.ShaderRead);
        target.State = ResourceState.ShaderRead;
    }
}
