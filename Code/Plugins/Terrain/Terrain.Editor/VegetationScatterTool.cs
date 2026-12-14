using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;
using Diligent.Engine.Physics;
using Diligent.Geometry;
using Diligent.Physics;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.Shell;
using static Diligent.Core.Math;

namespace Terrain;

/// The prop brush: it stamps authored instances into a prop layer of the terrain's
/// vegetation component, or erases the ones under the disc.
///
/// A stamp is the pure ScatterStamp: density times the disc's area in candidates scaled by
/// the strength, the layer's own slope, height, scale and alignment rules, a spacing rule
/// against the props already there, and a collision query, which is the scene's physics
/// world with the terrain's own body excluded, since every stamp sits on it.
///
/// One command per stroke, holding the layer's instances before and after, and the
/// instances persist on the component with the scene. DETERMINISTIC per stroke: the stamp
/// seeds count up from the stroke's start, so a scripted stroke places the same props every
/// run.
///
/// The scene and the command stack are BORROWED from the host.
public sealed class VegetationScatterTool : IViewportTool
{
    public const float MinRadius = 0.5f;
    public const float MaxRadius = 128.0f;

    private const float MinStampSpacing = 0.1f;

    /// Teleport guard: alt-tab warps and huge drags.
    private const int MaxStampsPerFrame = 1024;

    private readonly Scene? m_scene;
    private readonly EditorCommandStack m_commands;

    private readonly List<Float4x4> m_before = [];
    private readonly List<Float4x4> m_placed = [];
    private readonly List<BodyId> m_overlapScratch = [];

    private uint m_layer;
    private bool m_erase;

    /// World units.
    private float m_radius = 6.0f;

    /// Props per square metre a full strength stamp tries for.
    private float m_density = 0.25f;

    /// Coverage per stamp, nought to one: a scrub builds a field up gently.
    private float m_strength = 1.0f;

    /// The minimum gap between props, as a multiple of the mesh's radius; nought is none.
    private float m_spacing = 1.0f;

    /// Stamp spacing along the stroke, as a fraction of the radius.
    private float m_stampSpacing = 0.5f;

    /// An override for tests and for a host with its own occupancy.
    private Func<Float3, float, bool>? m_blockedOverride;

    private bool m_hasHover;
    private Float3 m_hoverWorld = Float3.Zero;
    private Float3 m_hoverNormal = new Float3(0.0f, 1.0f, 0.0f);

    /// Whether the hovered component's SELECTED layer resolves its mesh.
    private bool m_layerHasMesh = true;

    private bool m_stroking;
    private EntityHandle m_strokeOwner;
    private uint m_strokeLayer;

    /// The stamp's seed within the stroke, and the stroke's within the session.
    private uint m_strokeStamps;
    private uint m_strokeCount;
    private Float3 m_lastStampLocal = Float3.Zero;
    private string m_status = string.Empty;

    public VegetationScatterTool(Scene? scene, EditorCommandStack commands)
    {
        m_scene = scene;
        m_commands = commands;
        UpdateStatus();
    }

    public string Id => "vegetation.scatter";

    public string DisplayName => "Paint Props";

    public string Icon => "Editor/Icons/Types/VegetationMaskAsset.svg";

    public string Category => "Vegetation";

    public string StatusText => m_status;

    public uint Layer => m_layer;

    public bool IsEraser => m_erase;

    public float Radius => m_radius;

    public float Density => m_density;

    public float Strength => m_strength;

    public float Spacing => m_spacing;

    public float StampSpacing => m_stampSpacing;

    public bool IsStroking => m_stroking;

    public bool HasHover => m_hasHover;

    public string UnavailableReason =>
        "Paint Props needs a Terrain Vegetation component with at least one prop layer, on "
        + "a terrain.";

    /// A footprint over a terrain AND at least one PROP layer to paint into: without one
    /// there is nothing this brush can do.
    public bool IsAvailable
    {
        get
        {
            if (!VegetationPick.AnyFootprint(m_scene, false))
            {
                return false;
            }

            TerrainVegetationComponentManager? manager =
                m_scene?.GetSystem<TerrainVegetationComponentManager>();
            if (manager == null)
            {
                return false;
            }

            bool any = false;
            manager.ForEach((ref TerrainVegetationComponent component, EntityHandle owner) =>
                any |= (component.PropLayers != null) && (component.PropLayers.Count != 0));
            return any;
        }
    }

    /// The PROP layer the brush works on, by its index in the component's prop list.
    ///
    /// The MODE is a separate choice and STAYS: erasing is per layer, so picking layer two
    /// while erasing erases layer two rather than quietly going back to painting.
    public void SetLayer(uint index)
    {
        m_layer = index;

        // The status names the layer and the mode at once, without waiting for a frame.
        UpdateStatus();
    }

    public void SetEraser(bool on)
    {
        m_erase = on;
        UpdateStatus();
    }

    public void SetRadius(float radius)
    {
        m_radius = System.Math.Clamp(radius, MinRadius, MaxRadius);
        UpdateStatus();
    }

    public void SetDensity(float density) =>
        m_density = System.Math.Clamp(density, 0.0f, 64.0f);

    public void SetStrength(float strength) =>
        m_strength = System.Math.Clamp(strength, 0.0f, 1.0f);

    public void SetSpacing(float spacing) =>
        m_spacing = System.Math.Clamp(spacing, 0.0f, 8.0f);

    public void SetStampSpacing(float spacing) =>
        m_stampSpacing = System.Math.Clamp(spacing, MinStampSpacing, 2.0f);

    /// Replaces whatever was there. WORLD space, as the physics world is.
    public void SetBlockedQuery(Func<Float3, float, bool>? query) => m_blockedOverride = query;

    public void OnActivate()
    {
    }

    public void OnDeactivate()
    {
        if (m_stroking)
        {
            // Never leave a half open stroke on a tool switch.
            EndStroke();
        }

        m_hasHover = false;
    }

    public bool Update(in ViewportToolInput input)
    {
        m_hasHover = false;
        IKeyboard? kb = input.Keyboard;
        if ((kb != null) && input.PointerValid)
        {
            KeyCode[] layerKeys =
            [
                KeyCode.Num1, KeyCode.Num2, KeyCode.Num3, KeyCode.Num4, KeyCode.Num5,
                KeyCode.Num6, KeyCode.Num7, KeyCode.Num8, KeyCode.Num9,
            ];

            for (uint i = 0; i < layerKeys.Length; i++)
            {
                if (kb.IsKeyPressed(layerKeys[i]))
                {
                    SetLayer(i);
                }
            }

            if (kb.IsKeyPressed(KeyCode.Num0))
            {
                SetEraser(true);
            }
        }

        // SHIFT and the wheel resizes the brush; the bare wheel stays the camera's dolly.
        if (input.PointerOver && input.Shift && (input.WheelDelta != 0.0f))
        {
            SetRadius(m_radius * (1.0f + (0.12f * input.WheelDelta)));
        }

        // The prop brush picks the terrain PLANE, cut or not. The stamp itself refuses a cut
        // cell; the eraser has to reach the props left standing over one.
        VegetationPick pick = VegetationPick.Resolve(m_scene, input.Ray.Origin,
            input.Ray.Direction, false, true);
        if (pick.Valid)
        {
            m_hasHover = true;
            m_hoverWorld = pick.WorldHit;
            m_hoverNormal = pick.WorldNormal;
            PropVegetationLayer? hovered = LayerAt(pick, m_layer);
            m_layerHasMesh = (hovered == null) || (hovered.Mesh.Get != null);
        }

        bool consumed = m_stroking;

        // Simulate: the props feed the live scene, so no edits.
        if (!input.EditingLocked)
        {
            if (!m_stroking && Paintable(pick) && input.PointerOver && input.LeftPressed)
            {
                BeginStroke(pick);
                consumed = true;
            }
            else if (m_stroking && input.LeftDown && pick.Valid
                && (pick.Owner == m_strokeOwner))
            {
                AdvanceStroke(pick);
                consumed = true;
            }

            if (m_stroking && (input.LeftReleased || !input.PointerValid))
            {
                EndStroke();
            }
        }
        else if (m_stroking)
        {
            EndStroke();
        }

        UpdateStatus();
        return consumed;
    }

    public void Draw(DebugDraw drawList)
    {
        ArgumentNullException.ThrowIfNull(drawList);

        if (!m_hasHover)
        {
            return;
        }

        Color ring = m_erase
            ? new Color(0.95f, 0.95f, 0.95f, 1.0f)
            : new Color(0.85f, 0.6f, 0.2f, 1.0f);
        drawList.DrawCircleNormal(m_hoverWorld, m_radius, m_hoverNormal, ring, 40, true);
        drawList.DrawCircleNormal(m_hoverWorld, m_radius * 0.5f, m_hoverNormal,
            new Color(ring.R, ring.G, ring.B, 0.5f), 32, true);
    }

    /// The pick's prop layer at `index`, or null: the procedural layers are grown rather than
    /// placed, and are no business of this brush.
    ///
    /// The Beef read it off the pick's borrowed component pointer; a pick here keeps the
    /// manager and the owner, so the layer is asked for through them.
    private static PropVegetationLayer? LayerAt(in VegetationPick pick, uint index)
    {
        if (!pick.Valid || (pick.Manager == null) || !pick.Manager.Has(pick.Owner))
        {
            return null;
        }

        List<PropVegetationLayer>? layers = pick.Manager.Get(pick.Owner).PropLayers;
        return ((layers == null) || ((int)index >= layers.Count)) ? null : layers[(int)index];
    }

    /// The same layer to WRITE: the stamp edits the instances, which is a write to the
    /// component.
    private static PropVegetationLayer? EditLayerAt(in VegetationPick pick, uint index)
    {
        if (!pick.Valid || (pick.Manager == null) || !pick.Manager.Has(pick.Owner))
        {
            return null;
        }

        List<PropVegetationLayer>? layers = pick.Manager.Edit(pick.Owner).PropLayers;
        return ((layers == null) || ((int)index >= layers.Count)) ? null : layers[(int)index];
    }

    /// The selected slot exists in the PROP list.
    private bool Paintable(in VegetationPick pick) => LayerAt(pick, m_layer) != null;

    private void BeginStroke(in VegetationPick pick)
    {
        PropVegetationLayer? layer = LayerAt(pick, m_layer);
        if (layer == null)
        {
            return;
        }

        m_stroking = true;
        m_strokeOwner = pick.Owner;
        m_strokeLayer = m_layer;
        m_strokeStamps = 0;
        m_before.Clear();
        m_before.AddRange(layer.Instances);
        ApplyStamp(pick, pick.LocalHit);
        m_lastStampLocal = pick.LocalHit;
    }

    /// Walks stamps from the last one toward the pointer at the stamp spacing, in TERRAIN
    /// LOCAL metres, so a fast drag leaves no gaps.
    private void AdvanceStroke(in VegetationPick pick)
    {
        float spacing = System.Math.Max(m_radius * m_stampSpacing, 1.0e-3f);
        for (int i = 0; i < MaxStampsPerFrame; i++)
        {
            float dx = pick.LocalHit.X - m_lastStampLocal.X;
            float dz = pick.LocalHit.Z - m_lastStampLocal.Z;
            float distance = System.MathF.Sqrt((dx * dx) + (dz * dz));
            if (distance < spacing)
            {
                // No partial stamps.
                break;
            }

            float f = spacing / distance;
            m_lastStampLocal.X += dx * f;
            m_lastStampLocal.Z += dz * f;
            m_lastStampLocal.Y = pick.Heightfield!.GetHeightAt(m_lastStampLocal.X,
                m_lastStampLocal.Z);
            ApplyStamp(pick, m_lastStampLocal);
        }
    }

    private void ApplyStamp(in VegetationPick pick, Float3 localCentre)
    {
        // The pick reads; the stamp writes the component through its manager.
        PropVegetationLayer? layer = EditLayerAt(pick, m_strokeLayer);
        if (layer == null)
        {
            return;
        }

        if (m_erase)
        {
            _ = Scatter.EraseInstancesInDisc(layer.Instances, localCentre.X, localCentre.Z,
                m_radius);
            m_strokeStamps++;
            return;
        }

        BlockedQuery? blocked = BuildBlockedQuery(pick);

        StaticMesh? mesh = layer.Mesh.Get;
        AABB meshBounds = (mesh != null) ? mesh.Bounds : AABB.Empty();
        uint[] seedWords = [m_strokeStamps, m_strokeCount];
        ulong seed = Hashing.HashBytes(MemoryMarshal.AsBytes<uint>(seedWords), 0x5EED);

        m_placed.Clear();
        _ = Scatter.ScatterStamp(seed, pick.Heightfield!, layer.ToScatterLayer(), meshBounds,
            localCentre.X, localCentre.Z, m_radius, m_density, m_strength, m_spacing,
            CollectionsMarshal.AsSpan(layer.Instances), blocked, m_placed);
        layer.Instances.AddRange(m_placed);
        m_strokeStamps++;
    }

    /// Where a prop may not go, in the terrain's LOCAL space, which is the space the scatter
    /// asks about: the override or the scene's physics world, and null when there is neither.
    private BlockedQuery? BuildBlockedQuery(in VegetationPick pick)
    {
        Float4x4 terrainWorld = pick.TerrainWorld;
        if (m_blockedOverride != null)
        {
            // The override speaks WORLD space, as the physics world does.
            Func<Float3, float, bool> query = m_blockedOverride;
            return (local, radius) => query(TransformPoint(local, terrainWorld), radius);
        }

        IPhysicsWorld? world = m_scene?.GetSystem<PhysicsSceneSystem>()?.World;
        if (world == null)
        {
            return null;
        }

        EntityHandle terrain = pick.TerrainEntity;
        EntityHandle owner = pick.Owner;
        List<BodyId> bodies = m_overlapScratch;
        return (local, radius) =>
        {
            QueryShape sphere = new QueryShape
            {
                Kind = ShapeKind.Sphere,
                Radius = radius,
            };

            // Lifted by the radius so the sphere sits ON the ground rather than half buried
            // in the terrain body.
            Float3 centre = TransformPoint(local, terrainWorld)
                + new Float3(0.0f, radius, 0.0f);
            world.ShapeOverlap(sphere, centre, Quaternion.Identity, bodies);
            foreach (BodyId body in bodies)
            {
                EntityHandle e = PhysicsEntityPacking.UnpackEntity(world.UserData(body));

                // The terrain itself is what every prop stands on.
                if ((e != terrain) && (e != owner))
                {
                    return true;
                }
            }

            return false;
        };
    }

    private void EndStroke()
    {
        if (m_stroking)
        {
            TerrainVegetationComponentManager? manager =
                m_scene?.GetSystem<TerrainVegetationComponentManager>();
            List<PropVegetationLayer>? layers =
                ((manager != null) && manager.Has(m_strokeOwner))
                    ? manager.Get(m_strokeOwner).PropLayers
                    : null;
            if ((layers != null) && ((int)m_strokeLayer < layers.Count))
            {
                List<Float4x4> after = layers[(int)m_strokeLayer].Instances;
                bool changed = after.Count != m_before.Count;
                if (!changed && (after.Count != 0))
                {
                    changed = !MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(after))
                        .SequenceEqual(
                            MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(m_before)));
                }

                if (changed)
                {
                    _ = m_commands.Execute(new ScatterStrokeCommand(m_scene, m_strokeOwner,
                        m_strokeLayer, m_before.ToArray(), after.ToArray()));
                }
            }

            m_strokeCount++;
        }

        m_stroking = false;
        m_strokeOwner = default;
        m_before.Clear();
    }

    private void UpdateStatus()
    {
        int radius = (int)(m_radius + 0.5f);
        const string Keys = "(1-9 layer, 0 erase, Shift+wheel size)";

        // The mode AND the layer, so the erase target is never a guess.
        string mode = m_erase ? "ERASE" : "paint";
        m_status = $"Paint Props [{mode} layer {m_layer + 1}]  radius {radius}  {Keys}";
        if (m_erase)
        {
            return;
        }

        // Props would place and nothing would draw, which without saying so reads as a brush
        // that does not work.
        if (!m_layerHasMesh)
        {
            m_status +=
                $"  - layer {m_layer + 1} has no mesh: props place but nothing draws";
        }
    }
}
