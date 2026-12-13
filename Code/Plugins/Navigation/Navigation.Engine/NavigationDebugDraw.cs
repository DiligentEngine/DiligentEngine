using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Render;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Navigation;

/// Drawing what a scene's navigation actually holds.
///
/// It reads the LIVE navmesh rather than anything the bake recorded, transformed by each zone
/// entity's frame, so the overlay shows exactly the surface agents path on at its current
/// placement.
public static class NavigationDebugDraw
{
    private static readonly Color MeshColor = new Color(0.20f, 0.85f, 1.0f, 1.0f);
    private static readonly Color PathColor = new Color(1.0f, 0.85f, 0.20f, 1.0f);

    /// Orange outlines, for a bake's region contours.
    private static readonly Color ContourColor = new Color(1.0f, 0.55f, 0.15f, 1.0f);
    private static readonly Color SpanColor = new Color(0.35f, 0.9f, 0.35f, 1.0f);

    private static readonly string[] States = ["invalid", "walking", "offmesh"];
    private static readonly string[] Targets =
        ["none", "requesting", "valid", "velocity", "failed"];

    public static void Draw(Scene scene, NavigationSceneSettings settings, DebugDraw draw)
    {
        ArgumentNullException.ThrowIfNull(settings);

        DrawMesh(scene, draw);

        if (settings.DebugDrawBakeStages)
        {
            DrawBakeStages(scene, draw);
        }

        if (settings.DebugDrawPaths)
        {
            DrawPaths(scene, draw);
        }
    }

    private static void DrawMesh(Scene scene, DebugDraw draw)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(draw);

        NavMeshZoneComponentManager? zones = scene.GetSystem<NavMeshZoneComponentManager>();
        if (zones == null)
        {
            return;
        }

        List<Float3> triangles = [];
        zones.ForEach((ref NavMeshZoneComponent zone, EntityHandle entity) =>
        {
            NavigationZoneResource? product = zone.Zone.Get;
            if ((product == null) || !product.IsValid)
            {
                return;
            }

            // RIGID, matching the bake and the crowd's placement, so the overlay sits
            // where agents actually walk.
            Float4x4 world = RigidPart(scene.GetWorldMatrix(entity));

            triangles.Clear();
            product.Mesh.DebugTriangles(triangles);

            for (int t = 0; (t + 2) < triangles.Count; t += 3)
            {
                Float3 a = TransformPoint(triangles[t + 0], world);
                Float3 b = TransformPoint(triangles[t + 1], world);
                Float3 c = TransformPoint(triangles[t + 2], world);
                draw.DrawLine(a, b, MeshColor);
                draw.DrawLine(b, c, MeshColor);
                draw.DrawLine(c, a, MeshColor);
            }
        });
    }

    private static void DrawBakeStages(Scene scene, DebugDraw draw)
    {
        NavigationSceneSystem? system = scene.GetSystem<NavigationSceneSystem>();
        if (system == null)
        {
            return;
        }

        NavigationBakeStageCache stages = system.BakeStages;
        if (stages.IsEmpty)
        {
            return;
        }

        // Placed by the zone entity's RIGID frame, which is the frame the bake captured in, so
        // the stages overlay the mesh exactly.
        Float4x4 world = scene.IsValid(stages.ZoneEntity)
            ? RigidPart(scene.GetWorldMatrix(stages.ZoneEntity))
            : Float4x4.Identity();

        for (int i = 0; (i + 1) < stages.ContourLines.Count; i += 2)
        {
            draw.DrawLine(TransformPoint(stages.ContourLines[i], world),
                TransformPoint(stages.ContourLines[i + 1], world), ContourColor);
        }

        // Span top ticks, strided down to a sane budget rather than one per sample.
        int stride = 1 + (stages.WalkableSamples.Count / 20000);
        for (int i = 0; i < stages.WalkableSamples.Count; i += stride)
        {
            Float3 point = TransformPoint(stages.WalkableSamples[i], world);
            draw.DrawLine(point, point + new Float3(0, 0.15f, 0), SpanColor);
        }
    }

    private static void DrawPaths(Scene scene, DebugDraw draw)
    {
        NavAgentComponentManager? agents = scene.GetSystem<NavAgentComponentManager>();
        if (agents == null)
        {
            return;
        }

        agents.ForEach((ref NavAgentComponent agent, EntityHandle entity) =>
        {
            Float3 position = scene.GetWorldPosition(entity);
            if (agent.HasTarget)
            {
                draw.DrawLine(position, agent.Target, PathColor);
            }

            if (!agent.AgentId.IsValid)
            {
                return;
            }

            // The introspection overlay: the crowd's state, the request's stage and the
            // live speed intent, floating above the agent. That is the "why is it not
            // moving" answer at a glance.
            int stateIndex = (int)agent.CrowdState;
            int targetIndex = (int)agent.CrowdTargetState;
            string state = (stateIndex < States.Length) ? States[stateIndex] : States[0];
            string target = (targetIndex < Targets.Length) ? Targets[targetIndex] : Targets[0];
            string label = string.Create(CultureInfo.InvariantCulture,
                $"{state} [{target}] {agent.CrowdDesiredSpeed:0.0}u/s");

            // A failed request reads red at a glance.
            Color color = (agent.CrowdTargetState == NavAgentTargetState.Failed)
                ? new Color(1.0f, 0.35f, 0.30f, 1.0f)
                : PathColor;

            draw.DrawText3D(position + new Float3(0, agent.Height + 0.3f, 0), label, color);
        });
    }
}
