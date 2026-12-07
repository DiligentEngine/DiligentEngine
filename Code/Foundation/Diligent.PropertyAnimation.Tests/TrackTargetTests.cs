using Diligent.Core;
using Diligent.Scenes;
using Xunit;

namespace Diligent.PropertyAnimation.Tests;

/// A scene component with animatable properties, for the track targets.
public struct TrackLamp
{
    public float Intensity;
    public Float3 Offset;
    public AnimLight Light;

    public TrackLamp()
    {
        Intensity = 1.0f;
        Offset = new Float3(0.0f, 0.0f, 0.0f);
        Light = new AnimLight();
    }
}

public class TrackLampManager : ComponentManager<TrackLamp>
{
}

/// A track's target bound once on a scene, then read and written on any entity there: what the
/// animator, the sequencer and the editor's preview share, so none keeps its own copy.
public class TrackTargetTests
{
    [Fact]
    public void ATargetResolvesOnceAndSaysWhyItCannot()
    {
        using Scene scene = new Scene("targets");
        TrackLampManager lamps = scene.AddSystem<TrackLampManager>();
        Assert.Same(lamps, scene.FindManagerByComponentName("TrackLamp"));
        Assert.Null(scene.FindManagerByComponentName("Nothing"));

        TrackTarget target = new TrackTarget();
        TrackTargets.Resolve(scene, "component", "TrackLamp", "Intensity", target);
        Assert.True(target.IsResolved);
        Assert.Same(lamps, target.Owner);
        Assert.Equal(typeof(TrackLamp), target.Type);

        TrackTargets.Resolve(scene, "component", "Ghost", "Intensity", target);
        Assert.Equal(TrackTargetStatus.UnknownTarget, target.Status);
        TrackTargets.Resolve(scene, "component", "TrackLamp", "Brightness", target);
        Assert.Equal(TrackTargetStatus.UnknownProperty, target.Status);

        // The kind checked against the property: a Float3 track on a float property never writes.
        PropertyTrack track = new PropertyTrack
        {
            Target = "TrackLamp",
            PropertyPath = "Intensity",
            Kind = TrackValueKind.Float3,
        };
        TrackTargets.Resolve(scene, track, target);
        Assert.Equal(TrackTargetStatus.KindMismatch, target.Status);
        track.Kind = TrackValueKind.Float;
        TrackTargets.Resolve(scene, track, target);
        Assert.True(target.IsResolved);
    }

    [Fact]
    public void ATargetReadsAndWritesAnyEntityWithTheComponentAndTheTransformThroughTheScene()
    {
        using Scene scene = new Scene("targets");
        TrackLampManager lamps = scene.AddSystem<TrackLampManager>();
        EntityHandle lit = scene.CreateEntity("lit");
        EntityHandle bare = scene.CreateEntity("bare");
        lamps.Add(lit).Intensity = 2.0f;

        TrackTarget intensity = new TrackTarget();
        TrackTargets.Resolve(scene, "component", "TrackLamp", "Intensity", intensity);
        Assert.True(Near(TrackTargets.Read(scene, intensity, lit).Scalar, 2.0f));
        Assert.True(TrackTargets.Write(scene, intensity, lit, PropertyValue.FromFloat(5.0f)));
        Assert.True(Near(lamps.Get(lit).Intensity, 5.0f));
        Assert.False(TrackTargets.Read(scene, intensity, bare).HasValue,
            "no such component on it");
        Assert.False(TrackTargets.Write(scene, intensity, bare, PropertyValue.FromFloat(5.0f)));

        // The transform is the scene's: written through SetLocalTransform, so its world follows.
        TrackTarget position = new TrackTarget();
        TrackTargets.Resolve(scene, "component", TrackTargets.Transform, "Position", position);
        Assert.True(position.IsResolved);
        Assert.Null(position.Owner);
        Assert.Equal(typeof(Transform), position.Type);
        Assert.True(TrackTargets.Write(scene, position, bare,
            PropertyValue.FromFloat3(new Float3(1.0f, 2.0f, 3.0f))));
        scene.UpdateTransforms();
        Float3 world = scene.GetWorldPosition(bare);
        Assert.True(Near(world.X, 1.0f) && Near(world.Y, 2.0f) && Near(world.Z, 3.0f));
    }

    /// One player step: the track sampled over the live value, so a channel without keys keeps it.
    [Fact]
    public void ApplyingATrackKeepsTheChannelsItDoesNotDrive()
    {
        using Scene scene = new Scene("targets");
        TrackLampManager lamps = scene.AddSystem<TrackLampManager>();
        EntityHandle lit = scene.CreateEntity("lit");
        lamps.Add(lit).Offset = new Float3(7.0f, 8.0f, 9.0f);
        PropertyTrack track = new PropertyTrack
        {
            Target = "TrackLamp",
            PropertyPath = "Offset",
            Kind = TrackValueKind.Float3,
        };
        track.Channels[0].AddKey(new CurveKey(0.0f, 0.0f));
        track.Channels[0].AddKey(new CurveKey(1.0f, 10.0f));
        TrackTarget target = new TrackTarget();
        TrackTargets.Resolve(scene, track, target);
        Assert.True(TrackTargets.Apply(scene, target, lit, track, 0.5f));
        Float3 offset = lamps.Get(lit).Offset;
        Assert.True(Near(offset.X, 5.0f) && Near(offset.Y, 8.0f) && Near(offset.Z, 9.0f),
            $"{offset.X} {offset.Y} {offset.Z}");
    }

    private static bool Near(float a, float b, float epsilon = 0.001f) =>
        System.Math.Abs(a - b) <= epsilon;
}
