using System;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Engine.Composition;
using Diligent.Engine.Domain;
using Diligent.Physics;
using Diligent.Runtime;
using Diligent.Scenes;
using PhysicsJolt;
using Xunit;

namespace Diligent.Engine.Physics.Tests;

/// The physics plugins' Engine parts: what a project that enables them gets, what physics refuses
/// without a backend, and what leaves with them.
///
/// THE PARTS ARE REGISTERED BY NAME: a C# part registers as its assembly loads (PluginRegistry),
/// and nothing here touches the Jolt plugin's assembly before the host is made.
///
/// THE SCRIPT SURFACE CASE IS GONE with the scripting: the Beef also checked that `scene.Physics`
/// and the components reached the process's script surfaces while the plugin was enabled.
[Collection("EnginePhysics")]
public sealed class PhysicsEnginePartTests
{
    /// A backend registered before Jolt's plugin loads, so the plugin's choosing Jolt is seen.
    private sealed class EarlierBackend : IPhysicsBackend
    {
        public string Id => "earlier";

        public PhysicsFeatures Features => new PhysicsFeatures();

        public IPhysicsWorld? CreateWorld(PhysicsWorldSettings settings) => null;

        public bool CookConvexHull(ReadOnlySpan<Float3> points, float tolerance,
            CookedShape outShape) => false;

        public bool CookTriangleMesh(ReadOnlySpan<Float3> positions, ReadOnlySpan<uint> indices,
            ReadOnlySpan<uint> slots, CookedShape outShape) => false;
    }

    private static void LinkParts()
    {
        RuntimeHelpers.RunModuleConstructor(typeof(PhysicsEnginePart).Module.ModuleHandle);
        RuntimeHelpers.RunModuleConstructor(typeof(PhysicsJoltEnginePart).Module.ModuleHandle);
    }

    private static bool HasModule(string id)
    {
        foreach (DomainModule module in EngineComposition.Modules)
        {
            if (module.Id == id)
            {
                return true;
            }
        }

        return false;
    }

    /// Physics needs a provider of physics.backend: alone, it is refused saying so and adds
    /// nothing.
    [Fact]
    public void PhysicsAloneIsRefusedForWantOfABackend()
    {
        LinkParts();

        // As a host starts: no backend until a plugin brings one.
        JoltPhysics.Unregister();
        try
        {
            SubsystemManager subsystems = new SubsystemManager();
            EnginePluginServices services = new EnginePluginServices();
            PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
            Assert.True(services.Attach(host));
            Assert.True(host.AddRegistered().IsOk);
            PluginLoadReport report = new PluginLoadReport();
            host.Load(["physics"], report);
            Assert.Empty(report.Loaded);
            PluginRefusal? refusal = report.FindRefusal("physics");
            Assert.NotNull(refusal);
            Assert.Contains("needs a provider of 'physics.backend', and none is enabled",
                refusal.Reason, StringComparison.Ordinal);
            Assert.False(SceneModuleContributions.Global.Contains(
                typeof(RigidBodyComponentManager)));
            Assert.False(subsystems.HasSubsystem<PhysicsSubsystem>());
            host.Unload();
        }
        finally
        {
            JoltPhysics.Register();
        }
    }

    /// Loaded, Jolt first: the backend registered and active, the body, collider, joint, character
    /// and scene managers added to scenes, the physics domain, the subsystem. Unloaded, all of it
    /// goes, the backend with it.
    [Fact]
    public void TheBackendLoadsFirstAndPhysicsAddsItsManagersDomainAndSubsystem()
    {
        LinkParts();
        JoltPhysics.Unregister();
        PhysicsBackends.Register(new EarlierBackend());
        try
        {
            SubsystemManager subsystems = new SubsystemManager();
            EnginePluginServices services = new EnginePluginServices();
            PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
            Assert.True(services.Attach(host));
            Assert.True(host.AddRegistered().IsOk);
            Assert.False(SceneModuleContributions.Global.Contains(
                typeof(RigidBodyComponentManager)), "the engine adds none of its own");
            Assert.False(HasModule("physics"));

            PluginLoadReport report = new PluginLoadReport();

            // Listed dependent first.
            host.Load(["physics", "physics_jolt"], report);
            Assert.Empty(report.Refused);
            Assert.Equal(2, report.Loaded.Count);
            Assert.Equal("physics_jolt", report.Loaded[0]);
            Assert.Equal("physics", report.Loaded[1]);
            Assert.NotNull(PhysicsBackends.Active);

            // The plugin's backend is the active one.
            Assert.Equal(JoltPhysics.BackendId, PhysicsBackends.Active.Id);
            foreach (Type type in (Type[])[typeof(RigidBodyComponentManager),
                typeof(ColliderComponentManager), typeof(JointComponentManager),
                typeof(CharacterComponentManager), typeof(PhysicsSceneSystem)])
            {
                Assert.True(SceneModuleContributions.Global.Contains(type));
            }

            Assert.True(HasModule("physics"));
            Assert.True(subsystems.HasSubsystem<PhysicsSubsystem>());
            using (Scene scene = new Scene("physics-plugin"))
            {
                SceneModuleContributions.Global.InstallAll(scene);
                Assert.True(scene.HasSystem<RigidBodyComponentManager>());
                Assert.True(scene.HasSystem<PhysicsSceneSystem>());
            }

            host.Unload();
            Assert.False(SceneModuleContributions.Global.Contains(
                typeof(RigidBodyComponentManager)));
            Assert.False(SceneModuleContributions.Global.Contains(typeof(PhysicsSceneSystem)));
            Assert.False(HasModule("physics"));
            Assert.False(subsystems.HasSubsystem<PhysicsSubsystem>());

            // The backend left with its plugin.
            Assert.Null(PhysicsBackends.Find(JoltPhysics.BackendId));
        }
        finally
        {
            _ = PhysicsBackends.Unregister("earlier");
            JoltPhysics.Register();
        }
    }
}
