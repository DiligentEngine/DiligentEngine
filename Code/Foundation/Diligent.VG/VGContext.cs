namespace Diligent.VG;

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Fonts;
using Diligent.Imaging;
using static Diligent.Core.Hashing;
using static Diligent.Core.Math;
using static Diligent.Fonts.TextUtil;

/// The drawing surface: what a caller talks to, and what produces the batch a renderer consumes.
///
/// Everything is IMMEDIATE. A call appends geometry and, when the render state changed, closes the
/// previous command and opens a new one. Nothing is retained between frames except the baked
/// gradient ramps, which are content keyed so the renderer's own texture cache stays valid.
public sealed class VGContext
{
    /// How many distinct gradient ramps the cache holds before the whole of it is dropped.
    ///
    /// Generous: an interface with a handful of static gradients never approaches it. Only a
    /// continuously ANIMATED ramp colour mints new entries every frame.
    public const int MaxGradientLutCacheEntries = 256;

    /// Layers a batch holds before PushLayer falls back to an opacity push: each costs the
    /// renderer a pass and a uniform slot, of which it has 256 a frame, one per slice besides.
    public const int MaxLayers = 128;

    /// The widest layer blur, a sigma in device pixels: a pass costs six sigmas of taps a pixel.
    public const float MaxLayerBlur = 32.0f;

    /// The baked ramp's width. Two hundred and fifty six steps is enough that a ramp reads as
    /// smooth, and one row keeps it a trivial texture.
    private const uint GradientLutWidth = 256;

    /// The fringe width the tessellators get before the transform scale is divided out.
    private const float BaseFringe = 0.75f;

    private const int ShapedTextLimit = 4096;

    /// The farthest an effect's ramp may reach past the edge, in field units: the field ends at
    /// 0.5.
    private const float MaxEffectReach = 0.49f;

    private readonly VGBatch m_batch = new VGBatch();

    /// One white texel at index zero, which is what lets a solid colour draw share the textured
    /// pipeline rather than needing one of its own.
    private readonly OwnedImageData m_whiteTexture;

    /// Baked ramps keyed by their CONTENT, persisted across frames.
    ///
    /// Content keyed so identical ramps share one image: the stable identity the renderer's GPU
    /// texture cache keys on. A per frame pool made freed and reallocated ramps hit stale GPU
    /// textures, or leaked one per fill.
    private readonly Dictionary<ulong, OwnedImageData> m_gradientLutCache = [];

    /// Evicted ramps held one more frame, so the identities announced to the renderer are not
    /// already dangling while its own frame is still in flight.
    private readonly List<OwnedImageData> m_evictedLutHold = [];

    private readonly PathBuilder m_currentPath = new PathBuilder();

    /// Shaped single-line text, kept across frames: drawing a label shapes it once, not every
    /// frame it redraws.
    private readonly Dictionary<ulong, ShapedTextEntry> m_shapedText = [];

    private readonly List<VGState> m_stateStack = new List<VGState>(16);
    /// Not readonly, and nor are the three below: a layer SWAPS them aside, which is what gives
    /// its content a clip and opacity stack of its own and gives the enclosing ones back at the
    /// pop. The Beef said the same thing with its Swap macro.
    private List<ClipRectSave> m_clipStack = [];

    /// The stencil clips, outermost first.
    private List<ClipPathLevel> m_clipPaths = [];

    /// The scissor fallback's saves, when there is no stencil.
    private List<ClipRectSave> m_clipPathScissors = [];

    private List<float> m_opacityStack = [];

    /// What each open layer set aside; a save with no layer is an opacity push (layers off).
    private readonly List<LayerSave> m_layerStack = [];

    private IFontService? m_fontService;

    /// Texts shaped rather than found shaped already, for tests.
    private ulong m_shapeCount;

    /// The layer draws go into, -1 for the target.
    private int m_currentLayer = -1;
    private VGState m_currentState = new VGState();

    private VGBlendMode m_currentBlendMode = VGBlendMode.Normal;
    private VGDrawMode m_currentDrawMode = VGDrawMode.Default;
    private VGGradientSpread m_currentGradientSpread = VGGradientSpread.Pad;
    private int m_currentTextureIndex;
    private int m_commandStartIndex;

    private bool m_perPixelGradients;
    private bool m_analyticBoxes;
    private bool m_layersEnabled;

    /// The first batch past MaxLayers is logged, once.
    private bool m_layerCapLogged;

    private bool m_stencilFills;
    private bool m_pixelSnap = true;
    private float m_tolerance = 0.05f;

    public VGContext(IFontService? fontService = null)
    {
        m_fontService = fontService;

        byte[] whitePixel = [255, 255, 255, 255];
        m_whiteTexture = new OwnedImageData(1, 1, PixelFormat.RGBA8, whitePixel,
            ImageColorSpace.Linear);
        m_batch.Textures.Add(m_whiteTexture);
    }

    public IFontService? FontService => m_fontService;

    /// Lower means smoother curves and more vertices.
    public float Tolerance => m_tolerance;

    public bool PerPixelGradients => m_perPixelGradients;

    public bool AnalyticBoxes => m_analyticBoxes;

    public bool Layers => m_layersEnabled;

    public bool StencilFills => m_stencilFills;

    public bool PixelSnapEnabled => m_pixelSnap;

    public float Opacity => m_currentState.Opacity;

    public TextEffects TextEffects => m_currentState.TextEffects;

    public bool TextEffectsOnly => m_currentState.TextEffectsOnly;

    /// How many texts DrawText has shaped rather than found shaped already, for tests.
    public ulong ShapedTextCount => m_shapeCount;

    public Float2 CurrentPoint => m_currentPath.CurrentPoint;

    /// Replaces the font service.
    ///
    /// A caller PUSHES its current service before drawing, because a context built against a
    /// service that has since been replaced would resolve atlases the new one never made: null, a
    /// silent skip, and invisible text.
    public void SetFontService(IFontService? fontService) => m_fontService = fontService;

    // === output ===

    /// The batch, with the command in progress closed so it is complete.
    public VGBatch GetBatch()
    {
        FlushCurrentCommand();
        return m_batch;
    }

    /// Empties everything and resets the state for the next frame.
    public void Clear()
    {
        m_batch.Clear();
        m_stateStack.Clear();
        m_clipStack.Clear();
        m_clipPaths.Clear();
        m_clipPathScissors.Clear();
        m_opacityStack.Clear();
        m_layerStack.Clear();
        m_currentLayer = -1;
        m_currentState = new VGState();
        m_currentBlendMode = VGBlendMode.Normal;
        m_currentDrawMode = VGDrawMode.Default;
        m_currentGradientSpread = VGGradientSpread.Pad;
        m_currentTextureIndex = 0;
        m_commandStartIndex = 0;

        // Last frame's eviction list has been consumed by now, so the images it named can finally
        // go.
        m_evictedLutHold.Clear();

        if (m_gradientLutCache.Count > MaxGradientLutCacheEntries)
        {
            // Over budget, which means many DISTINCT ramps rather than many uses of a few. The
            // whole cache goes, and the renderer is told which identities died so it can drop the
            // textures it built from them. It never dereferences them, and they are held one more
            // frame regardless.
            foreach (KeyValuePair<ulong, OwnedImageData> entry in m_gradientLutCache)
            {
                m_batch.EvictedTextures.Add(entry.Value);
                m_evictedLutHold.Add(entry.Value);
            }

            m_gradientLutCache.Clear();
        }

        m_batch.Textures.Add(m_whiteTexture);
    }

    // === settings ===

    public void SetTolerance(float tolerance) => m_tolerance = tolerance;

    /// Turns on the per pixel radial and conic gradient pipelines.
    ///
    /// A host must ONLY enable this once its renderer has those shaders: without them those draw
    /// modes have no pipeline at all. Off, radial and conic fall back to the affine approximation
    /// every renderer can draw. A linear gradient is exact either way.
    public void SetPerPixelGradients(bool enabled) => m_perPixelGradients = enabled;

    /// DrawBox draws analytically: one quad, its fill and border from a signed distance in the box
    /// shader.
    ///
    /// The HOST opts in, once it gave the renderer the box shaders: without them a Box command has
    /// no pipeline. Off, DrawBox tessellates its fill and border as FillRoundedRect does.
    public void SetAnalyticBoxes(bool enabled) => m_analyticBoxes = enabled;

    /// PushLayer draws into offscreen layers.
    ///
    /// The HOST opts in, once its renderer was given the layer composite shader and it calls
    /// VGRenderer.RenderLayers before its pass. Off, a layer is an opacity push: each shape fades
    /// on its own and overlaps show through.
    public void SetLayers(bool enabled) => m_layersEnabled = enabled;

    /// Turns on stencil then cover for COMPLEX fills: holes, self intersection, and the even odd
    /// rule, which ear clipping gets wrong.
    ///
    /// Opt in by the host, and only once it has given the renderer a stencil attachment: a
    /// renderer without stencil pipelines drops the write and cover commands. A convex single
    /// contour keeps the direct path either way.
    public void SetStencilFills(bool enabled) => m_stencilFills = enabled;

    /// Snaps axis aligned rectangles, borders and straight lines to the device pixel grid and
    /// draws them WITHOUT a fringe, because an edge already on a pixel boundary is crisp and
    /// antialiasing it only blurs it. Rotated, curved and diagonal geometry is untouched.
    public void SetPixelSnapEnabled(bool enabled) => m_pixelSnap = enabled;

    // === state stack ===

    public void PushState() => m_stateStack.Add(m_currentState);

    public void PopState()
    {
        if (m_stateStack.Count > 0)
        {
            m_currentState = m_stateStack[^1];
            m_stateStack.RemoveAt(m_stateStack.Count - 1);
        }
    }

    // === transform ===

    public void SetTransform(Float4x4 transform) => m_currentState.Transform = transform;

    public Float4x4 GetTransform() => m_currentState.Transform;

    public void ResetTransform() => m_currentState.Transform = Float4x4.Identity();

    /// Pre multiplied, so a translate then a rotate rotates about the translated origin, which is
    /// what a nested drawing expects.
    public void Translate(float x, float y) => m_currentState.Transform =
        Float4x4.Translation(new Float3(x, y, 0.0f)) * m_currentState.Transform;

    public void Rotate(float radians) =>
        m_currentState.Transform = Float4x4.RotationZ(radians) * m_currentState.Transform;

    public void Scale(float sx, float sy) => m_currentState.Transform =
        Float4x4.Scale(new Float3(sx, sy, 1.0f)) * m_currentState.Transform;

    // === scissor clipping ===

    /// Inside a path clip, both apply: the draw is scissored and stencil tested.
    public void PushClipRect(Rectangle rect)
    {
        FlushCurrentCommand();
        m_clipStack.Add(new ClipRectSave(m_currentState.ClipRect, m_currentState.Scissored));

        Rectangle transformed = TransformRect(rect);

        // INTERSECTED with whatever is already active, so a nested clip can only ever shrink the
        // visible region.
        m_currentState.ClipRect = m_currentState.Scissored
            ? Rectangle.Intersect(m_currentState.ClipRect, transformed)
            : transformed;
        m_currentState.Scissored = true;
        RefreshClipMode();
    }

    public void PopClip()
    {
        FlushCurrentCommand();

        if (m_clipStack.Count == 0)
        {
            m_currentState.ClipRect = default;
            m_currentState.Scissored = false;
        }
        else
        {
            ClipRectSave saved = m_clipStack[^1];
            m_clipStack.RemoveAt(m_clipStack.Count - 1);
            m_currentState.ClipRect = saved.Rect;
            m_currentState.Scissored = saved.Scissored;
        }

        RefreshClipMode();
    }

    /// Whether a rectangle in CURRENT local coordinates could contribute any pixels.
    ///
    /// A caller uses this to skip tessellating geometry the scissor would discard anyway: a
    /// scrolled list draws its viewport rather than its whole contents, which is the difference
    /// between a frame and a frame that exceeds the renderer's vertex ceiling.
    public bool IsRectVisible(Rectangle rect)
    {
        if (!m_currentState.Scissored)
        {
            return true;
        }

        if (!HasClip(m_currentState.ClipRect))
        {
            return false;
        }

        return TransformRect(rect).Intersects(m_currentState.ClipRect);
    }

    /// The active scissor clip in CURRENT local coordinates: the bounds of its corners mapped back
    /// through the transform (a box around it under a rotation, never smaller). False when no clip
    /// is active, where everything can show. A caller with many children asks once which of them
    /// can show, rather than asking IsRectVisible of each.
    public bool GetLocalClipBounds(out Rectangle local)
    {
        local = default;
        if (!m_currentState.Scissored)
        {
            return false;
        }

        Rectangle clip = m_currentState.ClipRect;
        if (!HasClip(clip))
        {
            return true; // a degenerate clip: nothing shows
        }

        if (m_currentState.Transform == Float4x4.Identity())
        {
            local = clip;
            return true;
        }

        local = CornerBounds(clip, Inverse(m_currentState.Transform));
        return true;
    }

    // === opacity ===

    /// MULTIPLIES into whatever is already in effect, so nesting two halves gives a quarter rather
    /// than a half.
    public void PushOpacity(float opacity)
    {
        m_opacityStack.Add(m_currentState.Opacity);
        m_currentState.Opacity *= Clamp(opacity, 0.0f, 1.0f);
    }

    public void PopOpacity()
    {
        if (m_opacityStack.Count == 0)
        {
            m_currentState.Opacity = 1.0f;
            return;
        }

        m_currentState.Opacity = m_opacityStack[^1];
        m_opacityStack.RemoveAt(m_opacityStack.Count - 1);
    }

    // === text effects ===

    /// Effects drawn under the text drawn from here (an outline, a shadow, a glow), until changed,
    /// cleared or a PopState; part of the state PushState saves.
    public void SetTextEffects(TextEffects effects) => m_currentState.TextEffects = effects;

    public void ClearTextEffects() => m_currentState.TextEffects = new TextEffects();

    /// Text draws only its effects, not its glyphs: a paragraph of runs draws every run's effects
    /// first and its glyphs after, so no run's outline or shadow covers a neighbour.
    public void SetTextEffectsOnly(bool only) => m_currentState.TextEffectsOnly = only;

    // === modes ===

    /// Each of these CUTS the batch when it changes, because they are properties of a draw call
    /// rather than of a vertex.
    public void SetBlendMode(VGBlendMode mode)
    {
        if (mode == m_currentBlendMode)
        {
            return;
        }

        FlushCurrentCommand();
        m_currentBlendMode = mode;
    }

    public void SetDrawMode(VGDrawMode mode)
    {
        if (mode == m_currentDrawMode)
        {
            return;
        }

        FlushCurrentCommand();
        m_currentDrawMode = mode;
    }

    /// The ramp sampler's address mode. Two fills sharing one cached ramp may still spread
    /// differently, which is why this cuts the batch rather than riding on the texture.
    public void SetGradientSpread(VGGradientSpread spread)
    {
        if (spread == m_currentGradientSpread)
        {
            return;
        }

        FlushCurrentCommand();
        m_currentGradientSpread = spread;
    }

    // === the immediate mode path ===

    public void BeginPath() => m_currentPath.Clear();

    public void MoveTo(float x, float y) => m_currentPath.MoveTo(x, y);

    public void MoveTo(Float2 point) => m_currentPath.MoveTo(point);

    public void LineTo(float x, float y) => m_currentPath.LineTo(x, y);

    public void LineTo(Float2 point) => m_currentPath.LineTo(point);

    public void QuadTo(float cx, float cy, float x, float y) =>
        m_currentPath.QuadTo(cx, cy, x, y);

    public void QuadTo(Float2 control, Float2 end) => m_currentPath.QuadTo(control, end);

    public void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y) =>
        m_currentPath.CubicTo(c1x, c1y, c2x, c2y, x, y);

    public void CubicTo(Float2 c1, Float2 c2, Float2 end) => m_currentPath.CubicTo(c1, c2, end);

    public void ArcTo(float rx, float ry, float xAxisRotation, bool largeArc, bool sweep, float x,
        float y) => m_currentPath.ArcTo(rx, ry, xAxisRotation, largeArc, sweep, x, y);

    public void ArcTo(float rx, float ry, float xAxisRotation, bool largeArc, bool sweep,
        Float2 to) => m_currentPath.ArcTo(rx, ry, xAxisRotation, largeArc, sweep, to);

    public void ClosePath() => m_currentPath.Close();

    public void Fill(Color color, FillRule fillRule = FillRule.EvenOdd, bool antiAlias = true)
    {
        if (m_currentPath.CommandCount == 0)
        {
            return;
        }

        FillPath(m_currentPath.ToPath(), color, fillRule, antiAlias);
    }

    public void Fill(IVGFill fill, FillRule fillRule = FillRule.EvenOdd, bool antiAlias = true)
    {
        if (m_currentPath.CommandCount == 0)
        {
            return;
        }

        FillPath(m_currentPath.ToPath(), fill, fillRule, antiAlias);
    }

    public void Stroke(Color color, StrokeStyle style, ReadOnlySpan<float> dashPattern = default,
        bool antiAlias = true)
    {
        if (m_currentPath.CommandCount == 0)
        {
            return;
        }

        StrokePath(m_currentPath.ToPath(), color, style, dashPattern, antiAlias);
    }

    public void Stroke(Color color, float thickness = 1.0f) =>
        Stroke(color, new StrokeStyle(thickness));

    // === path clipping ===

    /// Clips subsequent draws to a path, by the non zero rule, within any path clip already
    /// active.
    ///
    /// Clips NEST, each the intersection of its path and the clips around it, so a rounded card
    /// can hold a list of rounded items; a rectangle clip (PushClipRect) inside or around one
    /// still applies. Requires stencil fills. WITHOUT them it degrades to a scissor of the path's
    /// transformed bounds, which is coarse but contained: too much is drawn rather than the wrong
    /// thing. Balance with PopClipPath before Clear or the frame's end.
    public void PushClipPath(Path path)
    {
        ClipPathLevel level = new ClipPathLevel();
        PathFlattener.Flatten(path, GetScaledTolerance(), level.SubPaths);

        if (!m_stencilFills)
        {
            PushClipPathAsScissor(level.SubPaths);
            return;
        }

        FlushCurrentCommand();
        level.Transform = m_currentState.Transform;
        Rectangle outer = (m_clipPaths.Count == 0) ? default : m_clipPaths[^1].Bounds;
        level.Bounds = EmitClipLevel(level, m_clipPaths.Count > 0, outer);
        m_clipPaths.Add(level);
        RefreshClipMode();
    }

    /// Ends the innermost path clip: the clip around it applies again.
    public void PopClipPath()
    {
        FlushCurrentCommand();
        if ((m_clipPathScissors.Count > 0) && (m_clipPaths.Count == 0))
        {
            ClipRectSave saved = m_clipPathScissors[^1];
            m_clipPathScissors.RemoveAt(m_clipPathScissors.Count - 1);
            m_currentState.ClipRect = saved.Rect;
            m_currentState.Scissored = saved.Scissored;
            RefreshClipMode();
            return;
        }

        if (m_clipPaths.Count == 0)
        {
            RefreshClipMode();
            return;
        }

        // Every mask bit lies inside the outermost clip's bounds: clear them, then rebuild the
        // clips that remain from the outermost in. Nesting is shallow, so the replay is cheap.
        Rectangle outermost = m_clipPaths[0].Bounds;
        m_clipPaths.RemoveAt(m_clipPaths.Count - 1);
        ClearClipMask(outermost);
        for (int i = 0; i < m_clipPaths.Count; i++)
        {
            m_clipPaths[i].Bounds = EmitClipLevel(m_clipPaths[i], i > 0,
                (i > 0) ? m_clipPaths[i - 1].Bounds : default);
        }

        RefreshClipMode();
    }

    // === layers ===

    /// Draws what follows into an offscreen layer, composited into what is under it once, at
    /// PopLayer, with `opacity` and `blendMode`: a group fades as one, its overlapping parts never
    /// showing through each other.
    ///
    /// Inside, opacity starts again at one and no clip applies; the clips around the layer apply
    /// to its composite. The transform carries on. `blur` blurs the layer before its composite, a
    /// Gaussian of that sigma in device pixels, up to MaxLayerBlur. Without SetLayers, or past
    /// MaxLayers in a batch, an opacity push instead, and no blur. `color` filters the layer
    /// before its composite (CSS's colour functions, VGColorMatrix), the identity when null, and
    /// `shadow` draws a blurred, tinted copy of the result under it (CSS's drop-shadow(), its blur
    /// up to MaxLayerBlur); without layers both are dropped with it.
    public void PushLayer(float opacity, VGBlendMode blendMode = VGBlendMode.Normal,
        float blur = 0.0f, VGColorMatrix? color = null, VGDropShadow shadow = default)
    {
        if (!m_layersEnabled || !HasLayerRoom())
        {
            PushOpacity(opacity);

            // Layer -1: PopLayer pops the opacity.
            m_layerStack.Add(new LayerSave());
            return;
        }

        FlushCurrentCommand();
        LayerSave save = new LayerSave
        {
            State = m_currentState,
            FirstCommand = m_batch.Commands.Count,
        };

        (save.ClipPaths, m_clipPaths) = (m_clipPaths, save.ClipPaths);
        (save.ClipStack, m_clipStack) = (m_clipStack, save.ClipStack);
        (save.ClipPathScissors, m_clipPathScissors) = (m_clipPathScissors, save.ClipPathScissors);
        (save.OpacityStack, m_opacityStack) = (m_opacityStack, save.OpacityStack);

        m_currentState.ClipRect = default;
        m_currentState.Scissored = false;
        m_currentState.ClipMode = VGClipMode.None;
        m_currentState.Opacity = 1.0f;

        VGLayer layer = new VGLayer
        {
            Parent = m_currentLayer,
            Opacity = Clamp(opacity, 0.0f, 1.0f),
            BlendMode = blendMode,
            Blur = Clamp(blur, 0.0f, MaxLayerBlur),
            Color = color ?? VGColorMatrix.Identity,
            Shadow = shadow,
        };
        layer.Shadow.Blur = Clamp(shadow.Blur, 0.0f, MaxLayerBlur);

        save.Layer = m_batch.Layers.Count;
        m_batch.Layers.Add(layer);
        m_currentLayer = save.Layer;
        m_layerStack.Add(save);
    }

    /// Ends the innermost layer: its content's bounds are taken, the state around it comes back,
    /// and its composite is drawn there.
    public void PopLayer()
    {
        if (m_layerStack.Count == 0)
        {
            return;
        }

        if (m_layerStack[^1].Layer < 0)
        {
            m_layerStack.RemoveAt(m_layerStack.Count - 1);
            PopOpacity();
            return;
        }

        FlushCurrentCommand();
        LayerSave save = m_layerStack[^1];
        m_layerStack.RemoveAt(m_layerStack.Count - 1);
        int index = save.Layer;
        Rectangle content = LayerContentBounds(index, save.FirstCommand);

        // A blur spreads three sigmas past what was drawn, and needs that margin transparent; a
        // drop shadow's blur spreads the blurred layer further (its offset moves the composite).
        VGLayer drawn = m_batch.Layers[index];
        float spread = Ceil(3.0f * (drawn.Blur + (drawn.Shadow.IsNone ? 0.0f : drawn.Shadow.Blur)));
        Rectangle bounds = HasClip(content)
            ? new Rectangle(content.X - spread, content.Y - spread,
                content.Width + (2.0f * spread), content.Height + (2.0f * spread))
            : content;

        Span<VGLayer> layers = CollectionsMarshal.AsSpan(m_batch.Layers);
        layers[index].Bounds = bounds;
        m_currentState = save.State;

        // The layer's own (balanced, so empty) stacks go with the save.
        (save.ClipPaths, m_clipPaths) = (m_clipPaths, save.ClipPaths);
        (save.ClipStack, m_clipStack) = (m_clipStack, save.ClipStack);
        (save.ClipPathScissors, m_clipPathScissors) = (m_clipPathScissors, save.ClipPathScissors);
        (save.OpacityStack, m_opacityStack) = (m_opacityStack, save.OpacityStack);

        m_currentLayer = layers[index].Parent;
        if (!HasClip(bounds))
        {
            return; // nothing drawn: nothing to composite
        }

        VGLayer layer = m_batch.Layers[index];
        float alpha = layer.Opacity * m_currentState.Opacity;
        if (!layer.Shadow.IsNone)
        {
            EmitComposite(index, alpha * layer.Shadow.Color.A, layer.BlendMode, true,
                layer.Shadow.Offset, true);
        }

        EmitComposite(index, alpha, layer.BlendMode, true);
    }

    /// Blurs what is already drawn behind `rect` (rounded by `radii`) by a Gaussian of `sigma`
    /// device pixels, as CSS's backdrop-filter does; a panel's own translucent background then
    /// goes over it.
    ///
    /// The backdrop is what this canvas drew before, in the target the call is in (a layer's, or
    /// the canvas's), not what lies under the canvas. Everything drawn there so far moves into a
    /// layer of its own, composited as before, whose blurred copy the shape shows. Without layers,
    /// past MaxLayers, or inside a clip path (whose stencil mask could not follow the move),
    /// nothing is drawn.
    public void DrawBackdropBlur(Rectangle rect, CornerRadii radii, float sigma)
    {
        if (!m_layersEnabled || !HasLayerRoom() || (m_clipPaths.Count > 0) || (sigma <= 0.0f)
            || (rect.Width <= 0.0f) || (rect.Height <= 0.0f))
        {
            return;
        }

        FlushCurrentCommand();
        int first = (m_layerStack.Count == 0) ? 0 : m_layerStack[^1].FirstCommand;
        int index = m_batch.Layers.Count;

        // The target's commands so far, and the layers composited into it, move into the new
        // layer.
        Span<VGCommand> commands = CollectionsMarshal.AsSpan(m_batch.Commands);
        for (int c = first; c < commands.Length; c++)
        {
            if (commands[c].Layer == m_currentLayer)
            {
                commands[c].Layer = index;
            }
        }

        Span<VGLayer> existing = CollectionsMarshal.AsSpan(m_batch.Layers);
        for (int l = 0; l < existing.Length; l++)
        {
            if ((existing[l].Parent == m_currentLayer) && !IsOpenLayer(l))
            {
                existing[l].Parent = index;
            }
        }

        VGLayer behind = new VGLayer
        {
            Parent = m_currentLayer,
            BackdropBlur = Clamp(sigma, 0.0f, MaxLayerBlur),
        };

        m_batch.Layers.Add(behind);
        Rectangle bounds = LayerContentBounds(index, first);
        CollectionsMarshal.AsSpan(m_batch.Layers)[index].Bounds = bounds;
        if (!HasClip(bounds))
        {
            // Nothing behind it: nothing to blur, and the empty layer is never drawn.
            return;
        }

        // As drawn: its opacities and clips are its own.
        EmitComposite(index, 1.0f, VGBlendMode.Normal, false);

        // The shape, tessellated, sampling the blurred copy.
        PathBuilder builder = new PathBuilder();
        ShapeBuilder.BuildRoundedRect(rect, radii, builder);
        int firstShape = m_batch.Commands.Count;
        FillPath(builder.ToPath(), new Color(1.0f, 1.0f, 1.0f, 1.0f), FillRule.NonZero, true);
        FlushCurrentCommand();

        Span<VGCommand> shaped = CollectionsMarshal.AsSpan(m_batch.Commands);
        for (int c = firstShape; c < shaped.Length; c++)
        {
            shaped[c].DrawMode = VGDrawMode.Layer;
            shaped[c].CompositeLayer = index;
            shaped[c].Backdrop = true;
        }
    }

    // === filling and stroking paths ===

    /// Fills a path with one colour.
    public void FillPath(Path path, Color color, FillRule fillRule = FillRule.EvenOdd,
        bool antiAlias = true)
    {
        if (m_stencilFills)
        {
            List<FlattenedSubPath> subPaths = [];
            PathFlattener.Flatten(path, GetScaledTolerance(), subPaths);

            if (NeedsStencilFill(subPaths))
            {
                EmitStencilFill(subPaths, fillRule, ApplyOpacity(color), null);
                return;
            }
        }

        SetupForSolidDraw();
        int startVertex = m_batch.Vertices.Count;
        FillTessellator.Tessellate(path, fillRule, ApplyOpacity(color), antiAlias,
            m_batch.Vertices, m_batch.Indices, GetScaledTolerance(), GetScaledFringe());
        TransformVertices(startVertex);
    }

    /// Fills a path with a style.
    ///
    /// A gradient bakes its ramp into a texture and the tessellator emits the gradient parameter
    /// per vertex, so the ramp is sampled PER PIXEL: exact for any number of stops, with none of
    /// the banding an interpolated colour gives.
    public void FillPath(Path path, IVGFill fill, FillRule fillRule = FillRule.EvenOdd,
        bool antiAlias = true)
    {
        if (m_stencilFills)
        {
            List<FlattenedSubPath> subPaths = [];
            PathFlattener.Flatten(path, GetScaledTolerance(), subPaths);

            if (NeedsStencilFill(subPaths))
            {
                EmitStencilFill(subPaths, fillRule, Color.White, fill);
                return;
            }
        }

        VGGradientTess gradientTess = BindGradientLut(fill);
        int startVertex = m_batch.Vertices.Count;

        FillTessellator.TessellateWithFill(path, fillRule, fill, antiAlias, m_batch.Vertices,
            m_batch.Indices, GetScaledTolerance(), GetScaledFringe(), gradientTess);

        ApplyOpacityToVertices(startVertex);
        TransformVertices(startVertex);

        if (gradientTess != VGGradientTess.Gouraud)
        {
            RestoreDefaultSampling();
        }
    }

    public void StrokePath(Path path, Color color, StrokeStyle style,
        ReadOnlySpan<float> dashPattern = default, bool antiAlias = true)
    {
        SetupForSolidDraw();

        List<FlattenedSubPath> subPaths = [];
        PathFlattener.Flatten(path, GetScaledTolerance(), subPaths);

        int startVertex = m_batch.Vertices.Count;
        Color opaqueColor = ApplyOpacity(color);
        float fringe = GetScaledFringe();

        foreach (FlattenedSubPath subPath in subPaths)
        {
            if (subPath.Points.Count < 2)
            {
                continue;
            }

            StrokeTessellator.Tessellate(CollectionsMarshal.AsSpan(subPath.Points),
                subPath.IsClosed, style, dashPattern, antiAlias, opaqueColor, m_batch.Vertices,
                m_batch.Indices, fringe);
        }

        TransformVertices(startVertex);
    }

    // === commands ===

    private static bool HasClip(Rectangle rect) => (rect.Width > 0.0f) && (rect.Height > 0.0f);

    private static bool SameRect(Rectangle a, Rectangle b) =>
        (a.X == b.X) && (a.Y == b.Y) && (a.Width == b.Width) && (a.Height == b.Height);

    private static void AppendRect(PathBuilder builder, Rectangle rect)
    {
        builder.MoveTo(rect.X, rect.Y);
        builder.LineTo(rect.X + rect.Width, rect.Y);
        builder.LineTo(rect.X + rect.Width, rect.Y + rect.Height);
        builder.LineTo(rect.X, rect.Y + rect.Height);
        builder.Close();
    }

    private static Rectangle Inset(Rectangle rect, float thickness)
    {
        float half = thickness * 0.5f;
        return new Rectangle(rect.X + half, rect.Y + half, rect.Width - thickness,
            rect.Height - thickness);
    }

    /// The bounds of the rect's four corners mapped through `transform`.
    private static Rectangle CornerBounds(Rectangle rect, Float4x4 transform)
    {
        Float2[] corners =
        [
            TransformPoint2D(new Float2(rect.X, rect.Y), transform),
            TransformPoint2D(new Float2(rect.X + rect.Width, rect.Y), transform),
            TransformPoint2D(new Float2(rect.X, rect.Y + rect.Height), transform),
            TransformPoint2D(new Float2(rect.X + rect.Width, rect.Y + rect.Height), transform),
        ];

        Float2 low = corners[0];
        Float2 high = corners[0];
        foreach (Float2 corner in corners)
        {
            low = new Float2(Min(low.X, corner.X), Min(low.Y, corner.Y));
            high = new Float2(Max(high.X, corner.X), Max(high.Y, corner.Y));
        }

        return new Rectangle(low.X, low.Y, high.X - low.X, high.Y - low.Y);
    }

    /// Closes a command with an explicit fill phase.
    ///
    /// The stencil passes use this rather than the ordinary flush because neither can ever merge
    /// with a neighbour: each is a distinct stencil operation.
    private void PushExplicitCommand(int startIndex, VGFillPhase phase, FillRule fillRule)
    {
        int indexCount = m_batch.Indices.Count - startIndex;
        if (indexCount <= 0)
        {
            return;
        }

        VGCommand command = CurrentCommand(startIndex, indexCount);
        command.FillPhase = phase;
        command.FillRule = fillRule;
        m_batch.Commands.Add(command);
        m_commandStartIndex = m_batch.Indices.Count;
    }

    /// Closes the command in progress, if it has any geometry.
    ///
    /// Called before every state change, so a command covers exactly the run of indices drawn
    /// under one state.
    private void FlushCurrentCommand()
    {
        int indexCount = m_batch.Indices.Count - m_commandStartIndex;
        if (indexCount <= 0)
        {
            return;
        }

        m_batch.Commands.Add(CurrentCommand(m_commandStartIndex, indexCount));
        m_commandStartIndex = m_batch.Indices.Count;
    }

    private VGCommand CurrentCommand(int startIndex, int indexCount)
    {
        VGCommand command = new VGCommand
        {
            StartIndex = startIndex,
            IndexCount = indexCount,
            TextureIndex = m_currentTextureIndex,
            ClipRect = m_currentState.ClipRect,
            ClipMode = m_currentState.ClipMode,
            Scissored = m_currentState.Scissored
                && (m_currentState.ClipMode == VGClipMode.Stencil),
            BlendMode = m_currentBlendMode,
            StencilRef = m_currentState.StencilRef,
            DrawMode = m_currentDrawMode,
            GradientSpread = m_currentGradientSpread,
            Layer = m_currentLayer,
        };

        return command;
    }

    /// The clip mode the state's clips call for: the stencil while path clips are active (with the
    /// scissor too when a rectangle clip is), the scissor alone, or none.
    private void RefreshClipMode() =>
        m_currentState.ClipMode = (m_clipPaths.Count > 0)
            ? VGClipMode.Stencil
            : (m_currentState.Scissored ? VGClipMode.Scissor : VGClipMode.None);

    // === transform helpers ===

    /// The largest scale the current transform applies, which both the tolerance and the fringe
    /// divide by.
    private float TransformScale()
    {
        Float4x4 m = m_currentState.Transform;
        float sx = Length(new Float2(m[0, 0], m[0, 1]));
        float sy = Length(new Float2(m[1, 0], m[1, 1]));
        return Max(sx, sy);
    }

    /// The tolerance adjusted for the transform: a shape scaled up needs a TIGHTER tolerance in
    /// local space to look as smooth on screen.
    private float GetScaledTolerance()
    {
        if (m_currentState.Transform == Float4x4.Identity())
        {
            return m_tolerance;
        }

        float scale = TransformScale();
        return (scale > 0.0001f) ? (m_tolerance / scale) : m_tolerance;
    }

    /// The fringe width, kept roughly constant in SCREEN pixels.
    ///
    /// The fringe is built in local space and then scaled by the transform, so it is pre divided
    /// here. Without that a scaled up shape gets a proportionally wider and blurrier edge.
    private float GetScaledFringe()
    {
        if (m_currentState.Transform == Float4x4.Identity())
        {
            return BaseFringe;
        }

        float scale = TransformScale();
        return (scale > 0.0001f) ? (BaseFringe / scale) : BaseFringe;
    }

    /// Whether the transform has no rotation or skew, so device axis aligned geometry maps to axis
    /// aligned pixels and snapping is safe.
    private bool TransformIsAxisAligned()
    {
        Float4x4 m = m_currentState.Transform;
        return (Abs(m[0, 1]) < 1.0e-4f) && (Abs(m[1, 0]) < 1.0e-4f);
    }

    /// The per axis device scale, valid only when the transform is axis aligned.
    private Float2 DeviceScale()
    {
        Float4x4 m = m_currentState.Transform;
        return new Float2(Abs(m[0, 0]), Abs(m[1, 1]));
    }

    private Float2 TransformPoint(Float2 point)
    {
        if (m_currentState.Transform == Float4x4.Identity())
        {
            return point;
        }

        return TransformPoint2D(point, m_currentState.Transform);
    }

    /// The Beef wrote `mBatch.Vertices[i].Position = ...`, whose List indexer hands back a
    /// reference. C#'s hands back a copy and refuses the field assignment, so the edit goes
    /// through the list's own backing span.
    private void TransformVertices(int startVertex)
    {
        if (m_currentState.Transform == Float4x4.Identity())
        {
            return;
        }

        Span<VGVertex> vertices = CollectionsMarshal.AsSpan(m_batch.Vertices);
        for (int i = startVertex; i < vertices.Length; i++)
        {
            vertices[i].Position = TransformPoint2D(vertices[i].Position,
                m_currentState.Transform);
        }
    }

    /// The bounds of the rect's four corners under the current transform: under a rotation or a
    /// flip two opposite corners alone can swap, giving a negative size.
    private Rectangle TransformRect(Rectangle rect)
    {
        if (m_currentState.Transform == Float4x4.Identity())
        {
            return rect;
        }

        return CornerBounds(rect, m_currentState.Transform);
    }

    /// Folds the state's opacity into a colour's alpha.
    private Color ApplyOpacity(Color color)
    {
        if (m_currentState.Opacity >= 1.0f)
        {
            return color;
        }

        return new Color(color.R, color.G, color.B, color.A * m_currentState.Opacity);
    }

    private void ApplyOpacityToVertices(int startVertex)
    {
        if (m_currentState.Opacity >= 1.0f)
        {
            return;
        }

        Span<VGVertex> vertices = CollectionsMarshal.AsSpan(m_batch.Vertices);
        for (int i = startVertex; i < vertices.Length; i++)
        {
            vertices[i].Color = ApplyOpacity(vertices[i].Color);
        }
    }

    // === filled shapes ===

    public void FillRect(Rectangle rect, Color color)
    {
        // Snapped and fringeless when it can be: an axis aligned edge on a pixel boundary is
        // already crisp, and a fringe would only blur it.
        if (m_pixelSnap && TransformIsAxisAligned())
        {
            Float2 p0 = TransformPoint(new Float2(rect.X, rect.Y));
            Float2 p1 = TransformPoint(new Float2(rect.X + rect.Width, rect.Y + rect.Height));
            SetupForSolidDraw();
            EmitDeviceRect(Round(Min(p0.X, p1.X)), Round(Min(p0.Y, p1.Y)),
                Round(Max(p0.X, p1.X)), Round(Max(p0.Y, p1.Y)), ApplyOpacity(color));
            return;
        }

        PathBuilder builder = new PathBuilder();
        AppendRect(builder, rect);
        FillPath(builder.ToPath(), color);
    }

    public void FillRoundedRect(Rectangle rect, float radius, Color color) =>
        FillRoundedRect(rect, new CornerRadii(radius), color);

    public void FillRoundedRect(Rectangle rect, CornerRadii radii, Color color)
    {
        // No radius means it is a rectangle, which has a crisper path.
        if (radii.IsZero)
        {
            FillRect(rect, color);
            return;
        }

        if (m_analyticBoxes)
        {
            // Exact corners, no fringe.
            DrawBox(rect, radii, color);
            return;
        }

        PathBuilder builder = new PathBuilder();
        ShapeBuilder.BuildRoundedRect(rect, radii, builder);
        FillPath(builder.ToPath(), color);
    }

    /// A box: `rect` filled with `fill` and rounded by `radii`, with a border of `borders` widths
    /// (per side) in `borderColor` drawn over the fill inside its edge.
    ///
    /// Analytic when the host enabled it (SetAnalyticBoxes): one quad whose fill and border come
    /// from one signed distance, so they cannot disagree, a thin border has no halo and small
    /// radii are exact; where neighbouring borders differ, the inner corner is a quarter ellipse.
    /// An axis aligned box snaps to device pixels as FillRect does.
    public void DrawBox(Rectangle rect, CornerRadii radii, Color fill,
        BorderWidths borders = default, Color borderColor = default) =>
        DrawBox(rect, radii, fill, borders, new BorderColors(borderColor));

    /// DrawBox with a colour per side (CSS's border-top-color and the rest): where two sides meet,
    /// the corner splits along the line from its outer corner to its inner one.
    public void DrawBox(Rectangle rect, CornerRadii radii, Color fill, BorderWidths borders,
        BorderColors borderColors)
    {
        if ((rect.Width <= 0.0f) || (rect.Height <= 0.0f))
        {
            return;
        }

        if (!m_analyticBoxes)
        {
            TessellateBox(rect, radii, fill, borders, borderColors);
            return;
        }

        // Radii no larger than the box allows, as BuildRoundedRect clamps them.
        float maxRadius = Min(rect.Width, rect.Height) * 0.5f;
        CornerRadii clamped = new CornerRadii(Min(radii.TopLeft, maxRadius),
            Min(radii.TopRight, maxRadius), Min(radii.BottomRight, maxRadius),
            Min(radii.BottomLeft, maxRadius));

        VGBoxVertex boxVertex = default;
        boxVertex.Fill = ApplyOpacity(fill);
        boxVertex.BorderTop = ApplyOpacity(borderColors.Top);
        boxVertex.BorderRight = ApplyOpacity(borderColors.Right);
        boxVertex.BorderBottom = ApplyOpacity(borderColors.Bottom);
        boxVertex.BorderLeft = ApplyOpacity(borderColors.Left);

        Float2[] corner = new Float2[4];
        Float2[] local = new Float2[4];
        if (m_pixelSnap && TransformIsAxisAligned())
        {
            // Device units, the edges on whole pixels.
            Float2 p0 = TransformPoint(new Float2(rect.X, rect.Y));
            Float2 p1 = TransformPoint(new Float2(rect.X + rect.Width, rect.Y + rect.Height));
            float x0 = Round(Min(p0.X, p1.X));
            float y0 = Round(Min(p0.Y, p1.Y));
            float x1 = Round(Max(p0.X, p1.X));
            float y1 = Round(Max(p0.Y, p1.Y));
            if ((x1 <= x0) || (y1 <= y0))
            {
                return;
            }

            Float2 scale = DeviceScale();
            float r = (scale.X + scale.Y) * 0.5f;
            boxVertex.HalfSize = new Float2((x1 - x0) * 0.5f, (y1 - y0) * 0.5f);
            boxVertex.Radii = new Float4(clamped.TopLeft * r, clamped.TopRight * r,
                clamped.BottomRight * r, clamped.BottomLeft * r);

            // Each border a whole number of device pixels, never thinner than one: a 2 px border
            // on a canvas scaled to 0.48 is one crisp pixel, not a 0.96 px blur. Its inner edge is
            // snapped where it falls (the outer edge plus its width), not its width alone, so what
            // lies against it (a bar's fill, a child at the padding edge), snapped on its own,
            // lands on the same pixel at any fraction of a position.
            float top = Min(p0.Y, p1.Y);
            float bottom = Max(p0.Y, p1.Y);
            float left = Min(p0.X, p1.X);
            float right = Max(p0.X, p1.X);

            static float Inner(float w, float snapped) => (w > 0.0f) ? Max(1.0f, snapped) : 0.0f;

            boxVertex.Borders = new Float4(
                Inner(borders.Top, Round(top + (borders.Top * scale.Y)) - y0),
                Inner(borders.Right, x1 - Round(right - (borders.Right * scale.X))),
                Inner(borders.Bottom, y1 - Round(bottom - (borders.Bottom * scale.Y))),
                Inner(borders.Left, Round(left + (borders.Left * scale.X)) - x0));

            Float2 center = new Float2((x0 + x1) * 0.5f, (y0 + y1) * 0.5f);

            // One device pixel for the antialiasing ramp.
            Float2 h = new Float2(boxVertex.HalfSize.X + 1.0f, boxVertex.HalfSize.Y + 1.0f);
            local[0] = new Float2(-h.X, -h.Y);
            local[1] = new Float2(h.X, -h.Y);
            local[2] = new Float2(h.X, h.Y);
            local[3] = new Float2(-h.X, h.Y);
            for (int i = 0; i < 4; i++)
            {
                corner[i] = new Float2(center.X + local[i].X, center.Y + local[i].Y);
            }

            EmitBox(boxVertex, corner, local);
            return;
        }

        // Box units under the transform: grown by one device pixel's worth for the ramp.
        Float4x4 m = m_currentState.Transform;
        float sx = Length(new Float2(m[0, 0], m[0, 1]));
        float sy = Length(new Float2(m[1, 0], m[1, 1]));
        float margin = 1.0f / Max(Min(sx, sy), 1.0e-4f);
        boxVertex.HalfSize = new Float2(rect.Width * 0.5f, rect.Height * 0.5f);
        boxVertex.Radii = new Float4(clamped.TopLeft, clamped.TopRight, clamped.BottomRight,
            clamped.BottomLeft);
        boxVertex.Borders = new Float4(borders.Top, borders.Right, borders.Bottom, borders.Left);

        Float2 boxCenter = new Float2(rect.X + boxVertex.HalfSize.X,
            rect.Y + boxVertex.HalfSize.Y);
        Float2 half = new Float2(boxVertex.HalfSize.X + margin, boxVertex.HalfSize.Y + margin);
        local[0] = new Float2(-half.X, -half.Y);
        local[1] = new Float2(half.X, -half.Y);
        local[2] = new Float2(half.X, half.Y);
        local[3] = new Float2(-half.X, half.Y);
        for (int i = 0; i < 4; i++)
        {
            corner[i] = TransformPoint(new Float2(boxCenter.X + local[i].X,
                boxCenter.Y + local[i].Y));
        }

        EmitBox(boxVertex, corner, local);
    }

    /// A Gaussian blurred rounded rectangle, which is the UI's box shadow. `rect` and `radii` are
    /// the SHADOW's own box, the caller having already applied the offset and the spread; `blur`
    /// is the CSS blur radius, so sigma is half of it and the shadow fades over three sigma
    /// outside the box.
    ///
    /// An OUTSET shadow paints outside the box and is fully opaque within it, the box's own
    /// background covering the inside; an INSET one paints only inside, fading inward from the
    /// edge. No blur degrades to a hard rounded rect when outset, and to nothing when inset.
    ///
    /// Emitted as FOUR QUADRANT quads in the BoxShadow draw mode: within a single quadrant the
    /// rounded box distance operand `|p - c| - (halfSize - r)` is LINEAR in position, so it
    /// interpolates exactly from the four vertices, carried in sigma units in the texture
    /// coordinate, and the shader has only to finish
    /// `length(max(q, 0)) + min(max(q.x, q.y), 0) - r`. Non uniform radii come free, each
    /// quadrant carrying its own corner radius as r / sigma, negated for inset
    /// (VGVertex.BoxShadow names where each rides). Batches with every other shadow in the same
    /// command.
    public void FillBoxShadow(Rectangle rect, CornerRadii radii, float blur, Color color,
        bool inset = false)
    {
        if ((rect.Width <= 0.0f) || (rect.Height <= 0.0f) || (color.A <= 0.0f))
        {
            return;
        }

        if (blur <= 0.0f)
        {
            if (!inset)
            {
                FillRoundedRect(rect, radii, color);
            }

            return;
        }

        float sigma = blur * 0.5f;
        float extent = inset ? 0.0f : (sigma * 3.0f);
        Float2 half = new Float2(rect.Width * 0.5f, rect.Height * 0.5f);
        Float2 center = new Float2(rect.X + half.X, rect.Y + half.Y);
        Color opColor = ApplyOpacity(color);

        SetDrawMode(VGDrawMode.BoxShadow);
        SetupForSolidDraw();

        // The quadrant signs pick the corner; the outer reach runs three sigma past the box so the
        // tail has room to fade.
        float[] corner = [radii.TopLeft, radii.TopRight, radii.BottomRight, radii.BottomLeft];
        Float2[] signs =
        [
            new Float2(-1.0f, -1.0f), new Float2(1.0f, -1.0f), new Float2(1.0f, 1.0f),
            new Float2(-1.0f, 1.0f),
        ];

        for (int quadrant = 0; quadrant < 4; quadrant++)
        {
            float sx = signs[quadrant].X;
            float sy = signs[quadrant].Y;
            float r = Min(corner[quadrant], Min(half.X, half.Y));
            float signedCornerRadius = (inset ? -r : r) / sigma;
            float reachX = half.X + extent;
            float reachY = half.Y + extent;

            // q at a local offset (ax, ay) is |offset| - (half - r), in sigma units. Only two
            // values per axis appear, at the offsets 0 and the reach.
            float qxNear = (0.0f - (half.X - r)) / sigma;
            float qxFar = (reachX - (half.X - r)) / sigma;
            float qyNear = (0.0f - (half.Y - r)) / sigma;
            float qyFar = (reachY - (half.Y - r)) / sigma;

            Float2 p0 = center;
            Float2 p1 = new Float2(center.X + (sx * reachX), center.Y);
            Float2 p2 = new Float2(center.X + (sx * reachX), center.Y + (sy * reachY));
            Float2 p3 = new Float2(center.X, center.Y + (sy * reachY));
            uint baseIndex = (uint)m_batch.Vertices.Count;
            m_batch.Vertices.Add(VGVertex.BoxShadow(TransformPoint(p0),
                new Float2(qxNear, qyNear), opColor, signedCornerRadius));
            m_batch.Vertices.Add(VGVertex.BoxShadow(TransformPoint(p1),
                new Float2(qxFar, qyNear), opColor, signedCornerRadius));
            m_batch.Vertices.Add(VGVertex.BoxShadow(TransformPoint(p2),
                new Float2(qxFar, qyFar), opColor, signedCornerRadius));
            m_batch.Vertices.Add(VGVertex.BoxShadow(TransformPoint(p3),
                new Float2(qxNear, qyFar), opColor, signedCornerRadius));
            m_batch.Indices.Add(baseIndex + 0);
            m_batch.Indices.Add(baseIndex + 1);
            m_batch.Indices.Add(baseIndex + 2);
            m_batch.Indices.Add(baseIndex + 0);
            m_batch.Indices.Add(baseIndex + 2);
            m_batch.Indices.Add(baseIndex + 3);
        }

        SetDrawMode(VGDrawMode.Default);
    }

    public void FillCircle(Float2 center, float radius, Color color)
    {
        PathBuilder builder = new PathBuilder();
        ShapeBuilder.BuildCircle(center, radius, builder);
        FillPath(builder.ToPath(), color);
    }

    public void FillEllipse(Float2 center, float rx, float ry, Color color)
    {
        PathBuilder builder = new PathBuilder();
        ShapeBuilder.BuildEllipse(center, rx, ry, builder);
        FillPath(builder.ToPath(), color);
    }

    public void FillRegularPolygon(Float2 center, float radius, int sides, Color color)
    {
        PathBuilder builder = new PathBuilder();
        ShapeBuilder.BuildRegularPolygon(center, radius, sides, builder);
        FillPath(builder.ToPath(), color);
    }

    public void FillStar(Float2 center, float outerRadius, float innerRadius, int points,
        Color color)
    {
        PathBuilder builder = new PathBuilder();
        ShapeBuilder.BuildStar(center, outerRadius, innerRadius, points, builder);
        FillPath(builder.ToPath(), color);
    }

    /// Fills a polygon given as points.
    public void FillPolygon(ReadOnlySpan<Float2> points, Color color)
    {
        if (points.Length < 3)
        {
            return;
        }

        PathBuilder builder = new PathBuilder();
        builder.MoveTo(points[0]);
        for (int i = 1; i < points.Length; i++)
        {
            builder.LineTo(points[i]);
        }

        builder.Close();
        FillPath(builder.ToPath(), color);
    }

    // === stroked shapes ===

    public void StrokeRect(Rectangle rect, Color color, float width = 1.0f)
    {
        // Four pixel snapped bars rather than a stroked path. The top and bottom span the full
        // outer width and so OWN the corners, and the sides fill vertically between them: coverage
        // is then exact, with no seam and no corner blended twice.
        if (m_pixelSnap && TransformIsAxisAligned())
        {
            Float2 p0 = TransformPoint(new Float2(rect.X, rect.Y));
            Float2 p1 = TransformPoint(new Float2(rect.X + rect.Width, rect.Y + rect.Height));
            float x0 = Min(p0.X, p1.X);
            float x1 = Max(p0.X, p1.X);
            float y0 = Min(p0.Y, p1.Y);
            float y1 = Max(p0.Y, p1.Y);

            Float2 scale = DeviceScale();
            float thicknessX = width * scale.X;
            float thicknessY = width * scale.Y;

            // At least one device pixel: a sub pixel border must still be visible.
            float barWidth = Max(1.0f, Round(thicknessX));
            float barHeight = Max(1.0f, Round(thicknessY));

            float left = Round(x0 - (thicknessX * 0.5f));
            float right = Round(x1 - (thicknessX * 0.5f));
            float top = Round(y0 - (thicknessY * 0.5f));
            float bottom = Round(y1 - (thicknessY * 0.5f));

            Color opaqueColor = ApplyOpacity(color);
            SetupForSolidDraw();
            EmitDeviceRect(left, top, right + barWidth, top + barHeight, opaqueColor);
            EmitDeviceRect(left, bottom, right + barWidth, bottom + barHeight, opaqueColor);
            EmitDeviceRect(left, top + barHeight, left + barWidth, bottom, opaqueColor);
            EmitDeviceRect(right, top + barHeight, right + barWidth, bottom, opaqueColor);
            return;
        }

        PathBuilder builder = new PathBuilder();
        AppendRect(builder, rect);
        StrokePath(builder.ToPath(), color, new StrokeStyle(width));
    }

    public void StrokeRoundedRect(Rectangle rect, float radius, Color color,
        float width = 1.0f) => StrokeRoundedRect(rect, new CornerRadii(radius), color, width);

    public void StrokeRoundedRect(Rectangle rect, CornerRadii radii, Color color,
        float width = 1.0f)
    {
        if (m_analyticBoxes && (width > 0.0f))
        {
            // A stroke centred on the rect is a border of `width` inside the rect grown by half of
            // it, each rounded corner grown with it.
            float h = width * 0.5f;
            float Grow(float r) => (r > 0.0f) ? (r + h) : 0.0f;

            DrawBox(new Rectangle(rect.X - h, rect.Y - h, rect.Width + width,
                    rect.Height + width),
                new CornerRadii(Grow(radii.TopLeft), Grow(radii.TopRight),
                    Grow(radii.BottomRight), Grow(radii.BottomLeft)),
                default, new BorderWidths(width), new BorderColors(color));
            return;
        }

        // The corners keep the analytic stroke; only the PLACEMENT and the thickness snap, so each
        // straight edge's centreline lands where the pixel snapped bars would. That is the
        // difference between a one pixel border and a two pixel blur.
        if (m_pixelSnap && TransformIsAxisAligned())
        {
            Float2 p0 = TransformPoint(new Float2(rect.X, rect.Y));
            Float2 p1 = TransformPoint(new Float2(rect.X + rect.Width, rect.Y + rect.Height));

            // A flipped transform would put the far corner before the near one, and the snapping
            // below assumes it does not.
            if ((p1.X > p0.X) && (p1.Y > p0.Y))
            {
                Float2 scale = DeviceScale();
                float thicknessX = Max(1.0f, Round(width * scale.X));
                float thicknessY = Max(1.0f, Round(width * scale.Y));

                static float SnapEdge(float center, float thickness) =>
                    Round(center - (thickness * 0.5f)) + (thickness * 0.5f);

                float dx0 = SnapEdge(p0.X, thicknessX);
                float dx1 = SnapEdge(p1.X, thicknessX);
                float dy0 = SnapEdge(p0.Y, thicknessY);
                float dy1 = SnapEdge(p1.Y, thicknessY);

                // Back into local space, because the path is built there and transformed on the
                // way out.
                Rectangle snapped = new Rectangle(
                    rect.X + ((dx0 - p0.X) / scale.X),
                    rect.Y + ((dy0 - p0.Y) / scale.Y),
                    rect.Width + (((dx1 - p1.X) - (dx0 - p0.X)) / scale.X),
                    rect.Height + (((dy1 - p1.Y) - (dy0 - p0.Y)) / scale.Y));

                PathBuilder snappedBuilder = new PathBuilder();
                ShapeBuilder.BuildRoundedRect(snapped, radii, snappedBuilder);
                StrokePath(snappedBuilder.ToPath(), color,
                    new StrokeStyle(thicknessX / scale.X));
                return;
            }
        }

        PathBuilder builder = new PathBuilder();
        ShapeBuilder.BuildRoundedRect(rect, radii, builder);
        StrokePath(builder.ToPath(), color, new StrokeStyle(width));
    }

    public void StrokeCircle(Float2 center, float radius, Color color, float width = 1.0f)
    {
        PathBuilder builder = new PathBuilder();
        ShapeBuilder.BuildCircle(center, radius, builder);
        StrokePath(builder.ToPath(), color, new StrokeStyle(width));
    }

    public void StrokeEllipse(Float2 center, float rx, float ry, Color color, float width = 1.0f)
    {
        PathBuilder builder = new PathBuilder();
        ShapeBuilder.BuildEllipse(center, rx, ry, builder);
        StrokePath(builder.ToPath(), color, new StrokeStyle(width));
    }

    public void DrawLine(Float2 a, Float2 b, Color color, float thickness = 1.0f)
    {
        // A horizontal or vertical line becomes a snapped bar. A diagonal keeps the analytically
        // antialiased stroke, because there is no pixel grid to align it to.
        if (m_pixelSnap && TransformIsAxisAligned())
        {
            Float2 da = TransformPoint(a);
            Float2 db = TransformPoint(b);
            Float2 scale = DeviceScale();

            if (Abs(da.Y - db.Y) < 0.001f)
            {
                float barHeight = Max(1.0f, Round(thickness * scale.Y));
                float y0 = Round(da.Y - (thickness * scale.Y * 0.5f));
                SetupForSolidDraw();
                EmitDeviceRect(Round(Min(da.X, db.X)), y0, Round(Max(da.X, db.X)),
                    y0 + barHeight, ApplyOpacity(color));
                return;
            }

            if (Abs(da.X - db.X) < 0.001f)
            {
                float barWidth = Max(1.0f, Round(thickness * scale.X));
                float x0 = Round(da.X - (thickness * scale.X * 0.5f));
                SetupForSolidDraw();
                EmitDeviceRect(x0, Round(Min(da.Y, db.Y)), x0 + barWidth,
                    Round(Max(da.Y, db.Y)), ApplyOpacity(color));
                return;
            }
        }

        PathBuilder builder = new PathBuilder();
        builder.MoveTo(a.X, a.Y);
        builder.LineTo(b.X, b.Y);
        StrokePath(builder.ToPath(), color, new StrokeStyle(thickness));
    }

    /// A border drawn fully INSIDE the rectangle, rather than centred on its edge.
    public void DrawBorderRect(Rectangle rect, Color color, float thickness = 1.0f) =>
        StrokeRect(Inset(rect, thickness), color, thickness);

    public void DrawBorderRoundedRect(Rectangle rect, float radius, Color color,
        float thickness = 1.0f) =>
        DrawBorderRoundedRect(rect, new CornerRadii(radius), color, thickness);

    public void DrawBorderRoundedRect(Rectangle rect, CornerRadii radii, Color color,
        float thickness = 1.0f)
    {
        float half = thickness * 0.5f;

        // The radii shrink with the inset, so the border stays concentric with the shape rather
        // than bulging at the corners.
        CornerRadii insetRadii = new CornerRadii(Max(0.0f, radii.TopLeft - half),
            Max(0.0f, radii.TopRight - half), Max(0.0f, radii.BottomRight - half),
            Max(0.0f, radii.BottomLeft - half));

        StrokeRoundedRect(Inset(rect, thickness), insetRadii, color, thickness);
    }

    // === images ===

    public void DrawImage(ImageData? texture, Float2 position, Color tint = default)
    {
        if (texture is null)
        {
            return;
        }

        Color actual = (tint == default) ? Color.White : tint;
        Rectangle size = new Rectangle(0, 0, texture.Width, texture.Height);
        DrawImage(texture, new Rectangle(position.X, position.Y, size.Width, size.Height), size,
            actual);
    }

    public void DrawImage(ImageData? texture, Rectangle destRect)
    {
        if (texture is null)
        {
            return;
        }

        DrawImage(texture, destRect, new Rectangle(0, 0, texture.Width, texture.Height),
            Color.White);
    }

    public void DrawImage(ImageData? texture, Rectangle destRect, Rectangle srcRect, Color tint)
    {
        if (texture is null)
        {
            return;
        }

        SetupForTextureDraw(GetOrAddTexture(texture));
        int startVertex = m_batch.Vertices.Count;
        EmitTexturedQuad(destRect, srcRect, texture.Width, texture.Height, ApplyOpacity(tint));
        TransformVertices(startVertex);
    }

    /// DrawImage for a texture that already holds PREMULTIPLIED colour in the canvas's blend
    /// space, as a layer's target does (a picture drawn once into a GPU texture and registered
    /// with the renderer under `texture`): sampled as a layer's composite is, scaled by `opacity`,
    /// never premultiplied again. The plain DrawImage takes straight alpha and would darken such a
    /// texture's edges.
    public void DrawImagePremultiplied(ImageData? texture, Rectangle destRect, Rectangle srcRect,
        float opacity = 1.0f) =>
        DrawImagePremultiplied(texture, destRect, srcRect, new Color(1.0f, 1.0f, 1.0f, opacity));

    /// The same, its colour scaled by `tint` (its alpha the opacity): a picture baked white (an
    /// icon in an atlas) takes the tint's colour, one baked in colour stays as drawn under white.
    /// Pictures drawn one after another from one texture, under one clip and blend, are one
    /// command (an atlas's icons in a tool bar, a skin's nine pieces).
    public void DrawImagePremultiplied(ImageData? texture, Rectangle destRect, Rectangle srcRect,
        Color tint)
    {
        if ((texture is null) || (destRect.Width <= 0.0f) || (destRect.Height <= 0.0f))
        {
            return;
        }

        // A picture drawn at its own size (an icon baked at the size it is shown) lands on the
        // pixel grid: at a fractional offset the sampler would blend each texel with its
        // neighbour and soften what was baked crisp.
        if (m_pixelSnap && TransformIsAxisAligned())
        {
            Float4x4 m = m_currentState.Transform;
            float sx = m[0, 0];
            float sy = m[1, 1];
            if ((Abs(sx) > 1e-4f) && (Abs(sy) > 1e-4f)
                && (Abs((destRect.Width * Abs(sx)) - srcRect.Width) < 1.0f)
                && (Abs((destRect.Height * Abs(sy)) - srcRect.Height) < 1.0f))
            {
                Float2 origin = TransformPoint(new Float2(destRect.X, destRect.Y));
                destRect = new Rectangle(destRect.X + ((Round(origin.X) - origin.X) / sx),
                    destRect.Y + ((Round(origin.Y) - origin.Y) / sy), srcRect.Width / Abs(sx),
                    srcRect.Height / Abs(sy));
            }
        }

        FlushCurrentCommand();
        int start = m_batch.Indices.Count;
        int startVertex = m_batch.Vertices.Count;
        EmitTexturedQuad(destRect, srcRect, texture.Width, texture.Height, ApplyOpacity(tint));
        TransformVertices(startVertex);

        VGCommand command = CurrentCommand(start, m_batch.Indices.Count - start);
        command.TextureIndex = GetOrAddTexture(texture);

        // CompositeLayer -1: the texture, not a layer's target.
        command.DrawMode = VGDrawMode.Layer;
        command.GradientSpread = VGGradientSpread.Pad;
        m_commandStartIndex = m_batch.Indices.Count;

        // Joined to the command before it when that one is the same texture's picture, right
        // before it, under the same state: the indices run on, so one draw covers both.
        if (m_batch.Commands.Count > 0)
        {
            Span<VGCommand> commands = CollectionsMarshal.AsSpan(m_batch.Commands);
            ref VGCommand last = ref commands[^1];
            if (((last.StartIndex + last.IndexCount) == start)
                && (last.DrawMode == VGDrawMode.Layer) && (last.CompositeLayer < 0)
                && !last.Backdrop && (last.TextureIndex == command.TextureIndex)
                && (last.ClipMode == command.ClipMode) && SameRect(last.ClipRect, command.ClipRect)
                && (last.Scissored == command.Scissored)
                && (last.StencilRef == command.StencilRef)
                && (last.BlendMode == command.BlendMode) && (last.Layer == command.Layer))
            {
                last.IndexCount += command.IndexCount;
                return;
            }
        }

        m_batch.Commands.Add(command);
    }

    /// DrawImage clipped to a rounded rectangle: `srcRect` of the texture maps onto `destRect`,
    /// and only the part inside `destRect` rounded by `radii` is drawn, with an anti-aliased edge
    /// (a picture with rounded corners, such as a card's thumbnail).
    public void DrawImageRounded(ImageData? texture, Rectangle destRect, Rectangle srcRect,
        CornerRadii radii, Color tint = default)
    {
        if ((texture is null) || (destRect.Width <= 0.0f) || (destRect.Height <= 0.0f))
        {
            return;
        }

        Color actual = (tint == default) ? Color.White : tint;
        if (radii.IsZero)
        {
            DrawImage(texture, destRect, srcRect, actual);
            return;
        }

        PathBuilder builder = new PathBuilder();
        ShapeBuilder.BuildRoundedRect(destRect, radii, builder);
        FillConvexPathWithImage(builder.ToPath(), texture, destRect, srcRect, actual);
    }

    /// The same, with the destination snapped to the device pixel grid.
    ///
    /// A baked bitmap drawn at a fractional origin smears under bilinear sampling and reads
    /// differently for every instance of it. Snapping makes every instance sample the same texels.
    public void DrawImageSnapped(ImageData? texture, Rectangle destRect, Rectangle srcRect,
        Color tint = default)
    {
        if (texture is null)
        {
            return;
        }

        Color actual = (tint == default) ? Color.White : tint;
        if (!(m_pixelSnap && TransformIsAxisAligned()))
        {
            DrawImage(texture, destRect, srcRect, actual);
            return;
        }

        Float2 p0 = TransformPoint(new Float2(destRect.X, destRect.Y));
        Float2 p1 = TransformPoint(new Float2(destRect.X + destRect.Width,
            destRect.Y + destRect.Height));
        float x0 = Round(Min(p0.X, p1.X));
        float y0 = Round(Min(p0.Y, p1.Y));
        float x1 = Round(Max(p0.X, p1.X));
        float y1 = Round(Max(p0.Y, p1.Y));

        SetupForTextureDraw(GetOrAddTexture(texture));

        // Already in DEVICE space, so these are not transformed on the way out.
        EmitTexturedQuad(new Rectangle(x0, y0, x1 - x0, y1 - y0), srcRect, texture.Width,
            texture.Height, ApplyOpacity(actual));
    }

    /// A nine slice: the corners keep their size, the edges stretch along one axis, and the middle
    /// stretches along both.
    public void DrawNineSlice(ImageData? texture, Rectangle destRect, Rectangle srcRect,
        NineSlice slices, Color tint)
    {
        if (texture is null)
        {
            return;
        }

        SetupForTextureDraw(GetOrAddTexture(texture));
        int startVertex = m_batch.Vertices.Count;
        Color opaqueTint = ApplyOpacity(tint);

        float[] sx = [srcRect.X, srcRect.X + slices.Left,
            srcRect.X + srcRect.Width - slices.Right];
        float[] sy = [srcRect.Y, srcRect.Y + slices.Top,
            srcRect.Y + srcRect.Height - slices.Bottom];
        float[] dx = [destRect.X, destRect.X + slices.Left,
            destRect.X + destRect.Width - slices.Right];
        float[] dy = [destRect.Y, destRect.Y + slices.Top,
            destRect.Y + destRect.Height - slices.Bottom];

        // The outer columns and rows keep their own size; the middle takes whatever is left, which
        // is what makes the panel scale without distorting its border.
        float[] widths = [slices.Left, dx[2] - dx[1], slices.Right];
        float[] heights = [slices.Top, dy[2] - dy[1], slices.Bottom];
        float[] sourceWidths = [slices.Left, sx[2] - sx[1], slices.Right];
        float[] sourceHeights = [slices.Top, sy[2] - sy[1], slices.Bottom];

        for (int row = 0; row < 3; row++)
        {
            for (int column = 0; column < 3; column++)
            {
                EmitTexturedQuad(
                    new Rectangle(dx[column], dy[row], widths[column], heights[row]),
                    new Rectangle(sx[column], sy[row], sourceWidths[column],
                        sourceHeights[row]),
                    texture.Width, texture.Height, opaqueTint);
            }
        }

        TransformVertices(startVertex);
    }

    // === text ===

    /// Draws text at a BASELINE position from a pre rendered atlas.
    public void DrawText(ReadOnlySpan<char> text, IFontAtlas? atlas, ImageData? atlasTexture,
        Float2 position, Color color)
    {
        if (text.IsEmpty || (atlas is null) || (atlasTexture is null))
        {
            return;
        }

        int textureIndex = GetOrAddTexture(atlasTexture);
        bool isDistanceField = BeginDistanceFieldIfNeeded(atlas);
        SetupForTextureDraw(textureIndex);

        int startVertex = m_batch.Vertices.Count;

        // The span cannot be captured by a lambda, so the walk is handed the string it needs.
        string owned = text.ToString();
        EmitGlyphPasses(atlas, ApplyOpacity(color), emit =>
        {
            float cursorX = position.X;
            int index = 0;
            while (index < owned.Length)
            {
                // Unshaped: each codepoint draws its atlas's glyph for it (none: nothing, no
                // advance).
                int glyph = atlas.GlyphFor((int)DecodeCodepoint(owned, ref index));
                if ((glyph >= 0)
                    && atlas.GetGlyphQuad(glyph, ref cursorX, position.Y, out GlyphQuad quad))
                {
                    emit(quad);
                }
            }
        });

        TransformVertices(startVertex);
        EndDistanceField(isDistanceField);
    }

    /// Horizontally aligned within bounds, vertically centred.
    public void DrawText(ReadOnlySpan<char> text, IFont? font, IFontAtlas? atlas,
        ImageData? atlasTexture, Rectangle bounds, TextAlignment align, Color color)
    {
        if (text.IsEmpty || (font is null))
        {
            return;
        }

        FontMetrics metrics = font.Metrics;
        float offsetY = bounds.Y + ((bounds.Height - metrics.LineHeight) * 0.5f) + metrics.Ascent;
        DrawText(text, atlas, atlasTexture,
            new Float2(HorizontalOffset(bounds, font.MeasureString(text), align), offsetY),
            color);
    }

    /// Aligned on both axes.
    public void DrawText(ReadOnlySpan<char> text, IFont? font, IFontAtlas? atlas,
        ImageData? atlasTexture, Rectangle bounds, TextAlignment horizontal,
        VerticalAlignment vertical, Color color)
    {
        if (text.IsEmpty || (font is null))
        {
            return;
        }

        FontMetrics metrics = font.Metrics;
        float offsetY = VerticalBaseline(bounds, metrics, vertical);

        DrawText(text, atlas, atlasTexture,
            new Float2(HorizontalOffset(bounds, font.MeasureString(text), horizontal), offsetY),
            color);
    }

    /// Through a cached font, which needs a font service to resolve its atlas texture. Shaped by
    /// the font's shaper when it has one (ligatures, joined forms), at a baseline position.
    public void DrawText(ReadOnlySpan<char> text, CachedFont? font, Float2 position, Color color)
    {
        if ((font is null) || (m_fontService is null))
        {
            return;
        }

        ShapedTextEntry? shaped = ShapedText(text, font);
        if (shaped is not null)
        {
            DrawPositionedGlyphs(CollectionsMarshal.AsSpan(shaped.Glyphs), font, position.X,
                position.Y, color);
            return;
        }

        ImageData? atlasTexture = m_fontService.GetAtlasTexture(font);
        if (atlasTexture is null)
        {
            return;
        }

        DrawText(text, font.Atlas, atlasTexture, position, color);
    }

    public void DrawText(ReadOnlySpan<char> text, CachedFont? font, Rectangle bounds,
        TextAlignment horizontal, VerticalAlignment vertical, Color color)
    {
        if ((font is null) || (m_fontService is null))
        {
            return;
        }

        ImageData? atlasTexture = m_fontService.GetAtlasTexture(font);
        if (atlasTexture is null)
        {
            return;
        }

        ShapedTextEntry? shaped = ShapedText(text, font);
        if (shaped is not null)
        {
            // Shaped: aligned by the shaped width, as the unshaped path aligns by the measured
            // one.
            float y = VerticalBaseline(bounds, font.Font.Metrics, vertical);
            DrawPositionedGlyphs(CollectionsMarshal.AsSpan(shaped.Glyphs), font,
                HorizontalOffset(bounds, shaped.Width, horizontal), y, color);
            return;
        }

        DrawText(text, font.Font, font.Atlas, atlasTexture, bounds, horizontal, vertical, color);
    }

    /// The default font at a size, which needs a font service.
    public void DrawText(ReadOnlySpan<char> text, float fontSize, Float2 position, Color color)
    {
        if (text.IsEmpty || (m_fontService is null))
        {
            return;
        }

        CachedFont? font = m_fontService.GetFont(fontSize);
        if (font is null)
        {
            return;
        }

        DrawText(text, font, position, color);
    }

    /// Draws already shaped glyphs at an offset.
    ///
    /// The path every real control takes, since anything wrapped or edited is shaped first. It
    /// repeats the distance field handling rather than routing through DrawText, because its
    /// glyphs are placed rather than advanced.
    public void DrawPositionedGlyphs(ReadOnlySpan<GlyphPosition> positions, CachedFont? font,
        float offsetX, float offsetY, Color color)
    {
        if (positions.IsEmpty || (font is null) || (m_fontService is null))
        {
            return;
        }

        ImageData? atlasTexture = m_fontService.GetAtlasTexture(font);
        if ((atlasTexture is null) || (font.Atlas is null))
        {
            return;
        }

        int textureIndex = GetOrAddTexture(atlasTexture);
        bool isDistanceField = BeginDistanceFieldIfNeeded(font.Atlas);
        SetupForTextureDraw(textureIndex);

        int startVertex = m_batch.Vertices.Count;

        // Copied for the same reason DrawText copies its text: a span cannot be captured.
        GlyphPosition[] owned = positions.ToArray();
        IFontAtlas atlas = font.Atlas;
        EmitGlyphPasses(atlas, ApplyOpacity(color), emit =>
        {
            foreach (GlyphPosition position in owned)
            {
                if (atlas.GetGlyphQuadAt(position.GlyphId,
                    offsetX + position.X + position.XOffset,
                    offsetY + position.Y + position.YOffset, out GlyphQuad quad))
                {
                    emit(quad);
                }
            }
        });

        TransformVertices(startVertex);
        EndDistanceField(isDistanceField);
    }

    /// Word wrapped, with the position being the TOP LEFT of the block rather than a baseline.
    public void DrawTextWrapped(ReadOnlySpan<char> text, CachedFont? font, Float2 position,
        float maxWidth, Color color, TextAlignment horizontal = TextAlignment.Left)
    {
        if (text.IsEmpty || (font is null) || (font.Shaper is null) || (m_fontService is null))
        {
            return;
        }

        ImageData? atlasTexture = m_fontService.GetAtlasTexture(font);
        if (atlasTexture is null)
        {
            return;
        }

        List<GlyphPosition> positions = [];
        if (font.Shaper.ShapeTextWrapped(font.Font, text, maxWidth, positions).IsError)
        {
            return;
        }

        if (horizontal != TextAlignment.Left)
        {
            ApplyLineAlignment(positions, maxWidth, horizontal);
        }

        DrawPositionedGlyphs(CollectionsMarshal.AsSpan(positions), font, position.X,
            position.Y + font.Font.Metrics.Ascent, color);
    }

    public void DrawTextWrapped(ReadOnlySpan<char> text, CachedFont? font, Rectangle bounds,
        Color color, TextAlignment horizontal = TextAlignment.Left) =>
        DrawTextWrapped(text, font, new Float2(bounds.X, bounds.Y), bounds.Width, color,
            horizontal);

    /// The height wrapped text would occupy, without drawing it. Zero when there is no shaper to
    /// ask.
    // Three measurements that read nothing of the context's own state, which CA1822 would make
    // static. They are the context's surface in the Beef and in every caller: a control measures
    // through the canvas it draws through, and nothing else is in scope there.
#pragma warning disable CA1822 // Mark members as static
    public float MeasureTextWrapped(ReadOnlySpan<char> text, CachedFont? font, float maxWidth)
    {
        if (text.IsEmpty || (font is null) || (font.Shaper is null))
        {
            return 0.0f;
        }

        List<GlyphPosition> positions = [];
        Result<float, FontLoadResult> wrapped =
            font.Shaper.ShapeTextWrapped(font.Font, text, maxWidth, positions);

        return wrapped.TryGetValue(out float totalHeight) ? totalHeight : 0.0f;
    }

    public Float2 MeasureText(ReadOnlySpan<char> text, IFont? font)
    {
        if (font is null)
        {
            return Float2.Zero;
        }

        return new Float2(font.MeasureString(text), font.Metrics.LineHeight);
    }

    public float MeasureTextWidth(ReadOnlySpan<char> text, IFont? font) =>
        (font is not null) ? font.MeasureString(text) : 0.0f;
#pragma warning restore CA1822 // Mark members as static

    private static float HorizontalOffset(Rectangle bounds, float textWidth,
        TextAlignment align) => align switch
    {
        TextAlignment.Left => bounds.X,
        TextAlignment.Center => bounds.X + ((bounds.Width - textWidth) * 0.5f),
        TextAlignment.Right => bounds.X + bounds.Width - textWidth,
        _ => throw new ArgumentOutOfRangeException(nameof(align)),
    };

    /// The baseline a vertical alignment puts the text on. Baseline: the caller has already worked
    /// it out, so it is taken as given.
    private static float VerticalBaseline(Rectangle bounds, FontMetrics metrics,
        VerticalAlignment vertical) => vertical switch
    {
        VerticalAlignment.Top => bounds.Y + metrics.Ascent,
        VerticalAlignment.Middle =>
            bounds.Y + ((bounds.Height - metrics.LineHeight) * 0.5f) + metrics.Ascent,
        VerticalAlignment.Bottom => bounds.Y + bounds.Height + metrics.Descent,
        VerticalAlignment.Baseline => bounds.Y,
        _ => throw new ArgumentOutOfRangeException(nameof(vertical)),
    };

    /// Shifts each LINE of shaped glyphs for its alignment.
    ///
    /// Lines are found by a change in the vertical position, which is what the shaper varies
    /// between them.
    private static void ApplyLineAlignment(List<GlyphPosition> positions, float maxWidth,
        TextAlignment align)
    {
        if (positions.Count == 0)
        {
            return;
        }

        Span<GlyphPosition> glyphs = CollectionsMarshal.AsSpan(positions);
        int lineStart = 0;
        float lineY = glyphs[0].Y;

        for (int i = 0; i <= glyphs.Length; i++)
        {
            bool newLine = (i == glyphs.Length) || (glyphs[i].Y != lineY);
            if (!newLine)
            {
                continue;
            }

            if (lineStart < i)
            {
                GlyphPosition last = glyphs[i - 1];
                float lineWidth = last.X + last.Advance;

                float offset = 0.0f;
                if (align == TextAlignment.Center)
                {
                    offset = (maxWidth - lineWidth) * 0.5f;
                }
                else if (align == TextAlignment.Right)
                {
                    offset = maxWidth - lineWidth;
                }

                if (offset != 0.0f)
                {
                    for (int j = lineStart; j < i; j++)
                    {
                        glyphs[j].X += offset;
                    }
                }
            }

            if (i < glyphs.Length)
            {
                lineStart = i;
                lineY = glyphs[i].Y;
            }
        }
    }

    /// Whether a fill's contours are beyond what the direct tessellator gets right.
    ///
    /// Several contours mean holes or disjoint pieces, which ear clipping cannot resolve under
    /// either rule; a single NON convex contour may self intersect, which it also gets wrong.
    private static bool NeedsStencilFill(List<FlattenedSubPath> subPaths)
    {
        int contours = 0;
        FlattenedSubPath? single = null;

        foreach (FlattenedSubPath subPath in subPaths)
        {
            if (subPath.Points.Count < 3)
            {
                continue;
            }

            contours++;
            single = subPath;
        }

        if (contours == 0)
        {
            return false;
        }

        if (contours > 1)
        {
            return true;
        }

        return !IsConvexSimpleLoop(single!.Points);
    }

    /// Convex AND simple: every turn the same way, and the total turning exactly one revolution.
    ///
    /// The revolution check is what the sign test alone misses. A pentagram's turns all go the same
    /// way but total TWO revolutions, and its core must fill under the non zero rule and not under
    /// even odd. Only the stencil gets both right.
    private static bool IsConvexSimpleLoop(List<Float2> points)
    {
        int n = points.Count;

        // An explicitly closed polyline repeats its first point, which would register as a zero
        // length edge.
        if ((n >= 2) && (points[0].X == points[n - 1].X) && (points[0].Y == points[n - 1].Y))
        {
            n--;
        }

        // Nothing the stencil would improve.
        if (n < 3)
        {
            return true;
        }

        float turnSign = 0.0f;
        float totalTurn = 0.0f;

        for (int i = 0; i < n; i++)
        {
            Float2 a = points[i];
            Float2 b = points[(i + 1) % n];
            Float2 c = points[(i + 2) % n];
            Float2 ab = new Float2(b.X - a.X, b.Y - a.Y);
            Float2 bc = new Float2(c.X - b.X, c.Y - b.Y);

            float cross = (ab.X * bc.Y) - (ab.Y * bc.X);
            float dot = (ab.X * bc.X) + (ab.Y * bc.Y);

            // A collinear corner turns neither way and says nothing about convexity.
            if (Abs(cross) > 1.0e-6f)
            {
                float sign = (cross > 0.0f) ? 1.0f : -1.0f;
                if (turnSign == 0.0f)
                {
                    turnSign = sign;
                }
                else if (sign != turnSign)
                {
                    return false;
                }
            }

            totalTurn += Atan2(cross, dot);
        }

        return Abs(Abs(totalTurn) - TwoPi) < 0.1f;
    }

    /// Whether the batch can take another layer; the first time it cannot is logged, since past it
    /// a layer silently loses its blend, blur and filters.
    private bool HasLayerRoom()
    {
        if (m_batch.Layers.Count < MaxLayers)
        {
            return true;
        }

        if (!m_layerCapLogged)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"VG: layers full ({MaxLayers} per batch), drawing past them without their effects");
            m_layerCapLogged = true;
        }

        return false;
    }

    private void PushClipPathAsScissor(List<FlattenedSubPath> subPaths)
    {
        Float2 min = new Float2(FloatMax, FloatMax);
        Float2 max = new Float2(-FloatMax, -FloatMax);

        foreach (FlattenedSubPath subPath in subPaths)
        {
            foreach (Float2 point in subPath.Points)
            {
                Float2 device = TransformPoint(point);
                min.X = Min(min.X, device.X);
                min.Y = Min(min.Y, device.Y);
                max.X = Max(max.X, device.X);
                max.Y = Max(max.Y, device.Y);
            }
        }

        FlushCurrentCommand();

        // Saved, so the pop restores the clip around this one rather than dropping it.
        m_clipPathScissors.Add(new ClipRectSave(m_currentState.ClipRect,
            m_currentState.Scissored));

        // An empty path clips everything away.
        Rectangle deviceRect = ((max.X > min.X) && (max.Y > min.Y))
            ? new Rectangle(min.X, min.Y, max.X - min.X, max.Y - min.Y)
            : default;
        m_currentState.ClipRect = m_currentState.Scissored
            ? Rectangle.Intersect(m_currentState.ClipRect, deviceRect)
            : deviceRect;
        m_currentState.Scissored = true;
        RefreshClipMode();
    }

    /// Writes one path clip into the stencil mask and returns its device bounds.
    ///
    /// The outermost: its winding over the clear mask, then ClipApply over its bounds. A nested
    /// one: its winding only where the mask is already set (a clipped write), then ClipApply over
    /// the OUTER clip's bounds, which keeps the mask where the new winding is and zeroes it
    /// elsewhere: the intersection, with the pipelines fills already use.
    private Rectangle EmitClipLevel(ClipPathLevel level, bool nested, Rectangle outer)
    {
        VGState saved = m_currentState;
        m_currentState.Transform = level.Transform;

        // The clip's own geometry is never scissored.
        m_currentState.Scissored = false;
        m_currentState.ClipMode = nested ? VGClipMode.Stencil : VGClipMode.None;
        Rectangle bounds = EmitWindingFans(level.SubPaths, FillRule.NonZero);
        m_currentState.ClipMode = VGClipMode.None;
        Rectangle apply = nested ? outer : bounds;
        if (HasClip(apply))
        {
            EmitDeviceQuad(apply, VGFillPhase.ClipApply);
        }

        m_currentState.Transform = saved.Transform;
        m_currentState.ClipRect = saved.ClipRect;
        m_currentState.Scissored = saved.Scissored;
        m_currentState.ClipMode = saved.ClipMode;
        return nested ? Rectangle.Intersect(bounds, outer) : bounds;
    }

    /// Zeroes the clip mask, and any stray winding, over a device rectangle.
    private void ClearClipMask(Rectangle rect)
    {
        if (!HasClip(rect))
        {
            return;
        }

        bool savedScissored = m_currentState.Scissored;
        VGClipMode savedMode = m_currentState.ClipMode;
        m_currentState.Scissored = false;
        m_currentState.ClipMode = VGClipMode.None;
        EmitDeviceQuad(rect, VGFillPhase.ClipClear);
        m_currentState.Scissored = savedScissored;
        m_currentState.ClipMode = savedMode;
    }

    /// Whether a layer is still being drawn, on the stack.
    private bool IsOpenLayer(int index)
    {
        foreach (LayerSave save in m_layerStack)
        {
            if (save.Layer == index)
            {
                return true;
            }
        }

        return false;
    }

    /// A layer's composite in the current target: a device quad over its bounds, `alpha` its
    /// opacity, sampling its target (the renderer maps positions to texels). `clipped`: the current
    /// clips apply, as a pushed layer's do; else none, since drawing moved aside keeps its own.
    /// `shadow`: its drop shadow's, the quad moved by `offset`.
    private void EmitComposite(int index, float alpha, VGBlendMode blendMode, bool clipped,
        Float2 offset = default, bool shadow = false)
    {
        VGLayer layer = m_batch.Layers[index];
        Rectangle bounds = new Rectangle(layer.Bounds.X + offset.X, layer.Bounds.Y + offset.Y,
            layer.Bounds.Width, layer.Bounds.Height);
        Color tint = new Color(1.0f, 1.0f, 1.0f, alpha);
        int start = m_batch.Indices.Count;
        uint vertexBase = (uint)m_batch.Vertices.Count;
        float x0 = bounds.X;
        float y0 = bounds.Y;
        float x1 = bounds.X + bounds.Width;
        float y1 = bounds.Y + bounds.Height;

        Float2[] corners =
        [
            new Float2(x0, y0), new Float2(x1, y0), new Float2(x1, y1), new Float2(x0, y1),
        ];

        Float2[] uvs =
        [
            new Float2(0.0f, 0.0f), new Float2(1.0f, 0.0f), new Float2(1.0f, 1.0f),
            new Float2(0.0f, 1.0f),
        ];

        for (int i = 0; i < 4; i++)
        {
            m_batch.Vertices.Add(new VGVertex(corners[i], uvs[i], tint));
        }

        foreach (uint i in (uint[])[0, 1, 2, 0, 2, 3])
        {
            m_batch.Indices.Add(vertexBase + i);
        }

        VGCommand command = CurrentCommand(start, 6);
        if (!clipped)
        {
            command.ClipRect = default;
            command.ClipMode = VGClipMode.None;
            command.Scissored = false;
            command.StencilRef = 0;
        }

        command.BlendMode = blendMode;
        command.DrawMode = VGDrawMode.Layer;
        command.GradientSpread = VGGradientSpread.Pad;
        command.CompositeLayer = index;
        command.Shadow = shadow;
        m_batch.Commands.Add(command);
        m_commandStartIndex = m_batch.Indices.Count;
    }

    /// The device bounds of what a layer drew (its commands from `firstCommand` on that draw into
    /// it, a nested layer's composite among them), on whole pixels with a pixel of margin for the
    /// edges' antialiasing; empty when it drew nothing.
    private Rectangle LayerContentBounds(int layer, int firstCommand)
    {
        Float2 min = new Float2(FloatMax, FloatMax);
        Float2 max = new Float2(-FloatMax, -FloatMax);
        for (int c = firstCommand; c < m_batch.Commands.Count; c++)
        {
            VGCommand command = m_batch.Commands[c];

            // Only what draws colour counts: winding fans and masks do not.
            if ((command.Layer != layer) || (command.FillPhase == VGFillPhase.StencilWrite)
                || (command.FillPhase == VGFillPhase.ClipApply)
                || (command.FillPhase == VGFillPhase.ClipClear))
            {
                continue;
            }

            for (int i = 0; i < command.IndexCount; i++)
            {
                int at = command.StartIndex + i;
                Float2 p = (command.DrawMode == VGDrawMode.Box)
                    ? m_batch.BoxVertices[at].Position
                    : m_batch.Vertices[(int)m_batch.Indices[at]].Position;
                min = new Float2(Min(min.X, p.X), Min(min.Y, p.Y));
                max = new Float2(Max(max.X, p.X), Max(max.Y, p.Y));
            }
        }

        if ((max.X < min.X) || (max.Y < min.Y))
        {
            return default;
        }

        float bx0 = Floor(min.X) - 1.0f;
        float by0 = Floor(min.Y) - 1.0f;
        float bx1 = Ceil(max.X) + 1.0f;
        float by1 = Ceil(max.Y) + 1.0f;
        return new Rectangle(bx0, by0, bx1 - bx0, by1 - by0);
    }

    /// One analytic box: two triangles over its quad, appended to the batch's box vertices and to
    /// the open Box command when it shares the state, so boxes batch with boxes.
    private void EmitBox(VGBoxVertex boxVertex, ReadOnlySpan<Float2> corner,
        ReadOnlySpan<Float2> local)
    {
        // Any indexed geometry closes first: draw order is kept.
        FlushCurrentCommand();
        int start = m_batch.BoxVertices.Count;
        foreach (int i in (int[])[0, 1, 2, 0, 2, 3])
        {
            boxVertex.Position = corner[i];
            boxVertex.Local = local[i];
            m_batch.BoxVertices.Add(boxVertex);
        }

        VGCommand command = CurrentCommand(start, 6);
        command.DrawMode = VGDrawMode.Box;
        if (m_batch.Commands.Count > 0)
        {
            Span<VGCommand> commands = CollectionsMarshal.AsSpan(m_batch.Commands);
            ref VGCommand last = ref commands[^1];
            if ((last.DrawMode == VGDrawMode.Box)
                && ((last.StartIndex + last.IndexCount) == start)
                && (last.BlendMode == command.BlendMode) && (last.ClipMode == command.ClipMode)
                && (last.Scissored == command.Scissored)
                && SameRect(last.ClipRect, command.ClipRect)
                && (last.StencilRef == command.StencilRef) && (last.Layer == command.Layer))
            {
                last.IndexCount += 6;
                return;
            }
        }

        m_batch.Commands.Add(command);
    }

    /// DrawBox without the box shader: the fill as FillRoundedRect, and the border as the ring
    /// between the box and its inset (even odd), each inner corner rounded by what is left of its
    /// radius past the wider neighbouring border.
    private void TessellateBox(Rectangle rect, CornerRadii radii, Color fill,
        BorderWidths borders, BorderColors colors)
    {
        if (fill.A > 0.0f)
        {
            FillRoundedRect(rect, radii, fill);
        }

        if (borders.IsZero || colors.IsTransparent)
        {
            return;
        }

        Rectangle inner = new Rectangle(rect.X + borders.Left, rect.Y + borders.Top,
            rect.Width - borders.Left - borders.Right,
            rect.Height - borders.Top - borders.Bottom);
        PathBuilder ring = new PathBuilder();
        ShapeBuilder.BuildRoundedRect(rect, radii, ring);
        if ((inner.Width > 0.0f) && (inner.Height > 0.0f))
        {
            CornerRadii innerRadii = new CornerRadii(
                Max(0.0f, radii.TopLeft - Max(borders.Top, borders.Left)),
                Max(0.0f, radii.TopRight - Max(borders.Top, borders.Right)),
                Max(0.0f, radii.BottomRight - Max(borders.Bottom, borders.Right)),
                Max(0.0f, radii.BottomLeft - Max(borders.Bottom, borders.Left)));
            ShapeBuilder.BuildRoundedRect(inner, innerRadii, ring);
        }

        Path path = ring.ToPath();
        if (colors.IsUniform)
        {
            FillPath(path, colors.Top, FillRule.EvenOdd);
            return;
        }

        // A colour per side: the ring clipped to each side's wedge, the region between the box's
        // edge and the inner box's on that side, its corners split along the line from the outer
        // corner to the inner one.
        Float2 o0 = new Float2(rect.X, rect.Y);
        Float2 o1 = new Float2(rect.X + rect.Width, rect.Y);
        Float2 o2 = new Float2(rect.X + rect.Width, rect.Y + rect.Height);
        Float2 o3 = new Float2(rect.X, rect.Y + rect.Height);
        Float2 i0 = new Float2(rect.X + borders.Left, rect.Y + borders.Top);
        Float2 i1 = new Float2(rect.X + rect.Width - borders.Right, rect.Y + borders.Top);
        Float2 i2 = new Float2(rect.X + rect.Width - borders.Right,
            rect.Y + rect.Height - borders.Bottom);
        Float2 i3 = new Float2(rect.X + borders.Left, rect.Y + rect.Height - borders.Bottom);

        void Side(Float2 a, Float2 b, Float2 c, Float2 d, Color color)
        {
            if (color.A <= 0.0f)
            {
                return;
            }

            PathBuilder builder = new PathBuilder();
            builder.MoveTo(a.X, a.Y);
            builder.LineTo(b.X, b.Y);
            builder.LineTo(c.X, c.Y);
            builder.LineTo(d.X, d.Y);
            builder.Close();
            PushClipPath(builder.ToPath());
            FillPath(path, color, FillRule.EvenOdd);
            PopClipPath();
        }

        Side(o0, o1, i1, i0, colors.Top);
        Side(o1, o2, i2, i1, colors.Right);
        Side(o2, o3, i3, i2, colors.Bottom);
        Side(o3, o0, i0, i3, colors.Left);
    }

    /// The glyphs of `text` shaped by `font`'s shaper on one line from 0 (the baseline at y 0),
    /// cached; null when the font has no shaper, to draw it unshaped. BORROWED: valid until the
    /// next call.
    private ShapedTextEntry? ShapedText(ReadOnlySpan<char> text, CachedFont? font)
    {
        if ((font is null) || (font.Shaper is null) || (font.Font is null) || text.IsEmpty)
        {
            return null;
        }

        ulong key = HashBytes(MemoryMarshal.AsBytes(text))
            ^ HashInteger((ulong)System.Runtime.CompilerServices.RuntimeHelpers
                .GetHashCode(font));

        if (m_shapedText.TryGetValue(key, out ShapedTextEntry? found)
            && ReferenceEquals(found.Cached, font) && ReferenceEquals(found.Font, font.Font)
            && ReferenceEquals(found.Atlas, font.Atlas) && text.SequenceEqual(found.Text))
        {
            return found;
        }

        if (m_shapedText.Count >= ShapedTextLimit)
        {
            m_shapedText.Clear();
        }

        ShapedTextEntry entry = new ShapedTextEntry
        {
            Text = text.ToString(),
            Cached = font,
            Font = font.Font,
            Atlas = font.Atlas,
        };

        Result<float, FontLoadResult> shaped =
            font.Shaper.ShapeText(font.Font, text, 0, 0, entry.Glyphs);
        if (!shaped.TryGetValue(out float width))
        {
            return null;
        }

        entry.Width = width;
        m_shapeCount++;
        m_shapedText[key] = entry;
        return entry;
    }

    /// Switches to the distance field pipeline when the atlas is one, and publishes the parameters
    /// its shader needs for screen space antialiasing.
    ///
    /// Without this a multi channel field renders as rainbow coloured glyphs: the shader would be
    /// sampling distances as if they were colours.
    private bool BeginDistanceFieldIfNeeded(IFontAtlas atlas)
    {
        if (atlas.Mode != AtlasMode.DistanceField)
        {
            return false;
        }

        SetDrawMode(VGDrawMode.DistanceField);
        m_batch.DistanceFieldPixelRange = atlas.DistanceFieldRange;
        m_batch.DistanceFieldAtlasWidth = atlas.Width;
        m_batch.DistanceFieldAtlasHeight = atlas.Height;
        return true;
    }

    private void EndDistanceField(bool wasDistanceField)
    {
        if (wasDistanceField)
        {
            SetDrawMode(VGDrawMode.Default);
        }
    }

    // === emission ===

    /// Emits a run of glyphs under the current text effects: `forEachQuad(emit)` calls
    /// `emit(quad)` for each glyph's quad, once per pass (shadow, glow, outline, then the glyphs
    /// themselves in `color`). Effects in pixels become field units per glyph (a quad's atlas
    /// texels per pixel over the atlas's distance range), so they follow the text's size and the
    /// transform, and are scaled down to what the field holds (half its range).
    private void EmitGlyphPasses(IFontAtlas atlas, Color color, Action<Action<GlyphQuad>>
        forEachQuad)
    {
        TextEffects effects = m_currentState.TextEffects;
        bool distanceField = atlas.Mode == AtlasMode.DistanceField;
        if (effects.HasShadow)
        {
            EmitGlyphPass(atlas, distanceField, effects.ShadowOffset,
                ApplyOpacity(effects.ShadowColor), 0.0f,
                distanceField ? effects.ShadowBlur : 0.0f, forEachQuad);
        }

        if (distanceField && effects.HasGlow)
        {
            // Full at the edge, gone GlowRadius past it.
            EmitGlyphPass(atlas, true, Float2.Zero, ApplyOpacity(effects.GlowColor),
                effects.GlowRadius * 0.5f, effects.GlowRadius, forEachQuad);
        }

        if (distanceField && effects.HasOutline)
        {
            EmitGlyphPass(atlas, true, Float2.Zero, ApplyOpacity(effects.OutlineColor),
                effects.OutlineWidth, 0.0f, forEachQuad);
        }

        if (!m_currentState.TextEffectsOnly)
        {
            EmitGlyphPass(atlas, distanceField, Float2.Zero, color, 0.0f, 0.0f, forEachQuad);
        }
    }

    private void EmitGlyphPass(IFontAtlas atlas, bool distanceField, Float2 offset, Color color,
        float shiftPixels, float softPixels, Action<Action<GlyphQuad>> forEachQuad)
    {
        float range = atlas.DistanceFieldRange;
        float atlasWidth = atlas.Width;
        forEachQuad(quad =>
        {
            Float2 effect = Float2.Zero;
            if (distanceField && (range > 0.0f) && (quad.X1 > quad.X0)
                && ((shiftPixels > 0.0f) || (softPixels > 0.0f)))
            {
                float unitsPerPixel =
                    (quad.U1 - quad.U0) * atlasWidth / (quad.X1 - quad.X0) / range;
                effect = new Float2(shiftPixels * unitsPerPixel, softPixels * unitsPerPixel);

                // The ramp's outer end past the edge, in field units.
                float reach = effect.X + (effect.Y * 0.5f);
                if (reach > MaxEffectReach)
                {
                    effect *= MaxEffectReach / reach;
                }
            }

            quad.X0 += offset.X;
            quad.X1 += offset.X;
            quad.Y0 += offset.Y;
            quad.Y1 += offset.Y;
            EmitGlyphQuad(quad, color, effect);
        });
    }

    private void EmitGlyphQuad(GlyphQuad quad, Color color, Float2 edgeShiftRamp = default)
    {
        uint baseIndex = (uint)m_batch.Vertices.Count;

        VGVertex vertex = VGVertex.Glyph(new Float2(quad.X0, quad.Y0),
            new Float2(quad.U0, quad.V0), color, edgeShiftRamp);
        m_batch.Vertices.Add(vertex);
        vertex.Position = new Float2(quad.X1, quad.Y0);
        vertex.TexCoord = new Float2(quad.U1, quad.V0);
        m_batch.Vertices.Add(vertex);
        vertex.Position = new Float2(quad.X1, quad.Y1);
        vertex.TexCoord = new Float2(quad.U1, quad.V1);
        m_batch.Vertices.Add(vertex);
        vertex.Position = new Float2(quad.X0, quad.Y1);
        vertex.TexCoord = new Float2(quad.U0, quad.V1);
        m_batch.Vertices.Add(vertex);

        AddQuadIndices(baseIndex);
    }

    /// Fills a convex path with `srcRect` of a texture mapped onto `destRect`: the path is
    /// tessellated as a solid fill, its anti-aliased fringe included, and each vertex then takes
    /// the UV of its place in `destRect`. The UVs are clamped to `srcRect`, so the fringe, which
    /// reaches a little past the shape, samples the edge texels rather than the texture beyond.
    private void FillConvexPathWithImage(Path path, ImageData texture, Rectangle destRect,
        Rectangle srcRect, Color tint)
    {
        SetupForTextureDraw(GetOrAddTexture(texture));
        int startVertex = m_batch.Vertices.Count;
        FillTessellator.Tessellate(path, FillRule.NonZero, ApplyOpacity(tint), true,
            m_batch.Vertices, m_batch.Indices, GetScaledTolerance(), GetScaledFringe());

        float u0 = srcRect.X / texture.Width;
        float v0 = srcRect.Y / texture.Height;
        float u1 = (srcRect.X + srcRect.Width) / texture.Width;
        float v1 = (srcRect.Y + srcRect.Height) / texture.Height;

        Span<VGVertex> vertices = CollectionsMarshal.AsSpan(m_batch.Vertices);
        for (int i = startVertex; i < vertices.Length; i++)
        {
            float tx = (vertices[i].Position.X - destRect.X) / destRect.Width;
            float ty = (vertices[i].Position.Y - destRect.Y) / destRect.Height;
            vertices[i].TexCoord = new Float2(
                Clamp(u0 + ((u1 - u0) * tx), Min(u0, u1), Max(u0, u1)),
                Clamp(v0 + ((v1 - v0) * ty), Min(v0, v1), Max(v0, v1)));
        }

        TransformVertices(startVertex);
    }

    private void EmitTexturedQuad(Rectangle destRect, Rectangle srcRect, uint textureWidth,
        uint textureHeight, Color color)
    {
        // A degenerate destination has nothing to cover, and a zero sized quad would still cost
        // four vertices and two triangles.
        if ((destRect.Width <= 0.0f) || (destRect.Height <= 0.0f))
        {
            return;
        }

        uint baseIndex = (uint)m_batch.Vertices.Count;

        float u0 = srcRect.X / textureWidth;
        float v0 = srcRect.Y / textureHeight;
        float u1 = (srcRect.X + srcRect.Width) / textureWidth;
        float v1 = (srcRect.Y + srcRect.Height) / textureHeight;

        float x1 = destRect.X + destRect.Width;
        float y1 = destRect.Y + destRect.Height;

        m_batch.Vertices.Add(new VGVertex(new Float2(destRect.X, destRect.Y),
            new Float2(u0, v0), color, 1.0f));
        m_batch.Vertices.Add(new VGVertex(new Float2(x1, destRect.Y), new Float2(u1, v0), color,
            1.0f));
        m_batch.Vertices.Add(new VGVertex(new Float2(x1, y1), new Float2(u1, v1), color, 1.0f));
        m_batch.Vertices.Add(new VGVertex(new Float2(destRect.X, y1), new Float2(u0, v1), color,
            1.0f));

        AddQuadIndices(baseIndex);
    }

    /// A crisp filled rectangle whose corners are ALREADY in device space: the caller has snapped
    /// them, so there is nothing to antialias and nothing to transform.
    private void EmitDeviceRect(float x0, float y0, float x1, float y1, Color color)
    {
        if ((x1 <= x0) || (y1 <= y0))
        {
            return;
        }

        uint baseIndex = (uint)m_batch.Vertices.Count;
        m_batch.Vertices.Add(VGVertex.Solid(new Float2(x0, y0), color));
        m_batch.Vertices.Add(VGVertex.Solid(new Float2(x1, y0), color));
        m_batch.Vertices.Add(VGVertex.Solid(new Float2(x1, y1), color));
        m_batch.Vertices.Add(VGVertex.Solid(new Float2(x0, y1), color));
        AddQuadIndices(baseIndex);
    }

    private void AddQuadIndices(uint baseIndex)
    {
        m_batch.Indices.Add(baseIndex);
        m_batch.Indices.Add(baseIndex + 1);
        m_batch.Indices.Add(baseIndex + 2);
        m_batch.Indices.Add(baseIndex);
        m_batch.Indices.Add(baseIndex + 2);
        m_batch.Indices.Add(baseIndex + 3);
    }

    /// The index of a texture in the batch, appending it if it is not there. Index zero is the
    /// white texture, which is also what a null resolves to.
    private int GetOrAddTexture(ImageData? texture)
    {
        if (texture is null)
        {
            return 0;
        }

        for (int i = 0; i < m_batch.Textures.Count; i++)
        {
            if (ReferenceEquals(m_batch.Textures[i], texture))
            {
                return i;
            }
        }

        m_batch.Textures.Add(texture);
        return m_batch.Textures.Count - 1;
    }

    // === gradients ===

    /// Bakes a gradient's ramp, binds it, and picks the draw mode. Returns what the tessellator
    /// should emit per vertex.
    private VGGradientTess BindGradientLut(IVGFill fill)
    {
        if (!fill.RequiresInterpolation)
        {
            SetDrawMode(VGDrawMode.Default);
            SetGradientSpread(VGGradientSpread.Pad);
            SetupForSolidDraw();
            return VGGradientTess.Gouraud;
        }

        byte[] pixels = new byte[GradientLutWidth * 4];
        for (uint i = 0; i < GradientLutWidth; i++)
        {
            float t = i / (float)(GradientLutWidth - 1);
            Color32 color = ToColor32(fill.SampleRamp(t));
            pixels[(int)(i * 4) + 0] = color.R;
            pixels[(int)(i * 4) + 1] = color.G;
            pixels[(int)(i * 4) + 2] = color.B;
            pixels[(int)(i * 4) + 3] = color.A;
        }

        // Keyed by the ramp's CONTENT, so a hundred fills of one gradient, and the same gradient
        // across frames, share one image and therefore one GPU texture.
        ulong rampHash = HashBytes(pixels);
        if (!m_gradientLutCache.TryGetValue(rampHash, out OwnedImageData? lut))
        {
            lut = new OwnedImageData(GradientLutWidth, 1, PixelFormat.RGBA8, pixels,
                ImageColorSpace.Srgb);
            m_gradientLutCache[rampHash] = lut;
        }

        // A linear gradient stays on the default pipeline: its parameter is affine, so
        // interpolating it is exact. Radial and conic upgrade only when the host has said its
        // renderer has those shaders.
        VGGradientTess tess = VGGradientTess.LinearLut;
        VGDrawMode mode = VGDrawMode.Default;
        if (m_perPixelGradients)
        {
            switch (fill.GradientKind)
            {
                case VGGradientKind.Radial:
                    tess = VGGradientTess.RadialCoord;
                    mode = VGDrawMode.GradientRadial;
                    break;

                case VGGradientKind.Conic:
                    tess = VGGradientTess.ConicCoord;
                    mode = VGDrawMode.GradientConic;
                    break;

                default:
                    break;
            }
        }

        SetDrawMode(mode);
        SetGradientSpread(fill.Spread);
        SetupForTextureDraw(GetOrAddTexture(lut));
        return tess;
    }

    /// Back to the solid white passthrough, so a later plain draw is not left bound to the
    /// gradient pipeline and its ramp.
    private void RestoreDefaultSampling()
    {
        SetDrawMode(VGDrawMode.Default);
        SetupForSolidDraw();
    }

    private void SetupForSolidDraw()
    {
        if (m_currentTextureIndex == 0)
        {
            return;
        }

        FlushCurrentCommand();
        m_currentTextureIndex = 0;
    }

    private void SetupForTextureDraw(int textureIndex)
    {
        if (m_currentTextureIndex == textureIndex)
        {
            return;
        }

        FlushCurrentCommand();
        m_currentTextureIndex = textureIndex;
    }

    // === stencil then cover ===

    /// Emits the colour masked winding pass: one fan per contour, in device space.
    ///
    /// Returns the DEVICE space bounds of what was emitted, which the cover quad needs. Shared
    /// with the path clip, whose apply pass covers the same region.
    private Rectangle EmitWindingFans(List<FlattenedSubPath> subPaths, FillRule fillRule)
    {
        SetDrawMode(VGDrawMode.Default);
        SetupForSolidDraw();
        FlushCurrentCommand();

        int startVertex = m_batch.Vertices.Count;
        int startIndex = m_batch.Indices.Count;

        foreach (FlattenedSubPath subPath in subPaths)
        {
            int n = subPath.Points.Count;
            if (n < 3)
            {
                continue;
            }

            uint fanBase = (uint)m_batch.Vertices.Count;
            foreach (Float2 point in subPath.Points)
            {
                m_batch.Vertices.Add(new VGVertex(point,
                    new Float2(VGVertex.SolidUV, VGVertex.SolidUV), Color.White));
            }

            // A fan from the contour's first point. The triangles OVERLAP wherever the contour is
            // concave, which is the entire point: the stencil counts the overlaps and the winding
            // falls out.
            for (int i = 1; (i + 1) < n; i++)
            {
                m_batch.Indices.Add(fanBase);
                m_batch.Indices.Add(fanBase + (uint)i);
                m_batch.Indices.Add(fanBase + (uint)i + 1);
            }
        }

        TransformVertices(startVertex);

        Float2 min = new Float2(FloatMax, FloatMax);
        Float2 max = new Float2(-FloatMax, -FloatMax);
        for (int i = startVertex; i < m_batch.Vertices.Count; i++)
        {
            Float2 point = m_batch.Vertices[i].Position;
            min.X = Min(min.X, point.X);
            min.Y = Min(min.Y, point.Y);
            max.X = Max(max.X, point.X);
            max.Y = Max(max.Y, point.Y);
        }

        PushExplicitCommand(startIndex, VGFillPhase.StencilWrite, fillRule);

        if ((max.X <= min.X) || (max.Y <= min.Y))
        {
            return default;
        }

        return new Rectangle(min.X, min.Y, max.X - min.X, max.Y - min.Y);
    }

    /// A colour masked quad already in DEVICE space, for the clip apply and clear phases.
    private void EmitDeviceQuad(Rectangle rect, VGFillPhase phase)
    {
        SetDrawMode(VGDrawMode.Default);
        SetupForSolidDraw();
        FlushCurrentCommand();

        int startIndex = m_batch.Indices.Count;
        uint quadBase = (uint)m_batch.Vertices.Count;
        Float2 uv = new Float2(VGVertex.SolidUV, VGVertex.SolidUV);

        m_batch.Vertices.Add(new VGVertex(new Float2(rect.X, rect.Y), uv, Color.White));
        m_batch.Vertices.Add(new VGVertex(new Float2(rect.X + rect.Width, rect.Y), uv,
            Color.White));
        m_batch.Vertices.Add(new VGVertex(new Float2(rect.X + rect.Width,
            rect.Y + rect.Height), uv, Color.White));
        m_batch.Vertices.Add(new VGVertex(new Float2(rect.X, rect.Y + rect.Height), uv,
            Color.White));

        AddQuadIndices(quadBase);
        PushExplicitCommand(startIndex, phase, FillRule.NonZero);
    }

    /// The two pass fill: accumulate the winding, then cover the bounds with the shading.
    private void EmitStencilFill(List<FlattenedSubPath> subPaths, FillRule fillRule,
        Color solidColor, IVGFill? fill)
    {
        Float2 min = new Float2(FloatMax, FloatMax);
        Float2 max = new Float2(-FloatMax, -FloatMax);
        int totalPoints = 0;

        foreach (FlattenedSubPath subPath in subPaths)
        {
            foreach (Float2 point in subPath.Points)
            {
                min.X = Min(min.X, point.X);
                min.Y = Min(min.Y, point.Y);
                max.X = Max(max.X, point.X);
                max.Y = Max(max.Y, point.Y);
            }

            totalPoints += subPath.Points.Count;
        }

        if ((totalPoints < 3) || (max.X <= min.X) || (max.Y <= min.Y))
        {
            return;
        }

        // LOCAL space bounds: the cover quad is built here and transformed on the way out, like
        // any other geometry.
        Rectangle bounds = new Rectangle(min.X, min.Y, max.X - min.X, max.Y - min.Y);

        EmitWindingFans(subPaths, fillRule);

        VGGradientTess gradientTess = VGGradientTess.Gouraud;
        if (fill is not null)
        {
            gradientTess = BindGradientLut(fill);
        }

        int coverStartVertex = m_batch.Vertices.Count;
        int coverStartIndex = m_batch.Indices.Count;
        uint coverBase = (uint)m_batch.Vertices.Count;

        Float2[] corners =
        [
            new Float2(bounds.X, bounds.Y),
            new Float2(bounds.X + bounds.Width, bounds.Y),
            new Float2(bounds.X + bounds.Width, bounds.Y + bounds.Height),
            new Float2(bounds.X, bounds.Y + bounds.Height),
        ];

        foreach (Float2 corner in corners)
        {
            Float2 uv = new Float2(VGVertex.SolidUV, VGVertex.SolidUV);
            Color color = solidColor;

            if (fill is not null)
            {
                if (gradientTess == VGGradientTess.Gouraud)
                {
                    // No gradient shader to hand it to, so the corners carry the colour and the
                    // hardware interpolates between them.
                    color = fill.GetColorAt(corner, bounds);
                }
                else
                {
                    uv = FillTessellator.GradientTexCoord(gradientTess, fill, corner, bounds);
                    color = Color.White;
                }
            }

            m_batch.Vertices.Add(new VGVertex(corner, uv, color));
        }

        AddQuadIndices(coverBase);

        // A solid colour already had opacity applied by the caller; a fill's colours were sampled
        // raw, so they take it here.
        if (fill is not null)
        {
            ApplyOpacityToVertices(coverStartVertex);
        }

        TransformVertices(coverStartVertex);
        PushExplicitCommand(coverStartIndex, VGFillPhase.StencilCover, fillRule);

        if (gradientTess != VGGradientTess.Gouraud)
        {
            RestoreDefaultSampling();
        }
    }

    /// A rectangle clip's state before it was pushed (PushClipRect, and a path clip's scissor
    /// fallback).
    private readonly struct ClipRectSave
    {
        public ClipRectSave(Rectangle rect, bool scissored)
        {
            Rect = rect;
            Scissored = scissored;
        }

        public Rectangle Rect { get; }

        public bool Scissored { get; }
    }

    /// What a layer set aside (PushLayer) and gives back (PopLayer). With no layer (-1) it marks
    /// an opacity push, which is what a layer is with layers off.
    private sealed class LayerSave
    {
        public VGState State { get; set; } = new VGState();

        public List<ClipPathLevel> ClipPaths { get; set; } = [];

        public List<ClipRectSave> ClipStack { get; set; } = [];

        public List<ClipRectSave> ClipPathScissors { get; set; } = [];

        public List<float> OpacityStack { get; set; } = [];

        public int FirstCommand { get; set; }

        public int Layer { get; set; } = -1;
    }

    /// One active path clip: its flattened path and the transform it was pushed under (a pop
    /// replays the clips that remain), and its DEVICE space bounds.
    private sealed class ClipPathLevel
    {
        public List<FlattenedSubPath> SubPaths { get; } = [];

        public Float4x4 Transform { get; set; } = Float4x4.Identity();

        public Rectangle Bounds { get; set; }
    }

    /// Shaped single-line text. An entry is good while the CachedFont, its font and its atlas are
    /// the ones it was shaped for; the cache is dropped whole when it grows past ShapedTextLimit.
    private sealed class ShapedTextEntry
    {
        public string Text { get; set; } = string.Empty;

        /// Identities, compared and never dereferenced.
        public CachedFont? Cached { get; set; }

        public IFont? Font { get; set; }

        public IFontAtlas? Atlas { get; set; }

        public List<GlyphPosition> Glyphs { get; } = [];

        public float Width { get; set; }
    }
}
