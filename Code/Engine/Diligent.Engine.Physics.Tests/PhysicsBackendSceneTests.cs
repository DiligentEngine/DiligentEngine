using Diligent.Physics;
using Xunit;

namespace Diligent.Engine.Physics.Tests;

/// A scene's world comes from the active backend.
[Collection("EnginePhysics")]
public sealed class PhysicsBackendSceneTests
{
    /// A backend of its own id that runs Jolt's worlds, counting the worlds it makes.
    private sealed class CountingBackend : IPhysicsBackend
    {
        public int Made { get; private set; }

        public string Id => "counting";

        public PhysicsFeatures Features => new PhysicsFeatures();

        public IPhysicsWorld? CreateWorld(PhysicsWorldSettings settings)
        {
            Made++;
            return new PhysicsWorld(settings);
        }
    }

    [Fact]
    public void AScenesWorldComesFromTheActiveBackend()
    {
        // The engine's own when none is.
        Assert.NotNull(PhysicsScene.ActiveBackend());
        string before = PhysicsBackends.Active!.Id;
        CountingBackend counting = new CountingBackend();
        PhysicsBackends.Register(counting);
        Assert.True(PhysicsBackends.SetActive("counting"));
        using (PhysicsPlayScene play = new PhysicsPlayScene())
        {
            _ = play.AddFloor();
            _ = play.AddBox(3.0f);
            play.Start();
            Assert.Equal(1, counting.Made);
            Assert.NotNull(play.Physics.World);
            Assert.Equal(2, play.Physics.World.BodyCount);
        }

        Assert.True(PhysicsBackends.SetActive(before));
        Assert.True(PhysicsBackends.Unregister("counting"));
    }
}
