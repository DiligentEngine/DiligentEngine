using System;
using Diligent.Core;
using Diligent.Scenes;

namespace Navigation;

/// One live zone: its crowd, its query, and the frame it was baked in.
///
/// A zone bakes in ZONE LOCAL space, so a position or a target crosses this matrix on the way
/// in and out. The frame is RIGID, with the scale dropped, which is what the bake used: a
/// scaled zone entity would otherwise scale the navmesh a second time at runtime.
internal sealed class NavigationRuntimeZone : IDisposable
{
    /// Null while the zone waits for a usable navmesh after a reload.
    public NavigationCrowd? Crowd;

    public NavigationMeshQuery? Query;

    /// The navmesh product the crowd and query were built over. Compared by IDENTITY only,
    /// never read: a reload (a re-bake cooked while the scene runs) parks the old product for
    /// a few frames and then frees it, so the zone notices the swap before then and rebuilds
    /// over the new one (NavigationSceneSystem.RebuildReloadedZones).
    public NavigationZoneResource? BuiltFrom;

    /// The zone's agent limit, its crowd's size.
    public int MaxAgents = 128;

    public EntityHandle Entity = EntityHandle.Invalid;

    public Float4x4 World = Float4x4.Identity();
    public Float4x4 InverseWorld = Float4x4.Identity();

    /// The zone box in WORLD space, which is what an agent is placed against.
    public Float3 Center = new Float3(0, 0, 0);
    public Float3 Extents = new Float3(0, 0, 0);

    /// The QUERY FIRST, then the crowd: both borrow the mesh, and the order the Beef's
    /// destructors ran in is the order they are released here.
    public void Dispose()
    {
        Query?.Dispose();
        Query = null;
        Crowd?.Dispose();
        Crowd = null;
        BuiltFrom = null;
    }
}
