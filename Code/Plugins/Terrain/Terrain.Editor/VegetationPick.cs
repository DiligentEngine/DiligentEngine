using Diligent.Core;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Terrain;

/// What a brush ray found: the vegetation footprint under the cursor, where on it, and the
/// terrain it belongs to.
///
/// BOTH vegetation brushes resolve through this. The mask brush asks for a component whose
/// mask resolves; the prop brush takes any component over a terrain, since it paints the
/// layer's instances rather than a mask.
///
/// THE COMPONENT ITSELF IS NOT HELD. The Beef kept a `TerrainVegetationComponent*` borrowed
/// from the manager's pool; a component here is a value in a manager, so the pick keeps the
/// manager and the owner and a user asks for the component again through them, which is also
/// what the Beef's comment about not holding the pointer across frames was asking for.
public struct VegetationPick
{
    public bool Valid;

    public TerrainVegetationComponentManager? Manager;

    /// The entity carrying the vegetation component, so a stamp can scope its regrow.
    public EntityHandle Owner;

    /// The entity carrying the terrain, whose world matrix places the heightfield.
    public EntityHandle TerrainEntity;

    /// BORROWED: the terrain resource owns it.
    public Diligent.Heightfield.Heightfield? Heightfield;

    public Ref<VegetationMask> Mask;

    /// The footprint uv the ray hit.
    public float UvX;
    public float UvY;

    /// The terrain's world span, which turns a world radius into a uv one.
    public float WorldSizeX = 1.0f;
    public float WorldSizeY = 1.0f;

    /// The heightfield's sample grid side, for mapping a footprint rect onto it.
    public int GridSize;

    /// The hit in TERRAIN LOCAL space, which is the space the authored instances live in.
    public Float3 LocalHit = Float3.Zero;
    public Float3 WorldHit = Float3.Zero;
    public Float3 WorldNormal = new Float3(0.0f, 1.0f, 0.0f);
    public Float4x4 TerrainWorld = Float4x4.Identity();

    public VegetationPick()
    {
    }

    /// Whether the scene holds any vegetation footprint at all, which is what a brush's
    /// relevance turns on.
    public static bool AnyFootprint(Scene? scene, bool requireMask)
    {
        TerrainVegetationComponentManager? manager =
            scene?.GetSystem<TerrainVegetationComponentManager>();
        if (manager == null)
        {
            return false;
        }

        bool any = false;
        manager.ForEach((ref TerrainVegetationComponent component, EntityHandle owner) =>
        {
            if (any)
            {
                return;
            }

            VegetationMask? mask = component.Mask.Get;
            if (requireMask && ((mask == null) || mask.IsEmpty))
            {
                return;
            }

            EntityHandle terrainEntity = default;
            any = GridFor(scene, owner, ref terrainEntity) != null;
        });

        return any;
    }

    /// The nearest vegetation footprint under the ray.
    ///
    /// `requireMask` takes only components whose mask resolves, which is the mask brush;
    /// without it any component over a terrain answers, which is the prop brush.
    ///
    /// `ignoreHoles` picks the terrain plane THROUGH a cut, which the prop brush wants so
    /// that what stands over a hole can still be erased. The mask brush keeps the surface
    /// rule, a cut having no surface to paint.
    public static VegetationPick Resolve(Scene? scene, Float3 rayOrigin, Float3 rayDirection,
        bool requireMask, bool ignoreHoles = false)
    {
        VegetationPick best = new VegetationPick();
        TerrainVegetationComponentManager? manager =
            scene?.GetSystem<TerrainVegetationComponentManager>();
        if (manager == null)
        {
            return best;
        }

        float bestDistance = float.MaxValue;
        manager.ForEach((ref TerrainVegetationComponent component, EntityHandle owner) =>
        {
            VegetationMask? mask = component.Mask.Get;
            if (requireMask && ((mask == null) || mask.IsEmpty))
            {
                return;
            }

            EntityHandle terrainEntity = default;
            Diligent.Heightfield.Heightfield? grid = GridFor(scene, owner, ref terrainEntity);
            if (grid == null)
            {
                return;
            }

            // The TERRAIN's matrix, not the component's: the heightfield is the terrain's,
            // and the component may sit on a child of it.
            Float4x4 world = scene!.GetWorldMatrix(terrainEntity);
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

            Float2 ws = grid.WorldSize;
            float sizeX = (ws.X != 0.0f) ? ws.X : 1.0f;
            float sizeY = (ws.Y != 0.0f) ? ws.Y : 1.0f;
            bestDistance = distance;
            best.Manager = manager;
            best.Owner = owner;
            best.TerrainEntity = terrainEntity;
            best.Heightfield = grid;
            best.Mask = component.Mask;
            best.UvX = (localHit.X / sizeX) + 0.5f;
            best.UvY = (localHit.Z / sizeY) + 0.5f;
            best.WorldSizeX = sizeX;
            best.WorldSizeY = sizeY;
            best.GridSize = grid.Size;
            best.LocalHit = localHit;
            best.WorldHit = worldHit;
            best.WorldNormal = Normalized(TransformDirection(
                grid.GetNormalAt(localHit.X, localHit.Z), world));
            best.TerrainWorld = world;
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

    /// The heightfield an entity's terrain resolves, walking the ancestry the way the
    /// vegetation manager does, or null when there is none.
    private static Diligent.Heightfield.Heightfield? GridFor(Scene? scene, EntityHandle entity,
        ref EntityHandle outTerrainEntity)
    {
        TerrainComponentManager? terrains = scene?.GetSystem<TerrainComponentManager>();
        if (terrains == null)
        {
            return null;
        }

        EntityHandle e = entity;
        for (uint depth = 0; (depth < 64) && e.IsAssigned; depth++)
        {
            if (terrains.Has(e))
            {
                TerrainResource? resource = terrains.Get(e).Terrain.Get;
                Diligent.Heightfield.Heightfield? grid = resource?.Heightfield.Get;
                if ((grid == null) || grid.IsEmpty)
                {
                    return null;
                }

                outTerrainEntity = e;
                return grid;
            }

            e = scene!.GetParent(e);
        }

        return null;
    }
}
