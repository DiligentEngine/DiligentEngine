using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Render;

/// Every shadow input sourced from ONE scene.
///
/// A frame can render several DISTINCT scenes side by side, and each view reads its own
/// scene's context and never another's: the caster list, the light direction, the atlas tiles
/// and the static cache's signature all live here. Sourcing them from a single primary scene
/// instead bleeds one scene's shadows into the other and never renders the other's at all.
///
/// Pooled, because the graph's execute callbacks capture these, so the references have to
/// outlive the frame.
public sealed class SceneShadowContext
{
    /// Borrowed, and the pool's key.
    public ExtractedScene? Scene;

    /// The scene's retained meshes its camera views draw from (null: none), borrowed: their
    /// casters draw from its batches, and the caster list leaves them out.
    public MeshScene? MeshScene;

    /// The bounds of everything the scene draws (casters or not): where shadows can land,
    /// which the directional cascades fit to (ShadowMath.ComputeCascades). Empty when the
    /// scene draws nothing.
    public AABB ReceiverBounds = AABB.Empty();

    /// How many casters moved this frame, for diagnostics and tests.
    public int MovingCasters;

    public int BoundsFrame;

    /// The static casters' signature, which is what invalidates the cache.
    public ulong StaticSignature;

    /// Detects a pool slot being reused by another scene, which dirties everything.
    public ExtractedScene? LastStaticScene;

    /// This scene's first static tile, so a shift in the atlas layout under it dirties it.
    public uint StaticTileBase;

    /// The atlas the static tiles were drawn into: a resize makes a new one, its static layer
    /// empty.
    public ulong StaticAtlasGeneration;

    /// This scene's first entry in the frame's concatenated local shadow buffer.
    public uint EntryBase;

    /// This scene's environment products, borrowed from the image based lighting system.
    public IblContext? Ibl;

    /// The camera INDEPENDENT caster list for this scene.
    public List<DrawItem> Casters { get; } = [];

    /// Aligned to the casters: the centre in the first three and the radius in the fourth.
    /// A compact array so the per cascade cull streams it linearly rather than chasing each
    /// item's own allocation, which is what the cull cost at scale.
    public List<Float4> CasterBounds { get; } = [];

    /// The moving casters' world spheres, which is what routes a static tile's refresh: a
    /// skinned caster, and while the scene has cached shadows any caster that moved, appeared
    /// or went (where it is and where it was).
    public List<BoundingSphere> AnimatedSpheres { get; } = [];

    /// Last frame's, so a caster that has just left a tile redraws it too: the cache still
    /// holds its shadow there.
    public List<BoundingSphere> PrevAnimatedSpheres { get; } = [];

    /// Each caster's bounds by entity, this frame's and last frame's alternating, so a caster
    /// that moved (a door swinging), appeared or went redraws the cached tiles it touches.
    /// Kept only while the scene has cached (static) local shadows.
    ///
    /// A plain two element ARRAY where the Beef had a fixed one: the elements are references,
    /// so C# holds them on the heap whichever is written, and an [InlineArray] of references
    /// would buy nothing.
    public Dictionary<ulong, BoundingSphere>[] CasterBoundsById { get; } = [[], []];

    /// This scene's tiles in the static layer this frame.
    public List<LocalShadowTile> StaticTiles { get; } = [];

    /// The subset dirty THIS frame, which is what actually renders.
    public List<LocalShadowTile> StaticRenderTiles { get; } = [];

    /// A per tile refresh countdown, so a dirtied tile re-renders once per frame in flight
    /// and every slot's copy ends up current.
    public List<uint> StaticTileDirty { get; } = [];
}
