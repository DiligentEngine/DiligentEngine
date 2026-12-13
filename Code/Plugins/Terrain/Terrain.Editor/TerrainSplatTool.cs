using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;
using Diligent.Render;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Shell;
using static Diligent.Core.Math;

namespace Terrain;

/// The terrain splat brush: paints a palette layer into the top four weights under the
/// cursor, erases back to the base, or smooths a painted seam. Stamps are spaced along the
/// drag by a fraction of the radius, so holding still adds nothing unless airbrush mode
/// is on, which stamps on a time cadence instead. A stroke is one undo step over both
/// rasters and one registered asset edit. Keys 1 to 9 pick a layer, 0 the eraser, minus
/// smooth, Shift and the wheel size the brush.
///
/// The scene, commands and edit sink are BORROWED from the host; a null sink means no
/// persistence.
public sealed class TerrainSplatTool : IViewportTool
{
    public const float MinRadius = 0.5f;
    public const float MaxRadius = 128.0f;

    /// Teleport guard: alt-tab warps and huge drags.
    private const int MaxStampsPerFrame = 1024;

    /// Seconds per time cadence stamp, twenty a second.
    private const float AirbrushPeriod = 0.05f;

    private readonly Scene? m_scene;
    private readonly EditorCommandStack m_commands;
    private readonly IAssetEditSink? m_assetEdits;

    private readonly List<byte> m_beforeWeights = [];
    private readonly List<byte> m_beforeIndices = [];

    private uint m_paletteIndex;
    private bool m_erase;
    private bool m_smooth;
    private bool m_airbrush;

    /// World units.
    private float m_radius = 6.0f;

    /// Coverage per stamp, zero to one.
    private float m_strength = 1.0f;

    /// Stamp spacing as a fraction of the radius.
    private float m_spacing = 0.25f;

    private bool m_hasHover;
    private Float3 m_hoverWorld = Float3.Zero;
    private Float3 m_hoverNormal = new Float3(0.0f, 1.0f, 0.0f);

    private bool m_stroking;
    private Ref<SplatWeights> m_strokeWeights;
    private SplatRegion m_region = new SplatRegion();
    private float m_lastStampU;
    private float m_lastStampV;
    private float m_airbrushClock;
    private string m_status = string.Empty;

    public TerrainSplatTool(Scene? scene, EditorCommandStack commands,
        IAssetEditSink? assetEdits)
    {
        m_scene = scene;
        m_commands = commands;
        m_assetEdits = assetEdits;
        UpdateStatus();
    }

    public string Id => "terrain.splat";

    public string DisplayName => "Paint Layers";

    public string Icon => "Editor/Icons/texture.svg";

    public string Category => "Terrain";

    public string StatusText => m_status;

    public uint PaletteIndex => m_paletteIndex;

    public bool IsEraser => m_erase;

    public bool IsSmooth => m_smooth;

    public bool IsAirbrush => m_airbrush;

    public float Radius => m_radius;

    public float Strength => m_strength;

    public float Spacing => m_spacing;

    public bool IsStroking => m_stroking;

    public bool HasHover => m_hasHover;

    public string UnavailableReason =>
        "Paint Layers needs a terrain whose splatmap and heightfield resolve.";

    /// Any terrain in the scene with resolved, non empty weights AND heightfield: the
    /// heightfield is what the ray hits.
    public bool IsAvailable
    {
        get
        {
            TerrainComponentManager? manager = m_scene?.GetSystem<TerrainComponentManager>();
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

                TerrainResource? res = component.Terrain.Get;
                SplatWeights? weights = res?.Weights.Get;
                Diligent.Heightfield.Heightfield? grid = res?.Heightfield.Get;
                if ((weights != null) && !weights.IsEmpty && (grid != null) && !grid.IsEmpty)
                {
                    any = true;
                }
            });

            return any;
        }
    }

    /// A hue per palette layer, spread round the wheel so neighbouring layers differ.
    public static Color LayerRingColor(uint paletteIndex)
    {
        float hue = ((paletteIndex * 47u) % 360u) / 360.0f;
        float h6 = hue * 6.0f;
        float x = 1.0f - System.MathF.Abs(h6 - (2 * ((int)h6 / 2)) - 1.0f);
        float[][] comp =
        [
            [1.0f, x, 0.0f],
            [x, 1.0f, 0.0f],
            [0.0f, 1.0f, x],
        ];

        int seg = System.Math.Min((int)h6 / 2, 2);
        return new Color(0.3f + (0.7f * comp[seg][0]), 0.3f + (0.7f * comp[seg][1]),
            0.3f + (0.7f * comp[seg][2]), 1.0f);
    }

    /// Picking a layer leaves eraser and smooth mode; the palette is unbounded up to what
    /// an eight bit index holds.
    public void SetPaletteIndex(uint index)
    {
        m_paletteIndex = System.Math.Min(index, 255u);
        m_erase = false;
        m_smooth = false;
    }

    public void SetEraser(bool erase)
    {
        m_erase = erase;
        if (erase)
        {
            m_smooth = false;
        }
    }

    public void SetSmooth(bool smooth)
    {
        m_smooth = smooth;
        if (smooth)
        {
            m_erase = false;
        }
    }

    public void SetAirbrush(bool airbrush) => m_airbrush = airbrush;

    public void SetRadius(float radius) =>
        m_radius = System.Math.Clamp(radius, MinRadius, MaxRadius);

    public void SetStrength(float strength) =>
        m_strength = System.Math.Clamp(strength, 0.0f, 1.0f);

    public void SetSpacing(float spacing) =>
        m_spacing = System.Math.Clamp(spacing, 0.05f, 1.0f);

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
                    SetPaletteIndex(i);
                }
            }

            if (kb.IsKeyPressed(KeyCode.Num0))
            {
                SetEraser(true);
            }

            if (kb.IsKeyPressed(KeyCode.Minus))
            {
                SetSmooth(true);
            }
        }

        // SHIFT and the wheel resizes the brush; the bare wheel stays the camera's dolly.
        if (input.PointerOver && input.Shift && (input.WheelDelta != 0.0f))
        {
            SetRadius(m_radius * (1.0f + (0.12f * input.WheelDelta)));
        }

        SplatPick pick = ResolvePick(input);
        if (pick.Valid)
        {
            m_hasHover = true;
            m_hoverWorld = pick.WorldHit;
            m_hoverNormal = pick.WorldNormal;
        }

        bool consumed = m_stroking;

        // Simulate: the splatmap feeds the live material, so no edits.
        if (!input.EditingLocked)
        {
            if (!m_stroking && pick.Valid && input.PointerOver && input.LeftPressed)
            {
                BeginStroke(pick);
                consumed = true;
            }
            else if (m_stroking && input.LeftDown && pick.Valid
                && (pick.Weights.Get == m_strokeWeights.Get))
            {
                AdvanceStroke(pick, input.DeltaSeconds);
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

        Color ring = new Color(0.95f, 0.95f, 0.95f, 1.0f);
        if (m_smooth)
        {
            ring = new Color(0.55f, 0.75f, 0.95f, 1.0f);
        }
        else if (!m_erase)
        {
            ring = LayerRingColor(m_paletteIndex);
        }

        drawList.DrawCircleNormal(m_hoverWorld, m_radius, m_hoverNormal, ring, 40, true);
        drawList.DrawCircleNormal(m_hoverWorld, m_radius * 0.5f, m_hoverNormal,
            new Color(ring.R, ring.G, ring.B, 0.5f), 32, true);
    }

    /// The nearest terrain the ray hits, as a raster UV.
    private SplatPick ResolvePick(in ViewportToolInput input)
    {
        SplatPick best = new SplatPick();
        TerrainComponentManager? manager = m_scene?.GetSystem<TerrainComponentManager>();
        if (manager == null)
        {
            return best;
        }

        Float3 rayOrigin = input.Ray.Origin;
        Float3 rayDirection = input.Ray.Direction;
        float bestDistance = float.MaxValue;
        manager.ForEach((ref TerrainComponent component, EntityHandle owner) =>
        {
            TerrainResource? res = component.Terrain.Get;
            SplatWeights? weights = res?.Weights.Get;
            Diligent.Heightfield.Heightfield? grid = res?.Heightfield.Get;
            if ((weights == null) || weights.IsEmpty || (grid == null) || grid.IsEmpty)
            {
                return;
            }

            Float4x4 world = m_scene!.GetWorldMatrix(owner);
            Float4x4 inv = Inverse(world);
            Float3 localOrigin = TransformPoint(rayOrigin, inv);
            Float3 localDir = TransformDirection(rayDirection, inv);
            if (!grid.QueryRay(localOrigin, localDir, out float t))
            {
                return;
            }

            Float3 localHit = localOrigin + (Normalized(localDir) * t);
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
            best.Weights = res!.Weights;
            best.UvX = (localHit.X / sizeX) + 0.5f;
            best.UvY = (localHit.Z / sizeY) + 0.5f;
            best.WorldSizeX = sizeX;
            best.WorldSizeY = sizeY;
            best.WorldHit = worldHit;
            best.WorldNormal = Normalized(TransformDirection(
                grid.GetNormalAt(localHit.X, localHit.Z), world));
            best.Valid = true;
        });

        return best;
    }

    private void BeginStroke(in SplatPick pick)
    {
        m_stroking = true;
        m_strokeWeights = pick.Weights;
        SplatWeights? weights = m_strokeWeights.Get;
        m_beforeWeights.Clear();
        m_beforeIndices.Clear();
        if (weights != null)
        {
            m_beforeWeights.AddRange(weights.Weights);
            m_beforeIndices.AddRange(weights.Indices);
        }

        m_region = new SplatRegion();
        m_airbrushClock = 0.0f;
        ApplyStamp(pick.UvX, pick.UvY, pick, m_strength);
        m_lastStampU = pick.UvX;
        m_lastStampV = pick.UvY;
    }

    /// Walks stamps from the last one toward the pointer at the spacing, the remainder
    /// carrying to the next frame; airbrush adds time cadence stamps at the pointer.
    private void AdvanceStroke(in SplatPick pick, float deltaSeconds)
    {
        if (m_strokeWeights.Get == null)
        {
            return;
        }

        float spacing = System.Math.Max(m_radius * m_spacing, 1e-4f);
        for (int i = 0; i < MaxStampsPerFrame; i++)
        {
            float dxWorld = (pick.UvX - m_lastStampU) * pick.WorldSizeX;
            float dyWorld = (pick.UvY - m_lastStampV) * pick.WorldSizeY;
            float distance = System.MathF.Sqrt((dxWorld * dxWorld) + (dyWorld * dyWorld));
            if (distance < spacing)
            {
                // No partial stamps.
                break;
            }

            float f = spacing / distance;
            m_lastStampU += (pick.UvX - m_lastStampU) * f;
            m_lastStampV += (pick.UvY - m_lastStampV) * f;
            ApplyStamp(m_lastStampU, m_lastStampV, pick, m_strength);
        }

        if (m_airbrush)
        {
            m_airbrushClock += System.Math.Max(deltaSeconds, 0.0f);
            for (int i = 0; (m_airbrushClock >= AirbrushPeriod) && (i < MaxStampsPerFrame); i++)
            {
                m_airbrushClock -= AirbrushPeriod;
                ApplyStamp(pick.UvX, pick.UvY, pick, m_strength * AirbrushPeriod);
            }
        }
    }

    private void ApplyStamp(float uvX, float uvY, in SplatPick pick, float amount)
    {
        SplatWeights? weights = m_strokeWeights.Get;
        if (weights == null)
        {
            return;
        }

        float uvRadiusX = m_radius / pick.WorldSizeX;
        float uvRadiusY = m_radius / pick.WorldSizeY;
        float t = System.Math.Clamp(amount, 0.0f, 1.0f);
        float core = 0.5f * t;
        SplatRegion r;
        if (m_smooth)
        {
            r = SplatBrush.Smooth(weights, uvX, uvY, uvRadiusX, uvRadiusY, t, core);
        }
        else if (m_erase)
        {
            r = SplatBrush.Erase(weights, uvX, uvY, uvRadiusX, uvRadiusY, t, core);
        }
        else
        {
            r = SplatBrush.Paint(weights, uvX, uvY, uvRadiusX, uvRadiusY, m_paletteIndex, t,
                core);
        }

        if (!r.IsEmpty)
        {
            m_region.Add(r.MinX, r.MinY);
            m_region.Add(r.MaxX, r.MaxY);
        }
    }

    private void EndStroke()
    {
        SplatWeights? weights = m_strokeWeights.Get;
        if (m_stroking && (weights != null) && !m_region.IsEmpty)
        {
            int rasterW = weights.Width;
            List<byte> beforeW = [];
            List<byte> afterW = [];
            List<byte> beforeI = [];
            List<byte> afterI = [];
            SplatStrokeCommand.SliceRegion(m_beforeWeights.ToArray(), rasterW, m_region,
                beforeW);
            SplatStrokeCommand.SliceRegion(weights.Weights, rasterW, m_region, afterW);
            SplatStrokeCommand.SliceRegion(m_beforeIndices.ToArray(), rasterW, m_region,
                beforeI);
            SplatStrokeCommand.SliceRegion(weights.Indices, rasterW, m_region, afterI);
            _ = m_commands.Execute(new SplatStrokeCommand(m_strokeWeights, m_region,
                beforeW.ToArray(), afterW.ToArray(), beforeI.ToArray(), afterI.ToArray()));
            if ((m_assetEdits != null) && (m_strokeWeights.Id != Guid.Empty))
            {
                m_assetEdits.RegisterAssetEdit(m_commands, m_strokeWeights.Id,
                    TerrainPersist.ForSplat(weights, m_strokeWeights.Id));
            }
        }

        m_stroking = false;
        m_strokeWeights = default;
        m_beforeWeights.Clear();
        m_beforeIndices.Clear();
        m_region = new SplatRegion();
    }

    private void UpdateStatus()
    {
        int radius = (int)(m_radius + 0.5f);
        const string Keys = "(1-9 layer, 0 eraser, - smooth, Shift+wheel size)";
        if (m_smooth)
        {
            m_status = $"Paint Layers [SMOOTH]  radius {radius}  {Keys}";
        }
        else if (m_erase)
        {
            m_status = $"Paint Layers [ERASER]  radius {radius}  {Keys}";
        }
        else
        {
            m_status = $"Paint Layers [layer {m_paletteIndex + 1}]  radius {radius}  {Keys}";
        }
    }
}
