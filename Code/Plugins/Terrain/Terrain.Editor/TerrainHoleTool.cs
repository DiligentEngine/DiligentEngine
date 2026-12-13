using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;
using Diligent.Heightfield;
using Diligent.Render;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Shell;

namespace Terrain;

/// The terrain hole brush: Cut removes the surface under the disc and Fill restores it.
///
/// A modal tool beside sculpt and splat. It ray picks the terrain under the cursor into
/// heightfield local space, cuts or fills the samples inside a HARD EDGED disc, and records
/// one region delta undo command per stroke over the hole plane. On save the registered
/// closure writes the grid back to its source asset.
///
/// Its pick takes a cut sample as SURFACE, unlike a gameplay trace, so the brush reaches the
/// hole plane itself: a fill lands inside a cut rather than only from its rim.
///
/// The scene, commands and edit sink are BORROWED from the host; a null sink means no
/// persistence, which is what a test wants.
public sealed class TerrainHoleTool : IViewportTool
{
    public const float MinRadius = 0.5f;
    public const float MaxRadius = 128.0f;

    private readonly Scene? m_scene;
    private readonly EditorCommandStack m_commands;
    private readonly IAssetEditSink? m_assetEdits;

    /// The WHOLE plane at the press, which the region is sliced out of at the release.
    private readonly List<byte> m_before = [];

    private HoleMode m_mode = HoleMode.Cut;

    /// World units.
    private float m_radius = 6.0f;

    private bool m_hasHover;
    private Float3 m_hoverWorld = Float3.Zero;
    private Float3 m_hoverNormal = new Float3(0.0f, 1.0f, 0.0f);

    private bool m_stroking;
    private Ref<Diligent.Heightfield.Heightfield> m_strokeGrid;
    private HeightfieldRegion m_region = new HeightfieldRegion();
    private string m_status = string.Empty;

    public TerrainHoleTool(Scene? scene, EditorCommandStack commands,
        IAssetEditSink? assetEdits)
    {
        m_scene = scene;
        m_commands = commands;
        m_assetEdits = assetEdits;
        UpdateStatus();
    }

    public string Id => "terrain.hole";

    public string DisplayName => "Cut Holes";

    public string Icon => "Editor/Icons/minus.svg";

    public string Category => "Terrain";

    public string StatusText => m_status;

    public string UnavailableReason =>
        "Cut Holes needs a terrain with a heightfield in the scene.";

    public bool IsAvailable => SculptPick.AnyTerrain(m_scene);

    public HoleMode Mode => m_mode;

    public float Radius => m_radius;

    public bool IsStroking => m_stroking;

    public bool HasHover => m_hasHover;

    public void SetMode(HoleMode mode)
    {
        m_mode = mode;
        UpdateStatus();
    }

    public void SetRadius(float radius)
    {
        m_radius = System.Math.Clamp(radius, MinRadius, MaxRadius);
        UpdateStatus();
    }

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
            if (kb.IsKeyPressed(KeyCode.Num1))
            {
                SetMode(HoleMode.Cut);
            }

            if (kb.IsKeyPressed(KeyCode.Num2))
            {
                SetMode(HoleMode.Fill);
            }
        }

        // SHIFT and the wheel resizes the brush; the bare wheel stays the camera's dolly.
        if (input.PointerOver && input.Shift && (input.WheelDelta != 0.0f))
        {
            SetRadius(m_radius * (1.0f + (0.12f * input.WheelDelta)));
        }

        // The brush works ON the hole plane, so its pick takes a cut as surface: fill can land
        // inside a cut rather than only from the rim, and a cut over a cut is consumed.
        SculptPick pick = SculptPick.Resolve(m_scene, input, true);
        if (pick.Valid)
        {
            m_hasHover = true;
            m_hoverWorld = pick.WorldHit;
            m_hoverNormal = pick.WorldNormal;
        }

        bool consumed = m_stroking;

        // Simulate: the collider is shared with the running world, so no edits.
        if (!input.EditingLocked)
        {
            if (!m_stroking && pick.Valid && input.PointerOver && input.LeftPressed)
            {
                BeginStroke(pick);
                consumed = true;
            }
            else if (m_stroking && input.LeftDown && pick.Valid
                && (pick.Grid.Get == m_strokeGrid.Get))
            {
                ApplyDab(pick);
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

        // A HARD edged disc, so one ring and no inner falloff circle: magenta to cut and
        // green to fill.
        Color ring = (m_mode == HoleMode.Cut)
            ? new Color(1.0f, 0.25f, 0.9f, 1.0f)
            : new Color(0.35f, 1.0f, 0.45f, 1.0f);
        drawList.DrawCircleNormal(m_hoverWorld, m_radius, m_hoverNormal, ring, 40, true);
    }

    private void BeginStroke(in SculptPick pick)
    {
        Diligent.Heightfield.Heightfield? grid = pick.Grid.Get;
        if (grid == null)
        {
            return;
        }

        m_stroking = true;
        m_strokeGrid = pick.Grid;
        m_before.Clear();
        m_before.AddRange(grid.Holes);
        m_region = new HeightfieldRegion();
        ApplyDab(pick);
    }

    private void ApplyDab(in SculptPick pick)
    {
        Diligent.Heightfield.Heightfield? grid = m_strokeGrid.Get;
        if (grid == null)
        {
            return;
        }

        HeightfieldRegion region = (m_mode == HoleMode.Cut)
            ? HeightfieldHoles.Cut(grid, pick.LocalX, pick.LocalZ, m_radius)
            : HeightfieldHoles.Fill(grid, pick.LocalX, pick.LocalZ, m_radius);
        if (!region.IsEmpty)
        {
            m_region.Add(region.MinX, region.MinZ);
            m_region.Add(region.MaxX, region.MaxZ);
        }
    }

    private void EndStroke()
    {
        Diligent.Heightfield.Heightfield? grid = m_strokeGrid.Get;
        if (m_stroking && (grid != null) && !m_region.IsEmpty)
        {
            List<byte> before = [];
            List<byte> after = [];
            HoleStrokeCommand.SliceRegion(m_before.ToArray(), grid.Size, m_region, before);
            HoleStrokeCommand.SliceRegion(grid.Holes, grid.Size, m_region, after);

            bool changed = false;
            for (int i = 0; i < before.Count; i++)
            {
                if (before[i] != after[i])
                {
                    changed = true;
                    break;
                }
            }

            // A fill over solid ground, or a cut over a cut, is no command.
            if (changed)
            {
                _ = m_commands.Execute(new HoleStrokeCommand(m_strokeGrid, m_region,
                    before.ToArray(), after.ToArray()));
                if ((m_assetEdits != null) && (m_strokeGrid.Id != Guid.Empty))
                {
                    m_assetEdits.RegisterAssetEdit(m_commands, m_strokeGrid.Id,
                        TerrainPersist.ForHeightfield(grid, m_strokeGrid.Id));
                }
            }
        }

        m_stroking = false;
        m_strokeGrid = default;
        m_before.Clear();
        m_region = new HeightfieldRegion();
    }

    private void UpdateStatus()
    {
        int radius = (int)(m_radius + 0.5f);
        string mode = (m_mode == HoleMode.Cut) ? "CUT" : "FILL";
        m_status = $"Cut Holes [{mode}]  radius {radius}  (1 cut, 2 fill, Shift+wheel size)";
    }
}
