using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;
using Diligent.Render;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Shell;

namespace Terrain;

/// The vegetation brush: paints density into one plane of the terrain's mask, erases it
/// back, or smooths a painted edge. Stamps are spaced along the drag by a fraction of the
/// radius, so holding still adds nothing unless airbrush mode is on, which stamps on a time
/// cadence instead. A stroke is one undo step over the plane and one registered asset edit.
/// Keys 1 to 9 pick a plane, 0 the eraser, minus smooth, and Shift and the wheel size the
/// brush.
///
/// Every stamp tells the vegetation manager the footprint it touched, so only the chunks
/// under the brush regrow rather than the whole terrain.
///
/// The scene, commands and edit sink are BORROWED from the host; a null sink means no
/// persistence.
public sealed class VegetationPaintTool : IViewportTool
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

    private readonly List<byte> m_before = [];

    private uint m_plane;
    private bool m_erase;
    private bool m_smooth;
    private bool m_airbrush;

    /// World units.
    private float m_radius = 6.0f;

    /// Density per stamp, nought to one.
    private float m_strength = 1.0f;

    /// Stamp spacing as a fraction of the radius.
    private float m_spacing = 0.25f;

    private bool m_hasHover;
    private Float3 m_hoverWorld = Float3.Zero;
    private Float3 m_hoverNormal = new Float3(0.0f, 1.0f, 0.0f);

    private bool m_stroking;
    private Ref<VegetationMask> m_strokeMask;
    private EntityHandle m_strokeOwner;
    private int m_strokeGridSize;
    private MaskRegion m_region = new MaskRegion();
    private float m_lastStampU;
    private float m_lastStampV;
    private float m_airbrushClock;
    private string m_status = string.Empty;

    public VegetationPaintTool(Scene? scene, EditorCommandStack commands,
        IAssetEditSink? assetEdits)
    {
        m_scene = scene;
        m_commands = commands;
        m_assetEdits = assetEdits;
        UpdateStatus();
    }

    public string Id => "vegetation.paint";

    public string DisplayName => "Paint Vegetation";

    public string Icon => "Editor/Icons/Types/TerrainVegetationComponent.svg";

    public string Category => "Vegetation";

    public string StatusText => m_status;

    public uint Plane => m_plane;

    public bool IsEraser => m_erase;

    public bool IsSmooth => m_smooth;

    public bool IsAirbrush => m_airbrush;

    public float Radius => m_radius;

    public float Strength => m_strength;

    public float Spacing => m_spacing;

    public bool IsStroking => m_stroking;

    public bool HasHover => m_hasHover;

    /// Any terrain in the scene whose vegetation component resolves a non empty mask, and
    /// whose heightfield is what the ray hits.
    public bool IsAvailable => VegetationPick.AnyFootprint(m_scene, true);

    public string UnavailableReason =>
        "Paint Vegetation needs a Terrain Vegetation component with a Mask asset, on a "
        + "terrain (Create, Terrain, Vegetation Mask, then pick it in Mask).";

    /// The mask PLANE the brush works on; a layer with Mask placement names its plane.
    ///
    /// The MODE is a separate choice and STAYS: erasing is per plane, so picking plane two
    /// while erasing erases plane two rather than quietly going back to painting.
    public void SetPlane(uint plane)
    {
        m_plane = System.Math.Min(plane, VegetationMask.MaxPlanes - 1);

        // The status names the plane and the mode at once, without waiting for a frame.
        UpdateStatus();
    }

    public void SetEraser(bool on)
    {
        m_erase = on;
        if (on)
        {
            m_smooth = false;
        }

        UpdateStatus();
    }

    public void SetSmooth(bool on)
    {
        m_smooth = on;
        if (on)
        {
            m_erase = false;
        }

        UpdateStatus();
    }

    public void SetAirbrush(bool on) => m_airbrush = on;

    public void SetRadius(float radius)
    {
        m_radius = System.Math.Clamp(radius, MinRadius, MaxRadius);
        UpdateStatus();
    }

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
            KeyCode[] planeKeys =
            [
                KeyCode.Num1, KeyCode.Num2, KeyCode.Num3, KeyCode.Num4, KeyCode.Num5,
                KeyCode.Num6, KeyCode.Num7, KeyCode.Num8, KeyCode.Num9,
            ];

            for (uint i = 0; i < planeKeys.Length; i++)
            {
                if (kb.IsKeyPressed(planeKeys[i]))
                {
                    SetPlane(i);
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

        VegetationPick pick = VegetationPick.Resolve(m_scene, input.Ray.Origin,
            input.Ray.Direction, true);
        if (pick.Valid)
        {
            m_hasHover = true;
            m_hoverWorld = pick.WorldHit;
            m_hoverNormal = pick.WorldNormal;
        }

        bool consumed = m_stroking;

        // Simulate: the mask feeds the live scatter, so no edits.
        if (!input.EditingLocked)
        {
            if (!m_stroking && pick.Valid && input.PointerOver && input.LeftPressed)
            {
                BeginStroke(pick);
                consumed = true;
            }
            else if (m_stroking && input.LeftDown && pick.Valid
                && (pick.Mask.Get == m_strokeMask.Get))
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

        // A growing green.
        Color ring = new Color(0.45f, 0.85f, 0.35f, 1.0f);
        if (m_smooth)
        {
            ring = new Color(0.55f, 0.75f, 0.95f, 1.0f);
        }
        else if (m_erase)
        {
            ring = new Color(0.95f, 0.6f, 0.35f, 1.0f);
        }

        drawList.DrawCircleNormal(m_hoverWorld, m_radius, m_hoverNormal, ring, 40, true);
        drawList.DrawCircleNormal(m_hoverWorld, m_radius * 0.5f, m_hoverNormal,
            new Color(ring.R, ring.G, ring.B, 0.5f), 32, true);
    }

    private void BeginStroke(in VegetationPick pick)
    {
        VegetationMask? mask = pick.Mask.Get;
        if (mask == null)
        {
            return;
        }

        Span<byte> plane = mask.Plane(m_plane);
        if (plane.IsEmpty)
        {
            // The plane this brush paints is not on this mask.
            return;
        }

        m_stroking = true;
        m_strokeMask = pick.Mask;
        m_strokeOwner = pick.Owner;
        m_strokeGridSize = pick.GridSize;
        m_before.Clear();
        m_before.AddRange(plane);
        m_region = new MaskRegion();
        m_airbrushClock = 0.0f;
        ApplyStamp(pick.UvX, pick.UvY, pick, m_strength);
        m_lastStampU = pick.UvX;
        m_lastStampV = pick.UvY;
    }

    /// Walks stamps from the last one toward the pointer at the spacing, the remainder
    /// carrying to the next frame; airbrush adds time cadence stamps at the pointer.
    private void AdvanceStroke(in VegetationPick pick, float deltaSeconds)
    {
        if (m_strokeMask.Get == null)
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

    private void ApplyStamp(float uvX, float uvY, in VegetationPick pick, float amount)
    {
        VegetationMask? mask = m_strokeMask.Get;
        if (mask == null)
        {
            return;
        }

        float uvRadiusX = m_radius / pick.WorldSizeX;
        float uvRadiusY = m_radius / pick.WorldSizeY;
        float t = System.Math.Clamp(amount, 0.0f, 1.0f);
        float core = 0.5f * t;

        MaskRegion r;
        if (m_smooth)
        {
            r = MaskBrush.Smooth(mask, m_plane, uvX, uvY, uvRadiusX, uvRadiusY, t, core);
        }
        else if (m_erase)
        {
            r = MaskBrush.Erase(mask, m_plane, uvX, uvY, uvRadiusX, uvRadiusY, t, core);
        }
        else
        {
            r = MaskBrush.Paint(mask, m_plane, uvX, uvY, uvRadiusX, uvRadiusY, t, core);
        }

        if (r.IsEmpty)
        {
            return;
        }

        m_region.Add(r.MinX, r.MinY);
        m_region.Add(r.MaxX, r.MaxY);

        // Only the chunks under THIS stamp regrow, rather than the whole terrain.
        NotifyRegion(r);
    }

    /// Maps a mask texel rect onto the terrain's footprint and hands it to the manager.
    private void NotifyRegion(MaskRegion region)
    {
        TerrainVegetationComponentManager? manager =
            m_scene?.GetSystem<TerrainVegetationComponentManager>();
        VegetationMask? mask = m_strokeMask.Get;
        if ((manager == null) || (mask == null) || mask.IsEmpty || region.IsEmpty
            || (m_strokeGridSize <= 1))
        {
            return;
        }

        float w = mask.Width;
        float h = mask.Height;
        manager.InvalidateFootprint(region.MinX / w, region.MinY / h,
            (region.MaxX + 1) / w, (region.MaxY + 1) / h, m_strokeGridSize);
    }

    private void EndStroke()
    {
        VegetationMask? mask = m_strokeMask.Get;
        if (m_stroking && (mask != null) && !m_region.IsEmpty)
        {
            Span<byte> plane = mask.Plane(m_plane);
            if (!plane.IsEmpty)
            {
                List<byte> before = [];
                List<byte> after = [];
                VegetationStrokeCommand.SliceRegion(m_before.ToArray(), mask.Width, m_region,
                    before);
                VegetationStrokeCommand.SliceRegion(plane, mask.Width, m_region, after);

                // Undo and redo re-notify, so the chunks regrow both ways.
                Scene? scene = m_scene;
                int gridSize = m_strokeGridSize;
                Ref<VegetationMask> maskRef = m_strokeMask;
                _ = m_commands.Execute(new VegetationStrokeCommand(m_strokeMask, m_plane,
                    m_region, before.ToArray(), after.ToArray(), region =>
                    {
                        TerrainVegetationComponentManager? manager =
                            scene?.GetSystem<TerrainVegetationComponentManager>();
                        VegetationMask? live = maskRef.Get;
                        if ((manager == null) || (live == null) || live.IsEmpty
                            || (gridSize <= 1))
                        {
                            return;
                        }

                        float w = live.Width;
                        float h = live.Height;
                        manager.InvalidateFootprint(region.MinX / w, region.MinY / h,
                            (region.MaxX + 1) / w, (region.MaxY + 1) / h, gridSize);
                    }));

                if ((m_assetEdits != null) && (m_strokeMask.Id != Guid.Empty))
                {
                    m_assetEdits.RegisterAssetEdit(m_commands, m_strokeMask.Id,
                        VegetationPersist.ForMask(mask, m_strokeMask.Id));
                }
            }
        }

        m_stroking = false;
        m_strokeMask = default;
        m_strokeOwner = default;
        m_strokeGridSize = 0;
        m_before.Clear();
        m_region = new MaskRegion();
    }

    private void UpdateStatus()
    {
        int radius = (int)(m_radius + 0.5f);
        const string Keys = "(1-9 plane, 0 erase, - smooth, Shift+wheel size)";

        // The mode AND the plane, so the erase target is never a guess.
        string mode = m_smooth ? "SMOOTH" : (m_erase ? "ERASE" : "paint");
        m_status =
            $"Paint Vegetation [{mode} plane {m_plane + 1}]  radius {radius}  {Keys}";
    }
}
