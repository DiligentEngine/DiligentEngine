using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Diligent.Core.IO;
using System.Text;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.Serialization.Serializing;

namespace Navigation.Tests;

/// A baked zone and an agent inside a live scene: the scene start loads the zone and registers
/// the agent, and the tick steers it and writes the steered position back.
///
/// The Beef held a NavAgentComponent* across the updates; a C# component is reached by `ref`
/// through its manager each time instead, so the helpers below take the scene and the entity.
public class NavigationSceneTests
{
    /// Twelve seconds at thirty hertz, which is ample to cross the test zone.
    private const int CrossingSteps = 360;
    private const float Step = 1.0f / 30.0f;

    /// The plain crossing: an agent that moves its entity walks the zone and reports arrival.
    [Fact]
    public void AMovingAgentNavigatesAcrossItsZone()
    {
        using NavigationSceneFixture fixture =
            new NavigationSceneFixture("scratch_navscene_db");
        Guid zoneId = fixture.CookGroundZone("zone");

        using Scene scene = new Scene("nav");
        NavigationScene.AddNavigationSceneManagers(scene);

        // The scene system carries the debug settings block, off by default.
        NavigationSceneSystem? system = scene.GetSystem<NavigationSceneSystem>();
        Assert.NotNull(system);
        Assert.NotNull(system!.SettingsType);
        Assert.False(system.NavigationSettings.DebugDraw);
        system.NavigationSettings.DebugDraw = true;
        Assert.True(system.NavigationSettings.DebugDraw);

        EntityHandle zoneEntity = scene.CreateEntity("zone");
        AddGroundZone(scene, fixture, zoneEntity, zoneId);
        Assert.NotNull(Zones(scene).Get(zoneEntity).Zone.Get);
        Assert.True(Zones(scene).Get(zoneEntity).Zone.Get!.IsValid);

        EntityHandle agentEntity = scene.CreateEntity("agent");
        scene.SetLocalPosition(agentEntity, new Float3(-5, 0, 0));
        _ = Agents(scene).Add(agentEntity);

        scene.UpdateTransforms();
        scene.Start();
        scene.SetSimulationEnabled(true);

        // Registered with the zone and given a crowd slot.
        Assert.True(Agents(scene).Get(agentEntity).ZoneIndex >= 0);
        Assert.True(Agents(scene).Get(agentEntity).AgentId.IsValid);

        Agents(scene).Edit(agentEntity).Navigate(new Float3(5, 0, 0));
        Assert.False(Agents(scene).Get(agentEntity).Finished);

        Float3 start = scene.GetWorldPosition(agentEntity);
        Run(scene, CrossingSteps, agentEntity);

        Float3 end = scene.GetWorldPosition(agentEntity);
        Assert.True(Agents(scene).Get(agentEntity).Finished);

        // It actually crossed the zone, and ended near the target.
        Assert.True(end.X > start.X + 5.0f);
        Assert.True(System.Math.Abs(end.X - 5.0f) < 1.5f);
        Assert.True(Agents(scene).Get(agentEntity).RemainingDistance < 1.0f);

        scene.SetSimulationEnabled(false);
        scene.Stop();
    }

    /// A zone re-baked while the scene runs (the editor cooks the new navmesh and reloads it
    /// under a playing scene): the crowd was built over the old navmesh, which the reload parks
    /// and then frees. The zone rebuilds its crowd over the new one and its agent carries on to
    /// where it was going. It used to keep stepping the old crowd over the freed navmesh (an
    /// editor crash; ASan reports the use after free here without the rebuild).
    [Fact]
    public void AZonesNavmeshReloadedMidRunCarriesItsAgentOnOverTheNewOne()
    {
        using NavigationSceneFixture fixture =
            new NavigationSceneFixture("scratch_navreload_db");
        Guid zoneId = fixture.CookGroundZone("zone");

        using Scene scene = new Scene("nav");
        NavigationScene.AddNavigationSceneManagers(scene);
        EntityHandle zoneEntity = scene.CreateEntity("zone");
        AddGroundZone(scene, fixture, zoneEntity, zoneId);
        Assert.NotNull(Zones(scene).Get(zoneEntity).Zone.Get);

        EntityHandle agentEntity = scene.CreateEntity("agent");
        scene.SetLocalPosition(agentEntity, new Float3(-5, 0, 0));
        _ = Agents(scene).Add(agentEntity);
        scene.UpdateTransforms();
        scene.Start();
        scene.SetSimulationEnabled(true);
        Assert.True(Agents(scene).Get(agentEntity).AgentId.IsValid);

        // Part of the way.
        Agents(scene).Edit(agentEntity).Navigate(new Float3(5, 0, 0));
        Run(scene, 45);
        float midway = scene.GetWorldPosition(agentEntity).X;
        Assert.True(midway > -4.0f, $"it set off, at {midway}");
        Assert.False(Agents(scene).Get(agentEntity).Finished);

        // Re-baked bigger and reloaded; the old navmesh parked, then freed for good, all before
        // the scene steps again.
        NavigationZoneResource? before = Zones(scene).Get(zoneEntity).Zone.Get;
        fixture.WriteGroundZone(zoneId, 12.0f);
        fixture.Manager.Reload(zoneId);
        Assert.NotNull(Zones(scene).Get(zoneEntity).Zone.Get);
        Assert.False(ReferenceEquals(Zones(scene).Get(zoneEntity).Zone.Get, before),
            "a new product");
        for (int frame = 0; frame < 16; ++frame)
        {
            fixture.Manager.CollectGarbage();
        }

        Run(scene, CrossingSteps, agentEntity);
        Float3 end = scene.GetWorldPosition(agentEntity);
        Assert.True(Agents(scene).Get(agentEntity).Finished, "it arrived");
        Assert.True(System.Math.Abs(end.X - 5.0f) < 1.5f,
            $"where it was going, at {end.X}");
        Assert.True(end.X > midway, "from where it had got to");

        scene.SetSimulationEnabled(false);
        scene.Stop();
    }

    /// The bake and the runtime both use the scale free frame, so a zone on a SCALED entity
    /// behaves exactly as an unscaled one: the navmesh's world unit geometry is PLACED, never
    /// warped.
    [Fact]
    public void AScaledZoneEntityPlacesTheNavmeshRigidly()
    {
        using NavigationSceneFixture fixture =
            new NavigationSceneFixture("scratch_navscene_scaled_db");
        Guid zoneId = fixture.CookGroundZone("zone");

        using Scene scene = new Scene("nav-scaled");
        NavigationScene.AddNavigationSceneManagers(scene);

        EntityHandle zoneEntity = scene.CreateEntity("zone");

        // The desynchronising scale, before the rigid frame.
        Transform scaled = new Transform
        {
            Scale = new Float3(2.0f, 2.0f, 2.0f),
        };
        scene.SetLocalTransform(zoneEntity, scaled);

        AddGroundZone(scene, fixture, zoneEntity, zoneId);
        Assert.NotNull(Zones(scene).Get(zoneEntity).Zone.Get);
        Assert.True(Zones(scene).Get(zoneEntity).Zone.Get!.IsValid);

        EntityHandle agentEntity = scene.CreateEntity("agent");
        scene.SetLocalPosition(agentEntity, new Float3(-5, 0, 0));
        _ = Agents(scene).Add(agentEntity);

        scene.UpdateTransforms();
        scene.Start();
        scene.SetSimulationEnabled(true);

        // The scaled zone still loaded, because the frame dropped the scale.
        Assert.True(Agents(scene).Get(agentEntity).ZoneIndex >= 0);

        Agents(scene).Edit(agentEntity).Navigate(new Float3(5, 0, 0));
        Run(scene, CrossingSteps, agentEntity);

        Float3 end = scene.GetWorldPosition(agentEntity);
        Assert.True(Agents(scene).Get(agentEntity).Finished);

        // The same arrival as the unscaled zone, and ON the ground rather than floated or
        // sunk.
        Assert.True(System.Math.Abs(end.X - 5.0f) < 1.5f);
        Assert.True(System.Math.Abs(end.Y) < 0.5f);

        scene.SetSimulationEnabled(false);
        scene.Stop();
    }

    /// A per agent speed applies LIVE, and an arrival radius parks the agent on the ring
    /// rather than on the point.
    [Fact]
    public void SpeedAppliesLiveAndAnArrivalRadiusStopsShort()
    {
        using NavigationSceneFixture fixture = new NavigationSceneFixture("scratch_navspeed_db");
        Guid zoneId = fixture.CookGroundZone("zone");

        using Scene scene = new Scene("nav");
        NavigationScene.AddNavigationSceneManagers(scene);

        EntityHandle zoneEntity = scene.CreateEntity("zone");
        AddGroundZone(scene, fixture, zoneEntity, zoneId);
        Assert.NotNull(Zones(scene).Get(zoneEntity).Zone.Get);

        // The SLOW agent: a lower speed covers less ground in the same steps.
        EntityHandle slowEntity = scene.CreateEntity("slow");
        scene.SetLocalPosition(slowEntity, new Float3(-5, 0, -2));
        _ = Agents(scene).Add(slowEntity);

        // The ARRIVING agent: a stop distance parks it on the ring.
        EntityHandle arriveEntity = scene.CreateEntity("arrive");
        scene.SetLocalPosition(arriveEntity, new Float3(-5, 0, 2));
        _ = Agents(scene).Add(arriveEntity);

        scene.UpdateTransforms();
        scene.Start();
        scene.SetSimulationEnabled(true);
        Assert.True(Agents(scene).Get(slowEntity).AgentId.IsValid);
        Assert.True(Agents(scene).Get(arriveEntity).AgentId.IsValid);

        // A live change: the tick pushes it into the crowd.
        Agents(scene).Edit(slowEntity).MaxSpeed = 0.8f;
        Agents(scene).Edit(slowEntity).Navigate(new Float3(5, 0, -2));
        Agents(scene).Edit(arriveEntity).NavigateAt(new Float3(5, 0, 2), 3.5f, 2.5f);

        // Three seconds.
        Run(scene, 90);

        // Three seconds at eight tenths of a unit a second cannot cross ten units, while the
        // default agent with a ring of two and a half has already parked.
        Float3 slowPosition = scene.GetWorldPosition(slowEntity);
        Assert.False(Agents(scene).Get(slowEntity).Finished);
        Assert.True(slowPosition.X < 0.0f);
        Assert.True(slowPosition.X > -4.5f);

        Assert.True(Agents(scene).Get(arriveEntity).Finished);
        Float3 arrivePosition = scene.GetWorldPosition(arriveEntity);
        float dx = arrivePosition.X - 5.0f;
        float dz = arrivePosition.Z - 2.0f;
        float distance = MathF.Sqrt((dx * dx) + (dz * dz));

        // Parked ON the ring, not on the point.
        Assert.True(distance > 1.2f);
        Assert.True(distance < 3.5f);
        Assert.True(Agents(scene).Get(arriveEntity).RemainingDistance > 1.2f);

        // The introspection cache: the moving agent reads as walking on a valid request with a
        // live speed intent, and the parked one has released its target.
        Assert.Equal(NavAgentCrowdState.Walking, Agents(scene).Get(slowEntity).CrowdState);
        Assert.Equal(NavAgentTargetState.Valid,
            Agents(scene).Get(slowEntity).CrowdTargetState);
        Assert.True(Agents(scene).Get(slowEntity).CrowdDesiredSpeed > 0.0f);

        // Capped by the per agent speed.
        Assert.True(Agents(scene).Get(slowEntity).CrowdDesiredSpeed < 1.0f);
        Assert.Equal(NavAgentCrowdState.Walking, Agents(scene).Get(arriveEntity).CrowdState);

        // The arrival cleared it.
        Assert.Equal(NavAgentTargetState.None,
            Agents(scene).Get(arriveEntity).CrowdTargetState);

        // Raising the speed mid run applies live, so it now finishes the crossing.
        Agents(scene).Edit(slowEntity).MaxSpeed = 6.0f;
        Run(scene, 240, slowEntity);
        Assert.True(Agents(scene).Get(slowEntity).Finished);

        scene.SetSimulationEnabled(false);
        scene.Stop();
    }

    /// An agent that cannot join the navmesh, and a zone with no usable navmesh, say so: an
    /// agent that never moves is otherwise a mystery.
    [Fact]
    public void AnAgentOrAZoneThatCannotNavigateSaysSo()
    {
        using NavigationSceneFixture fixture =
            new NavigationSceneFixture("scratch_navscene_warn_db");
        Guid zoneId = fixture.CookGroundZone("zone");

        using LogCapture capture = new LogCapture();

        using Scene scene = new Scene("nav");
        NavigationScene.AddNavigationSceneManagers(scene);

        // A baked zone over a 20 m ground, its box reaching 15 m.
        EntityHandle baked = scene.CreateEntity("baked");
        AddGroundZone(scene, fixture, baked, zoneId);

        // A zone with no asset, far away.
        EntityHandle empty = scene.CreateEntity("empty");
        scene.SetLocalPosition(empty, new Float3(100, 0, 0));
        Zones(scene).Add(empty).Extents = new Float3(5, 5, 5);

        // On the ground (fine), inside the box off the ground, in the empty zone, and nowhere.
        EntityHandle fine = scene.CreateEntity("fine");
        _ = Agents(scene).Add(fine);
        EntityHandle offMesh = scene.CreateEntity("offMesh");
        scene.SetLocalPosition(offMesh, new Float3(13, 0, 13));
        _ = Agents(scene).Add(offMesh);
        EntityHandle inEmpty = scene.CreateEntity("inEmpty");
        scene.SetLocalPosition(inEmpty, new Float3(100, 0, 0));
        _ = Agents(scene).Add(inEmpty);
        EntityHandle lost = scene.CreateEntity("lost");
        scene.SetLocalPosition(lost, new Float3(-300, 0, 0));
        _ = Agents(scene).Add(lost);

        scene.UpdateTransforms();
        scene.Start();

        Assert.True(capture.Has("navigation zone 'empty' has no usable navmesh"),
            "the empty zone says so");
        Assert.True(capture.Has("agent 'offMesh'")
            && capture.Has("found no navmesh where it stands"),
            "the agent off the ground says so");
        Assert.True(capture.Has("agent 'inEmpty'") && capture.Has("agent 'lost'"),
            "the agents in no usable zone say so");
        Assert.True(!capture.Has("'fine'") && !capture.Has("'baked'"),
            "what works says nothing");
    }

    /// A zone's MaxAgents is how many agents its crowd moves: past the old fixed 128 for a
    /// large crowd, and only what it was given for a small zone.
    [Fact]
    public void AZonesMaxAgentsIsHowManyAgentsItsCrowdMoves()
    {
        using NavigationSceneFixture fixture = new NavigationSceneFixture("scratch_navmax_db");
        Diligent.Content.Instance? instance = fixture.Database.RootGroup.CreateInstance("zone",
            "Navigation.NavigationZoneSource");
        Assert.NotNull(instance);
        Guid zoneId = instance!.Id;
        fixture.WriteGroundZone(zoneId, 30.0f);

        // A large crowd: past the old fixed 128.
        Assert.Equal(150, Joined(fixture, zoneId, 200, 150));

        // A small zone takes only what it was given.
        Assert.Equal(3, Joined(fixture, zoneId, 3, 5));
    }

    /// A version 1 zone record (no agent limit) reads, leaving the limit as it was.
    [Fact]
    public void AVersionOneZoneRecordReadsWithTheDefaultAgentLimit()
    {
        Diligent.Core.IO.MemoryStream stream = new Diligent.Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            // The version 1 fields, by hand: the extents, the bake profile and the zone.
            Float3 extents = new Float3(20, 10, 20);
            writer.Key("extents");
            Serializing.Serialize(writer, ref extents);
            foreach (float value in new[] { 0.3f, 0.2f, 0.6f, 2.0f, 0.9f, 45.0f })
            {
                float v = value;
                SerializeValue(writer, "f", ref v);
            }

            Guid id = Guid.Empty;
            SerializeValue(writer, "zone", ref id);
            uint trailingWritten = 77u;
            SerializeValue(writer, "trailing", ref trailingWritten);
            Assert.True(writer.IsOk);
        }

        _ = stream.Seek(0, SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        reader.PushVersionScope([new SerializedDataVersion(TypeId.Of("navigation.Zone"), 1)]);
        NavMeshZoneComponent zone = new NavMeshZoneComponent
        {
            MaxAgents = 7,
        };
        zone.Serialize(reader);
        uint trailing = 0;
        SerializeValue(reader, "trailing", ref trailing);
        reader.PopVersionScope();
        Assert.True(reader.IsOk);
        Assert.Equal(7, zone.MaxAgents);
        Assert.True(System.Math.Abs(zone.AgentRadius - 0.6f) < 1e-4f);

        // Nothing past the version 1 fields was consumed.
        Assert.Equal(77u, trailing);
    }

    /// A warp puts the agent somewhere else at once (a respawn): moving its entity alone is
    /// undone, as the crowd owns the position. Warped mid walk, it stops where it lands, and
    /// walks on from there.
    [Fact]
    public void AWarpedAgentIsWhereItWasSentAndWalksOnFromThere()
    {
        using NavigationSceneFixture fixture = new NavigationSceneFixture("scratch_navwarp_db");
        Guid zoneId = fixture.CookGroundZone("zone");

        using Scene scene = new Scene("nav");
        NavigationScene.AddNavigationSceneManagers(scene);
        EntityHandle zoneEntity = scene.CreateEntity("zone");

        // One slot: the warp gives its slot back before it takes one, so even the agent of a
        // full crowd warps.
        AddGroundZone(scene, fixture, zoneEntity, zoneId, maxAgents: 1);

        EntityHandle agentEntity = scene.CreateEntity("agent");
        scene.SetLocalPosition(agentEntity, new Float3(-5, 0, 0));
        _ = Agents(scene).Add(agentEntity);
        scene.UpdateTransforms();
        scene.Start();
        scene.SetSimulationEnabled(true);
        Assert.True(Agents(scene).Get(agentEntity).AgentId.IsValid);

        // Walking east, it is warped to the far corner: there next tick, stopped.
        Agents(scene).Edit(agentEntity).Navigate(new Float3(5, 0, 0));
        Run(scene, 10);
        Agents(scene).Edit(agentEntity).Warp(new Float3(6, 0, 6));
        scene.Update(Step);
        Float3 at = scene.GetWorldPosition(agentEntity);
        Assert.True((System.Math.Abs(at.X - 6.0f) < 0.3f)
            && (System.Math.Abs(at.Z - 6.0f) < 0.3f), $"warped to ({at.X}, {at.Z})");
        Assert.True(Agents(scene).Get(agentEntity).Finished);

        // And it stays there: the crowd holds it where it was sent, not where it was.
        Run(scene, 15);
        at = scene.GetWorldPosition(agentEntity);
        Assert.True((System.Math.Abs(at.X - 6.0f) < 0.3f)
            && (System.Math.Abs(at.Z - 6.0f) < 0.3f), $"held at ({at.X}, {at.Z})");

        // From there it walks on to a new target.
        Agents(scene).Edit(agentEntity).Navigate(new Float3(6, 0, -6));
        Run(scene, CrossingSteps, agentEntity);
        at = scene.GetWorldPosition(agentEntity);
        Assert.True(Agents(scene).Get(agentEntity).Finished);
        Assert.True(System.Math.Abs(at.Z + 6.0f) < 1.5f, $"walked on to z {at.Z}");

        scene.SetSimulationEnabled(false);
        scene.Stop();
    }

    /// Move(vx, vz): an agent driven by a velocity (a player's stick) instead of to a point. No
    /// path is planned, so it starts the frame it is asked, keeps the speed asked, and stands on
    /// a nought velocity.
    [Fact]
    public void AnAgentMovedByAVelocityGoesAtOnceAtThatSpeed()
    {
        using NavigationSceneFixture fixture = new NavigationSceneFixture("scratch_navmove_db");
        Guid zoneId = fixture.CookGroundZone("zone");
        using Scene scene = new Scene("nav");
        EntityHandle agentEntity = StartWithAgent(scene, fixture, zoneId);
        Agents(scene).Edit(agentEntity).MaxSpeed = 3.0f;
        scene.UpdateTransforms();
        scene.Start();
        scene.SetSimulationEnabled(true);
        Assert.True(Agents(scene).Get(agentEntity).AgentId.IsValid);

        // East at 1.5 m/s: moving within a few frames, then 1.5 m a second.
        for (int step = 0; step < 3; ++step)
        {
            Agents(scene).Edit(agentEntity).Move(1.5f, 0.0f);
            scene.Update(Step);
        }

        Assert.True(scene.GetWorldPosition(agentEntity).X > -5.0f + 0.01f, "moving at once");
        float before = scene.GetWorldPosition(agentEntity).X;
        for (int step = 0; step < 60; ++step)
        {
            Agents(scene).Edit(agentEntity).Move(1.5f, 0.0f);
            scene.Update(Step);
        }

        float travelled = scene.GetWorldPosition(agentEntity).X - before;
        Assert.True(System.Math.Abs(travelled - 3.0f) < 0.3f,
            $"two seconds at 1.5 m/s went {travelled}");
        Assert.True(System.Math.Abs(scene.GetWorldPosition(agentEntity).Z) < 0.1f);

        // A nought velocity: it stands where it is, still in the crowd.
        for (int step = 0; step < 30; ++step)
        {
            Agents(scene).Edit(agentEntity).Move(0.0f, 0.0f);
            scene.Update(Step);
        }

        float stood = scene.GetWorldPosition(agentEntity).X;
        Run(scene, 15);
        Assert.True(System.Math.Abs(scene.GetWorldPosition(agentEntity).X - stood) < 0.02f);
        Assert.True(Agents(scene).Get(agentEntity).AgentId.IsValid);

        scene.SetSimulationEnabled(false);
        scene.Stop();
    }

    /// A version 2 agent record (no Avoid Others) reads as one that avoids others, as all did.
    [Fact]
    public void AVersionTwoAgentRecordReadsAsOneThatAvoidsOthers()
    {
        Diligent.Core.IO.MemoryStream stream = new Diligent.Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            // The version 2 fields, by hand.
            foreach (float value in new[] { 0.3f, 1.7f, 3.0f, 6.0f })
            {
                float v = value;
                SerializeValue(writer, "f", ref v);
            }

            bool moveEntity = true;
            SerializeValue(writer, "moveEntity", ref moveEntity);
            float stopDistance = 0.0f;
            SerializeValue(writer, "stopDistance", ref stopDistance);
            uint trailingWritten = 77u;
            SerializeValue(writer, "trailing", ref trailingWritten);
            Assert.True(writer.IsOk);
        }

        _ = stream.Seek(0, SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        reader.PushVersionScope([new SerializedDataVersion(TypeId.Of("navigation.Agent"), 2)]);
        NavAgentComponent agent = new NavAgentComponent
        {
            AvoidOthers = false,
        };
        agent.Serialize(reader);
        uint trailing = 0;
        SerializeValue(reader, "trailing", ref trailing);
        reader.PopVersionScope();
        Assert.True(reader.IsOk);
        Assert.False(agent.AvoidOthers,
            "no avoidOthers asked of a version 2 record: left as it was");
        Assert.True(System.Math.Abs(agent.Radius - 0.3f) < 1e-4f);

        // Nothing past the version 2 fields was consumed.
        Assert.Equal(77u, trailing);

        // And a fresh agent, which a load starts from, avoids others.
        Assert.True(new NavAgentComponent().AvoidOthers);
    }

    /// Avoid Others: a velocity driven agent that avoids others holds back from one standing in
    /// its way (Detour's avoidance will not close on it: to a player, an invisible wall); one
    /// that does not shoulders past, the crowd's collision step pushing the two apart.
    [Fact]
    public void AnAgentThatDoesNotAvoidOthersShouldersPastOneInItsWay()
    {
        using NavigationSceneFixture fixture = new NavigationSceneFixture("scratch_navavoid_db");
        Guid zoneId = fixture.CookGroundZone("zone");
        PassRun avoiding = WalkPast(fixture, zoneId, true);
        PassRun straight = WalkPast(fixture, zoneId, false);
        Assert.True(avoiding.Closest > 1.0f,
            $"held back, short of the one in its way (closest {avoiding.Closest})");
        Assert.True(avoiding.EndX < 0.0f,
            $"and never got past it (ended at {avoiding.EndX})");
        Assert.True(straight.EndX > 1.0f, $"past it (ended at {straight.EndX})");
        Assert.True(straight.Closest > 0.3f,
            $"brushing it aside, not through its middle (closest {straight.Closest})");
        Assert.True(straight.Stray < 0.5f, $"near its line (strayed {straight.Stray})");

        // Turned off while it is in its crowd, it goes straight past as well.
        PassRun turnedOff = WalkPast(fixture, zoneId, false, live: true);
        Assert.True(turnedOff.EndX > 1.0f,
            $"turned off live, past it (ended at {turnedOff.EndX})");
    }

    /// An agent added after the scene starts (a spawned prefab's, a network spawn's) joins the
    /// crowd on the next update, and a destroyed one leaves it: in a zone that takes one agent,
    /// the first, gone, makes room for a second added later, which then walks.
    [Fact]
    public void AnAgentAddedLaterJoinsItsCrowdAndADestroyedOneLeavesIt()
    {
        using NavigationSceneFixture fixture = new NavigationSceneFixture("scratch_navlate_db");
        Guid zoneId = fixture.CookGroundZone("zone");
        using Scene scene = new Scene("navlate");
        NavigationScene.AddNavigationSceneManagers(scene);

        // Room for one.
        AddGroundZone(scene, fixture, scene.CreateEntity("zone"), zoneId, maxAgents: 1);

        EntityHandle first = scene.CreateEntity("first");
        scene.SetLocalPosition(first, new Float3(-5, 0, 0));
        _ = Agents(scene).Add(first);
        scene.UpdateTransforms();
        scene.Start();
        scene.SetSimulationEnabled(true);
        Assert.True(Agents(scene).Get(first).AgentId.IsValid);

        scene.DestroyEntity(first);

        // Its slot is given back.
        scene.Update(Step);

        EntityHandle second = scene.CreateEntity("second");
        scene.SetLocalPosition(second, new Float3(-5, 0, 2));
        _ = Agents(scene).Add(second);
        scene.UpdateTransforms();

        // It joins.
        scene.Update(Step);
        Assert.True(Agents(scene).Get(second).AgentId.IsValid,
            "the late agent joined the crowd the first left");

        Agents(scene).Edit(second).Navigate(new Float3(5, 0, 2));
        Run(scene, CrossingSteps, second);
        Assert.True(Agents(scene).Get(second).Finished);
        Assert.True(System.Math.Abs(scene.GetWorldPosition(second).X - 5.0f) < 1.5f);

        scene.SetSimulationEnabled(false);
        scene.Stop();
    }

    /// A destroyed agent's slot is freed in the crowd it was taken in. Destroyed in the frame
    /// its zone's navmesh reloads, the crowd is rebuilt with the agents left re-added from slot
    /// nought, so freeing the old number after the rebuild would take out whoever holds it now.
    [Fact]
    public void ADestroyedAgentsSlotIsFreedBeforeAReloadRebuildsItsCrowd()
    {
        using NavigationSceneFixture fixture = new NavigationSceneFixture("scratch_navgone_db");
        Guid zoneId = fixture.CookGroundZone("zone");
        using Scene scene = new Scene("navgone");
        NavigationScene.AddNavigationSceneManagers(scene);
        AddGroundZone(scene, fixture, scene.CreateEntity("zone"), zoneId);

        EntityHandle gone = scene.CreateEntity("gone");
        scene.SetLocalPosition(gone, new Float3(-5, 0, -2));
        _ = Agents(scene).Add(gone);
        EntityHandle walker = scene.CreateEntity("walker");
        scene.SetLocalPosition(walker, new Float3(-5, 0, 2));
        _ = Agents(scene).Add(walker);
        scene.UpdateTransforms();
        scene.Start();
        scene.SetSimulationEnabled(true);
        Assert.Equal(0u, Agents(scene).Get(gone).AgentId.Index);
        Assert.Equal(1u, Agents(scene).Get(walker).AgentId.Index);
        Agents(scene).Edit(walker).Navigate(new Float3(5, 0, 2));
        Run(scene, 10);

        scene.DestroyEntity(gone);
        fixture.WriteGroundZone(zoneId, 12.0f);
        fixture.Manager.Reload(zoneId);
        for (int frame = 0; frame < 16; ++frame)
        {
            fixture.Manager.CollectGarbage();
        }

        Run(scene, CrossingSteps, walker);
        Assert.True(Agents(scene).Get(walker).Finished, "the one left still walks");
        Assert.True(System.Math.Abs(scene.GetWorldPosition(walker).X - 5.0f) < 1.5f);

        scene.SetSimulationEnabled(false);
        scene.Stop();
    }

    /// The crowd's refusal was dropped: the agent stood still forever, Finished never true, and
    /// a script waiting for it waited for good.
    [Fact]
    public void ATargetOffTheNavmeshFinishesTheAgentAsFailed()
    {
        using NavigationSceneFixture fixture = new NavigationSceneFixture("scratch_navfail_db");
        Guid zoneId = fixture.CookGroundZone("zone");

        using Scene scene = new Scene("navfail");
        EntityHandle agentEntity = StartWithAgent(scene, fixture, zoneId);
        scene.UpdateTransforms();
        scene.Start();
        scene.SetSimulationEnabled(true);
        Assert.True(Agents(scene).Get(agentEntity).AgentId.IsValid);

        // Nowhere near the zone's ground.
        Agents(scene).Edit(agentEntity).Navigate(new Float3(300, 0, 300));
        Run(scene, 30);
        Assert.True(Agents(scene).Get(agentEntity).Failed, "the order failed");
        Assert.True(Agents(scene).Get(agentEntity).Finished, "and the agent is finished");

        // A new order clears it, and a reachable one is walked.
        Agents(scene).Edit(agentEntity).Navigate(new Float3(5, 0, 0));
        Assert.False(Agents(scene).Get(agentEntity).Failed);
        Run(scene, CrossingSteps, agentEntity);
        Assert.True(Agents(scene).Get(agentEntity).Finished);
        Assert.False(Agents(scene).Get(agentEntity).Failed);

        scene.SetSimulationEnabled(false);
        scene.Stop();
    }

    private static NavAgentComponentManager Agents(Scene scene) =>
        scene.GetSystem<NavAgentComponentManager>()!;

    private static NavMeshZoneComponentManager Zones(Scene scene) =>
        scene.GetSystem<NavMeshZoneComponentManager>()!;

    /// The shared ground zone on `entity`: a box reaching 15 m, bound to the cooked navmesh.
    private static void AddGroundZone(Scene scene, NavigationSceneFixture fixture,
        EntityHandle entity, Guid zoneId, int maxAgents = 128)
    {
        ref NavMeshZoneComponent zone = ref Zones(scene).Add(entity);
        zone.Extents = new Float3(15, 10, 15);
        zone.MaxAgents = maxAgents;
        zone.Zone.SetId(zoneId);
        zone.Zone.Bind(fixture.Manager);
    }

    /// The scene, zone and one agent at (-5, 0, 0) the moving tests share, ready to start.
    private static EntityHandle StartWithAgent(Scene scene, NavigationSceneFixture fixture,
        Guid zoneId)
    {
        NavigationScene.AddNavigationSceneManagers(scene);
        AddGroundZone(scene, fixture, scene.CreateEntity("zone"), zoneId);
        EntityHandle agentEntity = scene.CreateEntity("agent");
        scene.SetLocalPosition(agentEntity, new Float3(-5, 0, 0));
        _ = Agents(scene).Add(agentEntity);
        return agentEntity;
    }

    /// Steps the scene, stopping early once `until` (when given) has finished.
    ///
    /// NULLABLE rather than an unassigned handle for "no agent to watch": `default` on a struct
    /// skips its parameterless constructor, so the default of EntityHandle is index nought, a
    /// handle that reads as assigned and names another entity.
    private static void Run(Scene scene, int steps, EntityHandle? until = null)
    {
        for (int i = 0; i < steps; ++i)
        {
            if (until.HasValue && Agents(scene).Get(until.Value).Finished)
            {
                return;
            }

            scene.Update(Step);
        }
    }

    /// How many of `count` agents a zone whose limit is `limit` took into its crowd.
    private static int Joined(NavigationSceneFixture fixture, Guid zoneId, int limit, int count)
    {
        using Scene scene = new Scene("navmax");
        NavigationScene.AddNavigationSceneManagers(scene);
        EntityHandle zoneEntity = scene.CreateEntity("zone");
        ref NavMeshZoneComponent zone = ref Zones(scene).Add(zoneEntity);
        zone.Extents = new Float3(35, 10, 35);
        zone.MaxAgents = limit;
        zone.Zone.SetId(zoneId);
        zone.Zone.Bind(fixture.Manager);

        for (int i = 0; i < count; ++i)
        {
            EntityHandle e = scene.CreateEntity();
            scene.SetLocalPosition(e, new Float3(-25.0f + ((i % 25) * 2.0f), 0,
                -25.0f + ((i / 25) * 2.0f)));
            Agents(scene).Add(e).Radius = 0.3f;
        }

        scene.UpdateTransforms();
        scene.Start();
        int joined = 0;
        Agents(scene).ForEach((ref NavAgentComponent agent, EntityHandle entity) =>
        {
            if (agent.AgentId.IsValid)
            {
                ++joined;
            }
        });
        scene.Stop();
        return joined;
    }

    /// `live`: avoidance set after the start, as an inspector edit or a script changes it while
    /// the agent is in its crowd.
    private static PassRun WalkPast(NavigationSceneFixture fixture, Guid zoneId,
        bool avoidOthers, bool live = false)
    {
        using Scene scene = new Scene("nav");
        NavigationScene.AddNavigationSceneManagers(scene);
        AddGroundZone(scene, fixture, scene.CreateEntity("zone"), zoneId);

        EntityHandle standing = scene.CreateEntity("standing");

        // A little off the line, as people are.
        scene.SetLocalPosition(standing, new Float3(0, 0, 0.15f));
        Agents(scene).Add(standing).Radius = 0.4f;
        EntityHandle walker = scene.CreateEntity("walker");
        scene.SetLocalPosition(walker, new Float3(-4, 0, 0));
        ref NavAgentComponent w = ref Agents(scene).Add(walker);
        w.Radius = 0.4f;
        if (!live)
        {
            w.AvoidOthers = avoidOthers;
        }

        scene.UpdateTransforms();
        scene.Start();
        scene.SetSimulationEnabled(true);
        if (live)
        {
            Agents(scene).Edit(walker).AvoidOthers = avoidOthers;
        }

        float stray = 0.0f;
        float closest = 100.0f;

        // Five seconds at thirty hertz, at 1.5 m/s.
        for (int step = 0; step < 150; ++step)
        {
            Agents(scene).Edit(walker).Move(1.5f, 0.0f);
            scene.Update(Step);
            Float3 p = scene.GetWorldPosition(walker);
            Float3 q = scene.GetWorldPosition(standing);
            stray = System.Math.Max(stray, System.Math.Abs(p.Z));
            closest = System.Math.Min(closest, MathF.Sqrt(((p.X - q.X) * (p.X - q.X))
                + ((p.Z - q.Z) * (p.Z - q.Z))));
        }

        PassRun run = new PassRun
        {
            Stray = stray,
            Closest = closest,
            EndX = scene.GetWorldPosition(walker).X,
        };
        scene.SetSimulationEnabled(false);
        scene.Stop();
        return run;
    }

    /// How far off its line a walker driven east past a standing agent strays, the least gap
    /// between them, and where it ends up.
    private struct PassRun
    {
        public float Stray;
        public float Closest;
        public float EndX;
    }

    /// Records the warnings that reach it, and puts the previous logger back.
    private sealed class LogCapture : IDisposable
    {
        private readonly ILogger? m_previous;
        private readonly WarningLog m_log = new WarningLog();

        internal LogCapture()
        {
            m_previous = GlobalLogger.Detach();
            GlobalLogger.Init(m_log);
        }

        /// Whether a line logged so far contains `text`.
        internal bool Has(string text) => m_log.Has(text);

        public void Dispose()
        {
            _ = GlobalLogger.Detach();
            if (m_previous != null)
            {
                GlobalLogger.Init(m_previous);
            }
        }
    }

    private sealed class WarningLog : BaseLogger
    {
        private readonly List<string> m_lines = [];

        internal WarningLog()
            : base(LogLevel.Warning, "Test")
        {
        }

        internal bool Has(string text)
        {
            foreach (string line in m_lines)
            {
                if (line.Contains(text, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        protected override void WriteFormatted(LogLevel logLevel, StringBuilder line)
        {
            ArgumentNullException.ThrowIfNull(line);

            m_lines.Add(line.ToString());
        }
    }
}
