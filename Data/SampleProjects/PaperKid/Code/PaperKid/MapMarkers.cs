using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.GUI;
using Diligent.Engine.Physics;
using Diligent.GUI;
using Diligent.Scenes;
using static Diligent.Core.Math;

/// MapMarkers: on the block's top down camera, which draws the Minimap texture the HUD shows.
/// Places the HUD's markers over that image from world positions: a dot per subscriber (dimmed
/// once it has its paper) and the bike, turned to its heading. The camera is orthographic and
/// looks straight down, so world to map is a scale and an offset: map right is +X, map up is -Z.
public sealed class MapMarkers : EntityBehavior
{
    /// The HUD has this many subscriber dots (map-sub-0 ...).
    private const int Dots = 8;

    private EntityHandle m_bike = EntityHandle.Invalid;

    private float m_span = 84.0f;

    private float m_mapSize = 200.0f;

    private int m_zoneGroup = 2;

    private readonly List<EntityHandle> m_zones = [];

    /// Each dot's state as shown: 1 waiting, 0 delivered, -1 not yet shown.
    private readonly List<int> m_waiting = [];

    private bool m_found;

    public MapMarkers()
    {
        Properties.Bind("bike", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_bike), value => m_bike = value.AsEntity());
        Properties.Bind("span", () => m_span, v => m_span = v);
        Properties.Bind("mapSize", () => m_mapSize, v => m_mapSize = v);
        Properties.Bind("zoneGroup", () => m_zoneGroup, v => m_zoneGroup = v);
    }

    /// The TOP SCREEN FIRST, then anywhere: a HUD just replaced is still in the tree while it
    /// leaves, with the same ids, and would be found first.
    private Node? Find(string id)
    {
        RunGui? gui = FindService<RunGui>();
        Screen? top = gui?.Screens?.Top;
        return top?.FindElement(id) ?? gui?.Find(id);
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        // The zones are static triggers, there once physics has built them, so look once on the
        // first update rather than in OnStart.
        if (!m_found)
        {
            FindZones(scene);
        }

        for (int i = 0; i < m_zones.Count; i++)
        {
            Node? dot = Find("map-sub-" + i.ToString(CultureInfo.InvariantCulture));
            if (dot == null)
            {
                continue;
            }

            EntityHandle marker = scene.FindChildByName(m_zones[i], "Marker");
            int waiting = (marker.IsAssigned && scene.IsActive(marker)) ? 1 : 0;
            if (waiting == m_waiting[i])
            {
                continue;
            }

            // The sheet's 0 until placed, then full or dimmed.
            m_waiting[i] = waiting;
            _ = dot.Animate("opacity", (waiting == 1) ? "1" : "0.3", 0.0f, "linear");
        }

        if (!m_bike.IsAssigned)
        {
            return;
        }

        Node? arrow = Find("map-bike");
        if (arrow == null)
        {
            return;
        }

        // The bike faces its local +Z; on the map that points (x, z) with z down the screen, and a
        // view turns clockwise from up. Set every frame (a tween of no length replaces the last).
        Transform placed = scene.GetLocalTransform(m_bike);
        Float3 facing = RotateVector(placed.Rotation, new Float3(0.0f, 0.0f, 1.0f));
        string turned = At(scene, placed.Position, 10.0f, 16.0f) + " rotate("
            + Number(RadiansToDegrees(Atan2(facing.X, -facing.Z))) + "deg)";
        _ = arrow.Animate("transform", turned, 0.0f, "linear");
        _ = arrow.Animate("opacity", "1", 0.0f, "linear");
    }

    private void FindZones(Scene scene)
    {
        PhysicsSceneSystem? physics = scene.GetSystem<PhysicsSceneSystem>();
        if (physics == null)
        {
            return;
        }

        Float3 centre = scene.GetLocalTransform(Entity).Position;
        List<EntityHandle> zones = [];
        physics.OverlapSphere(new Float3(centre.X, 0.0f, centre.Z), m_span, zones,
            1u << m_zoneGroup);
        if (zones.Count == 0)
        {
            return;
        }

        m_found = true;
        for (int i = 0; (i < zones.Count) && (i < Dots); i++)
        {
            m_zones.Add(zones[i]);
            m_waiting.Add(-1);
            Node? dot = Find("map-sub-" + i.ToString(CultureInfo.InvariantCulture));
            _ = dot?.Animate("transform",
                At(scene, scene.GetWorldPosition(zones[i]), 12.0f, 12.0f), 0.0f, "linear");
        }
    }

    /// The move that centres a marker of the given pixel size on a world position, from the map's
    /// corner (a CSS transform).
    private string At(Scene scene, Float3 world, float width, float height)
    {
        Float3 centre = scene.GetLocalTransform(Entity).Position;
        float u = (((world.X - centre.X) / m_span) + 0.5f) * m_mapSize;
        float v = (((world.Z - centre.Z) / m_span) + 0.5f) * m_mapSize;
        return "translate(" + Number(u - (width * 0.5f)) + "px, "
            + Number(v - (height * 0.5f)) + "px)";
    }

    /// A number in a sheet's own form: the INVARIANT culture, since a machine with a comma for a
    /// decimal point would write a transform the GUI cannot parse.
    private static string Number(float value) =>
        value.ToString("0.###", CultureInfo.InvariantCulture);
}
