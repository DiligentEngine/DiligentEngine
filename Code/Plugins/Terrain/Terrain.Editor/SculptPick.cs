using Diligent.Core;
using Diligent.Editor.ViewportTools;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Terrain;

/// Where a terrain brush's ray met a terrain: the grid it hit, in heightfield local space.
///
/// BOTH the sculpt and the hole brush resolve through this: they ask the same question of the
/// same managers, and one answer is easier to keep honest than two.
public struct SculptPick
{
    /// The heightfield reference as the terrain holds it: the live grid plus the SOURCE
    /// asset guid the stroke persists back to, which may be nil for an in memory grid.
    public Ref<Diligent.Heightfield.Heightfield> Grid;
    public float LocalX;
    public float LocalZ;

    /// The local surface height at the hit, the Ctrl+click flatten target.
    public float LocalY;
    public Float3 WorldHit = Float3.Zero;
    public Float3 WorldNormal = new Float3(0.0f, 1.0f, 0.0f);
    public bool Valid;

    public SculptPick()
    {
    }

    /// The NEAREST terrain the ray hits, in that terrain's own local space.
    ///
    /// `ignoreHoles` takes the cut samples as SURFACE, which is what a brush working ON the
    /// hole plane wants: fill lands inside a cut rather than only from its rim. The sculpt
    /// brush leaves it off, a cut having no surface to raise or lower.
    public static SculptPick Resolve(Scene? scene, in ViewportToolInput input,
        bool ignoreHoles = false)
    {
        SculptPick best = new SculptPick();
        TerrainComponentManager? manager = scene?.GetSystem<TerrainComponentManager>();
        if (manager == null)
        {
            return best;
        }

        Float3 rayOrigin = input.Ray.Origin;
        Float3 rayDirection = input.Ray.Direction;
        float bestDistance = float.MaxValue;
        manager.ForEach((ref TerrainComponent component, EntityHandle owner) =>
        {
            TerrainResource? resource = component.Terrain.Get;
            Diligent.Heightfield.Heightfield? grid = resource?.Heightfield.Get;
            if ((grid == null) || grid.IsEmpty)
            {
                return;
            }

            Float4x4 world = scene!.GetWorldMatrix(owner);
            Float4x4 inverse = Inverse(world);
            Float3 localOrigin = TransformPoint(rayOrigin, inverse);
            Float3 localDirection = TransformDirection(rayDirection, inverse);
            if (!QueryRay(grid, localOrigin, localDirection, ignoreHoles,
                out float t))
            {
                return;
            }

            Float3 localHit = localOrigin + (Normalized(localDirection) * t);
            Float3 worldHit = TransformPoint(localHit, world);
            float distance = Length(worldHit - rayOrigin);
            if (distance >= bestDistance)
            {
                return;
            }

            bestDistance = distance;
            best.Grid = resource!.Heightfield;
            best.LocalX = localHit.X;
            best.LocalZ = localHit.Z;
            best.LocalY = localHit.Y;
            best.WorldHit = worldHit;
            best.WorldNormal = Normalized(TransformDirection(
                grid.GetNormalAt(localHit.X, localHit.Z), world));
            best.Valid = true;
        });

        return best;
    }

    /// The ray against the grid, taking a cut sample as surface when `ignoreHoles` says so.
    private static bool QueryRay(Diligent.Heightfield.Heightfield grid, Float3 origin,
        Float3 direction, bool ignoreHoles, out float outT) =>
        ignoreHoles
            ? grid.QueryRayIgnoringHoles(origin, direction, out outT)
            : grid.QueryRay(origin, direction, out outT);

    /// Whether the scene holds ANY terrain with a heightfield, which is what a terrain
    /// brush's relevance turns on.
    public static bool AnyTerrain(Scene? scene)
    {
        TerrainComponentManager? manager = scene?.GetSystem<TerrainComponentManager>();
        if (manager == null)
        {
            return false;
        }

        bool any = false;
        manager.ForEach((ref TerrainComponent component, EntityHandle owner) =>
        {
            if (any)
            {
                return;
            }

            TerrainResource? resource = component.Terrain.Get;
            Diligent.Heightfield.Heightfield? grid = resource?.Heightfield.Get;
            if ((grid != null) && !grid.IsEmpty)
            {
                any = true;
            }
        });

        return any;
    }
}
