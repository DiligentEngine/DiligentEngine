using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.PropertyAnimation;
using Diligent.Scenes;
using Xunit;
using static Diligent.Engine.Animation.Tests.Near;

namespace Diligent.Engine.Animation.Tests;

/// The property animator inside a scene: a clip drives a reflected property on the owning entity's
/// component over a tick sequence, the loop modes wrap, and a track that will not resolve is
/// disabled rather than retried or fatal.
public sealed class PropertyAnimatorTests
{
    /// A kind that does not match the property's type would be a silent write failure every frame.
    /// It is disabled once instead, exactly as a failed resolve is.
    [Fact]
    public void AKindMismatchDisablesTheTrack()
    {
        using Scene scene = new Scene();
        AnimTargetManager targets = scene.AddSystem<AnimTargetManager>();
        PropertyAnimatorComponentManager animators =
            scene.AddSystem<PropertyAnimatorComponentManager>();

        EntityHandle entity = scene.CreateEntity("Mover");
        targets.Add(entity).Value = 42.0f;

        // A vector track pointed at the SCALAR, so the kind mismatches the leaf.
        PropertyAnimationClip clip = new PropertyAnimationClip();
        PropertyTrack track = new PropertyTrack
        {
            Target = "AnimTarget",
            PropertyPath = "Value",
            Kind = TrackValueKind.Float3,
        };
        track.Channels[0].AddKey(new CurveKey(0.0f, 0.0f));
        track.Channels[0].AddKey(new CurveKey(1.0f, 10.0f));
        clip.Tracks.Add(track);
        clip.Duration = clip.ComputeDuration();

        ref PropertyAnimatorComponent animator = ref animators.Add(entity);
        animator.Clip.SetDirect(clip);
        animator.AutoPlay = true;

        // Binding happens here, and the mismatch is caught with it.
        scene.Update(0.0f);
        Assert.Single(animators.Get(entity).Bindings!);
        Assert.Equal(TrackTargetStatus.KindMismatch,
            animators.Get(entity).Bindings![0].Status);

        scene.Update(0.5f);

        // Never written.
        Assert.True(IsNear(targets.Get(entity).Value, 42.0f, 1e-3f));
    }

    /// The entity's transform is baked into the scene rather than being a component, so a track
    /// names it specially and the write goes through the scene's setter: that is what flags the
    /// world matrix dirty.
    [Fact]
    public void ATransformTrackDrivesTheBakedSceneTransform()
    {
        using Scene scene = new Scene();

        // The transform is built in, so there is no target manager.
        PropertyAnimatorComponentManager animators =
            scene.AddSystem<PropertyAnimatorComponentManager>();

        EntityHandle entity = scene.CreateEntity("Mover");

        PropertyAnimationClip clip = new PropertyAnimationClip();
        PropertyTrack track = new PropertyTrack
        {
            Target = "Transform",
            PropertyPath = "Position",
            Kind = TrackValueKind.Float3,
        };
        track.Channels[0].AddKey(new CurveKey(0.0f, 0.0f));
        track.Channels[0].AddKey(new CurveKey(1.0f, 10.0f));
        clip.Tracks.Add(track);
        clip.Duration = clip.ComputeDuration();

        ref PropertyAnimatorComponent animator = ref animators.Add(entity);
        animator.Clip.SetDirect(clip);
        animator.AutoPlay = true;
        animator.LoopMode = PropertyLoopMode.Loop;

        scene.Update(0.0f);
        Assert.True(IsNear(scene.GetLocalTransform(entity).Position.X, 0.0f, 1e-3f));
        scene.Update(0.5f);
        Assert.True(IsNear(scene.GetLocalTransform(entity).Position.X, 5.0f, 1e-3f));
        scene.Update(0.4f);
        Assert.True(IsNear(scene.GetLocalTransform(entity).Position.X, 9.0f, 1e-3f));

        // The write went through the setter, so the world matrix carries it once the scene's own
        // transform phase has run, which the update does.
        Assert.True(IsNear(scene.GetWorldMatrix(entity).M[3][0], 9.0f, 1e-3f));
    }

    [Fact]
    public void AVectorClipDrivesTheComponentOverTicks()
    {
        using Scene scene = new Scene();
        AnimTargetManager targets = scene.AddSystem<AnimTargetManager>();
        PropertyAnimatorComponentManager animators =
            scene.AddSystem<PropertyAnimatorComponentManager>();

        EntityHandle entity = scene.CreateEntity("Mover");
        _ = targets.Add(entity);

        PropertyAnimationClip clip = MakePositionClip();
        ref PropertyAnimatorComponent animator = ref animators.Add(entity);

        // A direct runtime object: there is no resource manager in this test.
        animator.Clip.SetDirect(clip);
        animator.AutoPlay = true;

        // The first tick binds and starts at the top.
        scene.Update(0.0f);
        Assert.True(IsNear(targets.Get(entity).Position.X, 0.0f, 1e-3f));

        scene.Update(0.5f);
        Assert.True(IsNear(targets.Get(entity).Position.X, 5.0f, 1e-3f));

        scene.Update(0.4f);
        Assert.True(IsNear(targets.Get(entity).Position.X, 9.0f, 1e-3f));

        // Past the end it LOOPS back round.
        scene.Update(0.2f);
        Assert.True(IsNear(targets.Get(entity).Position.X, 1.0f, 0.05f));
    }

    [Fact]
    public void OnceStopsAtTheEndAndHoldsThere()
    {
        using Scene scene = new Scene();
        AnimTargetManager targets = scene.AddSystem<AnimTargetManager>();
        PropertyAnimatorComponentManager animators =
            scene.AddSystem<PropertyAnimatorComponentManager>();

        EntityHandle entity = scene.CreateEntity("Once");
        _ = targets.Add(entity);

        PropertyAnimationClip clip = MakePositionClip();
        ref PropertyAnimatorComponent animator = ref animators.Add(entity);
        animator.Clip.SetDirect(clip);
        animator.LoopMode = PropertyLoopMode.Once;

        scene.Update(0.0f);

        // Way past the end.
        scene.Update(2.0f);
        Assert.True(IsNear(targets.Get(entity).Position.X, 10.0f, 1e-3f));
        Assert.False(animators.Get(entity).Playing);

        // A further tick holds the end value.
        scene.Update(1.0f);
        Assert.True(IsNear(targets.Get(entity).Position.X, 10.0f, 1e-3f));
    }

    /// A clip with bad tracks keeps playing its good ones.
    [Fact]
    public void ATrackToAMissingComponentOrPropertyIsDisabledRatherThanFatal()
    {
        using Scene scene = new Scene();
        AnimTargetManager targets = scene.AddSystem<AnimTargetManager>();
        PropertyAnimatorComponentManager animators =
            scene.AddSystem<PropertyAnimatorComponentManager>();

        EntityHandle entity = scene.CreateEntity("Mixed");
        _ = targets.Add(entity);

        PropertyAnimationClip clip = new PropertyAnimationClip();
        PropertyTrack good = new PropertyTrack
        {
            Target = "AnimTarget",
            PropertyPath = "Value",
            Kind = TrackValueKind.Float,
        };
        good.Channels[0].AddKey(new CurveKey(0.0f, 0.0f));
        good.Channels[0].AddKey(new CurveKey(1.0f, 8.0f));
        clip.Tracks.Add(good);

        clip.Tracks.Add(new PropertyTrack
        {
            Target = "AnimTarget",
            PropertyPath = "nonesuch",
            Kind = TrackValueKind.Float,
        });

        clip.Tracks.Add(new PropertyTrack
        {
            Target = "NoSuchComponent",
            PropertyPath = "x",
            Kind = TrackValueKind.Float,
        });

        clip.Duration = clip.ComputeDuration();

        animators.Add(entity).Clip.SetDirect(clip);

        scene.Update(0.0f);

        // Must not fall over despite the two bad tracks.
        scene.Update(0.5f);
        Assert.True(IsNear(targets.Get(entity).Value, 4.0f, 1e-3f));
    }

    /// The playback operations drive the clock; the manager's tick applies it.
    [Fact]
    public void PlayPauseStopAndSetTimeDriveTheClock()
    {
        using Scene scene = new Scene();
        AnimTargetManager targets = scene.AddSystem<AnimTargetManager>();
        PropertyAnimatorComponentManager animators =
            scene.AddSystem<PropertyAnimatorComponentManager>();

        EntityHandle entity = scene.CreateEntity("Driven");
        _ = targets.Add(entity);

        PropertyAnimationClip clip = MakePositionClip();
        ref PropertyAnimatorComponent animator = ref animators.Add(entity);
        animator.Clip.SetDirect(clip);

        // Driven by the calls below rather than by automatic playback.
        animator.AutoPlay = false;

        // The first tick binds but stays stopped.
        scene.Update(0.0f);
        Assert.False(animators.Get(entity).Playing);
        Assert.True(IsNear(targets.Get(entity).Position.X, 0.0f, 1e-3f));

        animators.Edit(entity).Play();
        Assert.True(animators.Get(entity).Playing);
        scene.Update(0.5f);
        Assert.True(IsNear(targets.Get(entity).Position.X, 5.0f, 1e-3f));

        // A pause freezes the clock, so the value holds across ticks.
        animators.Edit(entity).Pause();
        Assert.False(animators.Get(entity).Playing);
        scene.Update(0.5f);
        Assert.True(IsNear(targets.Get(entity).Position.X, 5.0f, 1e-3f));

        // Setting the time and resuming jumps the clock.
        animators.Edit(entity).Time = 0.8f;
        animators.Edit(entity).Resume();
        scene.Update(0.0f);
        Assert.True(IsNear(targets.Get(entity).Position.X, 8.0f, 1e-3f));

        animators.Edit(entity).Stop();
        Assert.False(animators.Get(entity).Playing);
        Assert.True(IsNear(animators.Get(entity).Time, 0.0f, 1e-3f));
    }

    /// An inactive entity does not advance, and toggling it freezes and resumes exactly.
    [Fact]
    public void AnInactiveEntityNeverAdvances()
    {
        using Scene scene = new Scene();
        AnimTargetManager targets = scene.AddSystem<AnimTargetManager>();
        PropertyAnimatorComponentManager animators =
            scene.AddSystem<PropertyAnimatorComponentManager>();

        EntityHandle entity = scene.CreateEntity("Frozen");
        _ = targets.Add(entity);

        PropertyAnimationClip clip = MakePositionClip();
        ref PropertyAnimatorComponent animator = ref animators.Add(entity);
        animator.Clip.SetDirect(clip);
        animator.AutoPlay = true;

        // Inactive from the FIRST tick: no binding and no writes.
        scene.SetActive(entity, false);
        scene.Update(0.5f);
        scene.Update(0.5f);
        Assert.True(IsNear(targets.Get(entity).Position.X, 0.0f, 1e-3f));

        // Activation binds and starts from the top: nothing advanced while it was dark.
        scene.SetActive(entity, true);
        scene.Update(0.0f);
        scene.Update(0.5f);
        Assert.True(IsNear(targets.Get(entity).Position.X, 5.0f, 1e-3f));

        // Deactivated mid clip: the time FREEZES.
        scene.SetActive(entity, false);
        scene.Update(0.3f);
        Assert.True(IsNear(targets.Get(entity).Position.X, 5.0f, 1e-3f));

        // And it resumes from where it froze.
        scene.SetActive(entity, true);
        scene.Update(0.4f);
        Assert.True(IsNear(targets.Get(entity).Position.X, 9.0f, 1e-3f));
    }

    /// Animation must not advance in a scene that is not simulating, which is an editor's edit
    /// mode. Scenes simulate by default, so this is opt out only.
    [Fact]
    public void ANonSimulatingSceneFreezesTheAnimator()
    {
        using Scene scene = new Scene();
        AnimTargetManager targets = scene.AddSystem<AnimTargetManager>();
        PropertyAnimatorComponentManager animators =
            scene.AddSystem<PropertyAnimatorComponentManager>();

        EntityHandle entity = scene.CreateEntity("EditFrozen");
        _ = targets.Add(entity);

        PropertyAnimationClip clip = MakePositionClip();
        ref PropertyAnimatorComponent animator = ref animators.Add(entity);
        animator.Clip.SetDirect(clip);
        animator.AutoPlay = true;

        // Edit mode: never binds, never advances, never writes.
        scene.SetSimulationEnabled(false);
        scene.Update(0.5f);
        scene.Update(0.5f);
        Assert.True(IsNear(targets.Get(entity).Position.X, 0.0f, 1e-3f));

        scene.SetSimulationEnabled(true);
        scene.Update(0.0f);
        scene.Update(0.5f);
        Assert.True(IsNear(targets.Get(entity).Position.X, 5.0f, 1e-3f));

        // Back to edit mode mid clip: frozen where it was.
        scene.SetSimulationEnabled(false);
        scene.Update(0.4f);
        Assert.True(IsNear(targets.Get(entity).Position.X, 5.0f, 1e-3f));
    }

    /// A clip keys a scene's settings, the profile's values taken as the scene's own first: the
    /// entity plays the clip, and the fog is the scene's.
    [Fact]
    public void AClipKeysASceneSettingsTakingAProfilesValuesAsTheScenesOwnFirst()
    {
        using Scene scene = new Scene();
        AnimFogSystem fog = scene.AddSystem<AnimFogSystem>();
        fog.Shared.Density = 0.3f;
        fog.Profile = Guid.NewGuid();
        PropertyAnimatorComponentManager animators =
            scene.AddSystem<PropertyAnimatorComponentManager>();
        EntityHandle lamp = scene.CreateEntity("Lamp");

        PropertyAnimationClip clip = new PropertyAnimationClip();
        PropertyTrack track = new PropertyTrack
        {
            Source = PropertyTargetSources.Settings,
            Target = "animfog",
            PropertyPath = "Density",
            Kind = TrackValueKind.Float,
        };
        track.Channels[0].AddKey(new CurveKey(0.0f, 0.0f));
        track.Channels[0].AddKey(new CurveKey(1.0f, 1.0f));
        clip.Tracks.Add(track);
        clip.Duration = clip.ComputeDuration();

        ref PropertyAnimatorComponent animator = ref animators.Add(lamp);
        animator.Clip.SetDirect(clip);
        animator.AutoPlay = true;
        animator.LoopMode = PropertyLoopMode.Once;

        scene.Update(0.0f);
        Assert.Single(animators.Get(lamp).Bindings!);
        Assert.True(animators.Get(lamp).Bindings![0].IsResolved);

        // The scene's own values now, the profile's copied in.
        Assert.Equal(Guid.Empty, fog.Profile);
        scene.Update(0.5f);
        Assert.True(IsNear(fog.Own.Density, 0.5f, 1e-3f));
    }

    /// A clip driving the target's position from nought to ten over a second.
    private static PropertyAnimationClip MakePositionClip()
    {
        PropertyAnimationClip clip = new PropertyAnimationClip();
        PropertyTrack track = new PropertyTrack
        {
            Target = "AnimTarget",
            PropertyPath = "Position",
            Kind = TrackValueKind.Float3,
        };
        track.Channels[0].AddKey(new CurveKey(0.0f, 0.0f));
        track.Channels[0].AddKey(new CurveKey(1.0f, 10.0f));
        clip.Tracks.Add(track);
        clip.Duration = clip.ComputeDuration();
        return clip;
    }
}

/// A scene's settings block on a shared profile, as the environment's can be.
///
/// A CLASS where the Beef had a struct: the settings seam hands the block over as an object
/// (decision 32), and a property write goes into the live one.
[Reflect]
public sealed class AnimFog
{
    public float Density;
}

public sealed class AnimFogSystem : SceneSystem
{
    public AnimFog Own { get; } = new AnimFog();

    /// The profile's values, and the one in use (nil: the block's own).
    public AnimFog Shared { get; } = new AnimFog();

    public Guid Profile { get; set; }

    public override Type SettingsType => typeof(AnimFog);

    public override object Settings => Own;

    public override string SettingsId => "animfog";

    public override object EffectiveSettings => (Profile == Guid.Empty) ? Own : Shared;

    public override Guid SettingsProfile => Profile;

    public override void UseSettingsProfile(Guid profile) => Profile = profile;

    /// FIELD BY FIELD, keeping the block's identity: the Beef copied one struct over another at a
    /// fixed address, and a binding resolved against this object must keep writing into it.
    public override void CopySettingsProfileIntoScene()
    {
        Own.Density = Shared.Density;
        Profile = Guid.Empty;
    }
}

/// The project's reflect catalog, which [Reflect] asks for.
[ReflectCatalog]
public static partial class EngineAnimationTestReflection
{
}
