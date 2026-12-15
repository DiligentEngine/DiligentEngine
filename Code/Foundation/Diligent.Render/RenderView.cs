using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Scenes;

using static Diligent.Core.Math;

namespace Diligent.Render;

/// One view: WHAT to draw, being a shared scene snapshot, from WHERE, and INTO WHAT.
///
/// It owns its draw list. Pooled, so binding it for a new use keeps that list's storage rather than
/// freeing and reallocating it every frame.
///
public sealed class RenderView
{
    private readonly List<DrawItem> m_drawList = [];

    private ExtractedScene? m_scene;

    /// SetMeshScene's; BORROWED.
    private MeshScene? m_meshScene;
    private ViewCamera m_camera = new ViewCamera();
    private ViewSettings m_settings = new ViewSettings();

    private TextureViewHandle m_target = TextureViewHandle.Invalid;
    private TextureFormat m_targetFormat = TextureFormat.BGRA8Unorm;

    /// The size the scene chain runs at, which the transients are sized to: the FULL target, or with
    /// a scene size of its own (IsScaled), that size.
    private uint m_width;
    private uint m_height;

    /// Where in that the view draws: the viewport, or all of a scaled view's scene size.
    private int m_viewportX;
    private int m_viewportY;
    private uint m_viewportWidth;
    private uint m_viewportHeight;

    /// The real target and the view's rectangle in it: the same as the above, unless scaled.
    private uint m_outputWidth;
    private uint m_outputHeight;
    private int m_outputViewportX;
    private int m_outputViewportY;
    private uint m_outputViewportWidth;
    private uint m_outputViewportHeight;
    private bool m_scaled;

    private uint m_sceneItemCount;
    private uint m_culledCount;

    public ExtractedScene? Scene => m_scene;

    public ViewCamera Camera => m_camera;

    public ViewSettings Settings => m_settings;

    public TextureViewHandle Target => m_target;

    public TextureFormat TargetFormat => m_targetFormat;

    public uint Width => m_width;

    public uint Height => m_height;

    public int ViewportX => m_viewportX;

    public int ViewportY => m_viewportY;

    public uint ViewportWidth => m_viewportWidth;

    public uint ViewportHeight => m_viewportHeight;

    /// The scene draws at its own size and is scaled into the output rectangle at the end.
    public bool IsScaled => m_scaled;

    public uint OutputWidth => m_outputWidth;

    public uint OutputHeight => m_outputHeight;

    public int OutputViewportX => m_outputViewportX;

    public int OutputViewportY => m_outputViewportY;

    public uint OutputViewportWidth => m_outputViewportWidth;

    public uint OutputViewportHeight => m_outputViewportHeight;

    public ReadOnlySpan<DrawItem> DrawList =>
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_drawList);

    /// What the last build considered, and how much of it the frustum rejected. Both nought when
    /// culling was off, since nothing was tested.
    public uint SceneItemCount => m_sceneItemCount;

    public uint CulledCount => m_culledCount;

    /// The per SCENE debug draw list, which appears in every view of that scene: physics and
    /// navigation drawing.
    ///
    /// An OBJECT where the Beef kept a `void*` to stay free of the debug module: nothing here reads
    /// it, and the holder casts it back. The same goes for the per view list below. Both are the
    /// frame's, and Unbind lets go of them.
    public object? DebugScene { get; private set; }

    /// The per VIEW debug draw list, which appears ONLY here: an editor's grid and selection
    /// gizmos, which must not show up in a camera preview of the same scene.
    public object? DebugViewList { get; private set; }

    /// The scene's identity, handed to the overlay sources so their per scene state matches a view.
    /// A value, so a view kept in the pool holds no scene.
    public SceneKey SceneKey { get; private set; }

    /// Binds this view to a snapshot, a camera and a target for the current frame.
    public void Bind(ExtractedScene? scene, ViewCamera camera, ViewSettings settings,
        TextureViewHandle target, TextureFormat targetFormat, uint width, uint height)
    {
        m_scene = scene;
        m_camera = camera;
        m_settings = settings;
        m_target = target;
        m_targetFormat = targetFormat;
        m_width = width;
        m_height = height;

        // A stated viewport wins; otherwise the view covers the whole target.
        bool hasViewport = settings.ViewportWidth > 0;
        m_viewportX = hasViewport ? settings.ViewportX : 0;
        m_viewportY = hasViewport ? settings.ViewportY : 0;
        m_viewportWidth = hasViewport ? settings.ViewportWidth : width;
        m_viewportHeight = (settings.ViewportHeight > 0) ? settings.ViewportHeight : height;
        m_outputWidth = width;
        m_outputHeight = height;
        m_outputViewportX = m_viewportX;
        m_outputViewportY = m_viewportY;
        m_outputViewportWidth = m_viewportWidth;
        m_outputViewportHeight = m_viewportHeight;

        // A scene size of its own: the chain runs at it, the whole of it the view's.
        SceneSize sceneSize = settings.Scene;
        bool cropped = (sceneSize.SourceX != 0.0f) || (sceneSize.SourceY != 0.0f)
            || (sceneSize.SourceWidth != 1.0f) || (sceneSize.SourceHeight != 1.0f);
        m_scaled = sceneSize.IsSet
            && ((sceneSize.Width != m_viewportWidth) || (sceneSize.Height != m_viewportHeight)
                || cropped || sceneSize.IsTurned);
        if (m_scaled)
        {
            m_width = sceneSize.Width;
            m_height = sceneSize.Height;
            m_viewportX = 0;
            m_viewportY = 0;
            m_viewportWidth = sceneSize.Width;
            m_viewportHeight = sceneSize.Height;
        }

        m_drawList.Clear();

        // Each frame's binder says again whether it draws from one.
        m_meshScene = null;
    }

    /// Builds this view's draw list from the bound snapshot: each renderable gets a view dependent
    /// sort key, and the list is then sorted.
    ///
    /// With `cull` set, a renderable whose world bounding sphere falls entirely outside the camera's
    /// frustum is rejected first, which is the cheapest work there is.
    ///
    /// CATEGORY GENERIC: it reads the base's own sort fields and the category's sort mode, never
    /// casting to a concrete type, so a mesh, a sprite and a particle all sort through this one
    /// path.
    public void BuildDrawList(List<DrawItem> sortScratch, bool cull = false)
    {
        ArgumentNullException.ThrowIfNull(sortScratch);

        m_drawList.Clear();
        m_sceneItemCount = 0;
        m_culledCount = 0;

        if (m_scene == null)
        {
            return;
        }

        Float4x4 viewMatrix = m_camera.View;
        float inverseFar = (m_camera.FarZ > 0.0f) ? (1.0f / m_camera.FarZ) : 1.0f;

        BoundingFrustum frustum = default;
        if (cull)
        {
            frustum = new BoundingFrustum(m_camera.ViewProjection);
        }

        CategoryRegistry categories = CategoryRegistry.Instance;

        // Over the snapshot's flat arrays (ExtractedScene.EnsureIndexed): the bounds and sort inputs
        // are read in a run, and an item is reached only to be listed, not to be culled.
        ReadOnlySpan<RenderData?> items = m_scene.Items;
        ReadOnlySpan<Float4> bounds = m_scene.ItemBounds;
        ReadOnlySpan<ExtractedScene.ItemSortInput> inputs = m_scene.ItemSortInputs;

        // Each category's sort mode, looked up once rather than per item.
        Span<SortMode> modes = stackalloc SortMode[RenderCategories.MaxCategories];
        Span<bool> known = stackalloc bool[RenderCategories.MaxCategories];
        for (int i = 0; i < items.Length; i++)
        {
            if (items[i] == null)
            {
                continue;
            }

            m_sceneItemCount++;

            Float4 sphere = bounds[i];
            Float3 center = new Float3(sphere.X, sphere.Y, sphere.Z);
            if (cull && (Contains(frustum, new BoundingSphere(center, sphere.W))
                == ContainmentType.Disjoint))
            {
                m_culledCount++;
                continue;
            }

            // Forward is negative Z in a right handed view space, so the distance ahead of the
            // camera is the negated Z.
            Float3 viewCenter = TransformPoint(center, viewMatrix);
            float depth01 = -viewCenter.Z * inverseFar;

            ExtractedScene.ItemSortInput input = inputs[i];
            int slot = (input.Category < RenderCategories.MaxCategories) ? input.Category : 0;
            if (!known[slot])
            {
                modes[slot] = categories.Sort(input.Category);
                known[slot] = true;
            }

            bool backToFront = modes[slot] == SortMode.BackToFront;

            // A front to back category clusters by the producer's batch key, so identical draws stay
            // contiguous and can be fused; a back to front one zeroes it, so depth dominates and the
            // blend order survives.
            uint stateBits = backToFront ? 0u : input.BatchKey;
            uint depthBits = SortKeys.QuantizeDepth(depth01, backToFront);

            m_drawList.Add(new DrawItem(
                SortKeys.MakeSortKey(input.Category, stateBits, depthBits), items[i]));
        }

        DrawItemSorter.RadixSortDrawItems(m_drawList, sortScratch);
    }

    /// A SUB PIXEL jitter on the projection, so every downstream read of the view projection, the
    /// prepass, the forward and the sky alike, uses the same jittered matrix.
    ///
    /// A constant NDC shift in either projection: Projection.ApplyJitter puts it in the row that
    /// does that, and the passes read it back with Projection.JitterOf.
    public void ApplyProjectionJitter(float jitterX, float jitterY) =>
        Projection.ApplyJitter(ref m_camera.Projection, jitterX, jitterY);

    public void SetDebugScene(object? debugDraw) => DebugScene = debugDraw;

    public void SetDebugView(object? debugDraw) => DebugViewList = debugDraw;

    public void SetSceneKey(SceneKey key) => SceneKey = key;

    /// Lets go of the frame's snapshot and of the scene's and the view's debug lists, keeping the
    /// buffers: what the pool does as it rewinds. A view is bound again before use.
    public void Unbind()
    {
        m_scene = null;
        DebugScene = null;
        DebugViewList = null;
        SceneKey = SceneKey.None;
    }

    /// The retained meshes this view draws in batches (null: every mesh from the items): the
    /// opaque pass, the depth prepass and the pick pass leave out the items it draws
    /// (MeshScene.DrawnFromMeshScene) and draw its batches, and so do its scene's shadows and a
    /// probe's capture faces. Set after Bind, for a camera view of a scene that keeps a mesh
    /// scene.
    public void SetMeshScene(MeshScene? scene) => m_meshScene = scene;

    public MeshScene? MeshSceneToDraw => m_meshScene;
}
