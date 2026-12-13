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

/// The terrain sculpt brush: raise, lower, smooth or flatten the heightfield under the
/// cursor. A press-drag-release is one stroke, one undo step over the touched region, and
/// one registered asset edit persisting the grid back to its source. Keys 1 to 4 pick the
/// mode, Shift and the wheel size the brush, Ctrl+click picks the flatten target.
///
/// The scene, commands and edit sink are BORROWED from the host; a null sink means no
/// persistence, which is what a test wants.
public sealed class TerrainSculptTool : IViewportTool
{
    public const float MinRadius = 0.5f;
    public const float MaxRadius = 128.0f;
    public const float MaxStrength = 50.0f;

    private readonly Scene? m_scene;
    private readonly EditorCommandStack m_commands;
    private readonly IAssetEditSink? m_assetEdits;

    private readonly List<ushort> m_before = [];

    private SculptMode m_mode = SculptMode.Raise;

    /// World units.
    private float m_radius = 6.0f;

    /// World Y units per second at the brush centre.
    private float m_strength = 8.0f;
    private float m_flattenTarget;
    private bool m_hasFlattenTarget;

    private bool m_hasHover;
    private Float3 m_hoverWorld = Float3.Zero;
    private Float3 m_hoverNormal = new Float3(0.0f, 1.0f, 0.0f);

    private bool m_stroking;
    private Ref<Diligent.Heightfield.Heightfield> m_strokeGrid;
    private HeightfieldRegion m_region = new HeightfieldRegion();
    private string m_status = string.Empty;

    public TerrainSculptTool(Scene? scene, EditorCommandStack commands,
        IAssetEditSink? assetEdits)
    {
        m_scene = scene;
        m_commands = commands;
        m_assetEdits = assetEdits;
        UpdateStatus();
    }

    public string Id => "terrain.sculpt";

    public string DisplayName => "Sculpt";

    public string Icon => "Editor/Icons/Types/TerrainComponent.svg";

    public string Category => "Terrain";

    public string StatusText => m_status;

    public SculptMode Mode => m_mode;

    public float Radius => m_radius;

    public float Strength => m_strength;

    public bool IsStroking => m_stroking;

    public bool HasHover => m_hasHover;

    public string UnavailableReason =>
        "Sculpt needs a terrain with a heightfield in the scene.";

    /// Any terrain in the scene with a resolved, non empty heightfield.
    public bool IsAvailable => SculptPick.AnyTerrain(m_scene);

    public void SetMode(SculptMode mode) => m_mode = mode;

    public void SetRadius(float radius) =>
        m_radius = System.Math.Clamp(radius, MinRadius, MaxRadius);

    public void SetStrength(float strength) =>
        m_strength = System.Math.Clamp(strength, 0.0f, MaxStrength);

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
                m_mode = SculptMode.Raise;
            }

            if (kb.IsKeyPressed(KeyCode.Num2))
            {
                m_mode = SculptMode.Lower;
            }

            if (kb.IsKeyPressed(KeyCode.Num3))
            {
                m_mode = SculptMode.Smooth;
            }

            if (kb.IsKeyPressed(KeyCode.Num4))
            {
                m_mode = SculptMode.Flatten;
            }
        }

        // SHIFT and the wheel resizes the brush; the bare wheel stays the camera's dolly.
        if (input.PointerOver && input.Shift && (input.WheelDelta != 0.0f))
        {
            SetRadius(m_radius * (1.0f + (0.12f * input.WheelDelta)));
        }

        SculptPick pick = SculptPick.Resolve(m_scene, input);
        if (pick.Valid)
        {
            m_hasHover = true;
            m_hoverWorld = pick.WorldHit;
            m_hoverNormal = pick.WorldNormal;
        }

        bool consumed = m_stroking;
        if (pick.Valid && input.PointerOver && input.LeftPressed && input.Ctrl)
        {
            m_flattenTarget = pick.LocalY;
            m_hasFlattenTarget = true;
            m_mode = SculptMode.Flatten;
            UpdateStatus();
            return true;
        }

        // Simulate: the collider is shared, so no edits.
        if (!input.EditingLocked)
        {
            if (!m_stroking && pick.Valid && input.PointerOver && input.LeftPressed
                && !input.Ctrl)
            {
                BeginStroke(pick);
                consumed = true;
            }
            else if (m_stroking && input.LeftDown && pick.Valid
                && (pick.Grid.Get == m_strokeGrid.Get))
            {
                ApplyDab(pick, input.DeltaSeconds);
                consumed = true;
            }

            if (m_stroking && (input.LeftReleased || !input.PointerValid))
            {
                EndStroke();
            }
        }
        else if (m_stroking)
        {
            // Simulate started mid stroke: commit what was painted, then stop.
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

        Color ring = (m_mode == SculptMode.Lower)
            ? new Color(1.0f, 0.55f, 0.2f, 1.0f)
            : new Color(0.3f, 0.9f, 1.0f, 1.0f);
        drawList.DrawCircleNormal(m_hoverWorld, m_radius, m_hoverNormal, ring, 40, true);
        drawList.DrawCircleNormal(m_hoverWorld, m_radius * 0.5f, m_hoverNormal,
            new Color(ring.R, ring.G, ring.B, 0.5f), 32, true);
    }

    private void BeginStroke(in SculptPick pick)
    {
        m_stroking = true;
        m_strokeGrid = pick.Grid;
        Diligent.Heightfield.Heightfield? grid = m_strokeGrid.Get;
        m_before.Clear();
        if (grid != null)
        {
            m_before.AddRange(grid.Samples);
        }

        m_region = new HeightfieldRegion();

        // An instant click still deposits one dab.
        ApplyDab(pick, 0.0f);
    }

    private void ApplyDab(in SculptPick pick, float deltaSeconds)
    {
        Diligent.Heightfield.Heightfield? grid = m_strokeGrid.Get;
        if (grid == null)
        {
            return;
        }

        float step = m_strength * ((deltaSeconds > 0.0f) ? deltaSeconds : (1.0f / 60.0f));
        HeightfieldRegion r = m_mode switch
        {
            SculptMode.Raise => HeightfieldSculpt.Raise(grid, pick.LocalX, pick.LocalZ,
                m_radius, step),
            SculptMode.Lower => HeightfieldSculpt.Raise(grid, pick.LocalX, pick.LocalZ,
                m_radius, -step),
            SculptMode.Smooth => HeightfieldSculpt.Smooth(grid, pick.LocalX, pick.LocalZ,
                m_radius, System.Math.Clamp(step * 0.5f, 0.0f, 1.0f)),
            _ => HeightfieldSculpt.Flatten(grid, pick.LocalX, pick.LocalZ, m_radius,
                System.Math.Clamp(step * 0.5f, 0.0f, 1.0f),
                m_hasFlattenTarget ? m_flattenTarget : pick.LocalY),
        };

        if (!r.IsEmpty)
        {
            m_region.Add(r.MinX, r.MinZ);
            m_region.Add(r.MaxX, r.MaxZ);
        }
    }

    private void EndStroke()
    {
        Diligent.Heightfield.Heightfield? grid = m_strokeGrid.Get;
        if (m_stroking && (grid != null) && !m_region.IsEmpty)
        {
            List<ushort> before = [];
            List<ushort> after = [];
            SculptStrokeCommand.SliceRegion(m_before.ToArray(), grid.Size, m_region, before);
            SculptStrokeCommand.SliceRegion(grid.Samples, grid.Size, m_region, after);
            _ = m_commands.Execute(new SculptStrokeCommand(m_strokeGrid, m_region,
                before.ToArray(), after.ToArray()));
            if ((m_assetEdits != null) && (m_strokeGrid.Id != Guid.Empty))
            {
                m_assetEdits.RegisterAssetEdit(m_commands, m_strokeGrid.Id,
                    TerrainPersist.ForHeightfield(grid, m_strokeGrid.Id));
            }
        }

        m_stroking = false;
        m_strokeGrid = default;
        m_before.Clear();
        m_region = new HeightfieldRegion();
    }

    private void UpdateStatus()
    {
        string modeText = m_mode switch
        {
            SculptMode.Raise => "Raise",
            SculptMode.Lower => "Lower",
            SculptMode.Smooth => "Smooth",
            _ => "Flatten",
        };

        m_status = $"Sculpt [{modeText}]  radius {(int)(m_radius + 0.5f)}  "
            + $"strength {(int)(m_strength + 0.5f)}  "
            + "(1-4 mode, Shift+wheel size, Ctrl+click = flatten target)";
    }
}
