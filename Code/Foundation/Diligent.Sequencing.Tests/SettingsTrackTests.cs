using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.PropertyAnimation;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Sequencing.Tests;

/// A scene's settings block that can take its values from a profile, as the environment's does.
///
/// A CLASS, where the Beef had a struct it handed out by pointer: the C# settings seam is
/// `object? Settings`, so a write lands in place and there is no box to store back. The scene
/// port's own fixture made the same call.
[Reflect]
public sealed class SeqSky
{
    public SeqSky()
    {
    }

    public SeqSky(float light, float sky)
    {
        Light = light;
        Sky = sky;
    }

    /// FIELDS, not properties: a property track resolves its leaf through `FieldInfo`, so a
    /// block of properties is a block with nothing to key. The Beef's was a struct of fields for
    /// the same reason.
    public float Light = 1.0f;

    public float Sky = 1.0f;
}

internal sealed class SeqSkySystem : SceneSystem
{
    public int ProfilesGiven;

    public SeqSky Own { get; set; } = new SeqSky();

    /// The profile's values.
    public SeqSky Shared { get; set; } = new SeqSky();

    public Guid Profile { get; set; }

    public override Type? SettingsType => typeof(SeqSky);

    public override object? Settings => Own;

    public override string SettingsId => "seqsky";

    public override object? EffectiveSettings => (Profile == Guid.Empty) ? Own : Shared;

    public override Guid SettingsProfile => Profile;

    public SeqSky Effective => (Profile == Guid.Empty) ? Own : Shared;

    public override void UseSettingsProfile(Guid profile)
    {
        Profile = profile;
        ProfilesGiven++;
    }

    public override void CopySettingsProfileIntoScene()
    {
        SeqSky effective = (SeqSky)EffectiveSettings!;

        // The values, not the object: the Beef copied the struct through its pointer, and the
        // scene's own block has to stay the one the settings seam hands out.
        Own.Light = effective.Light;
        Own.Sky = effective.Sky;
        Profile = Guid.Empty;
    }
}

/// A sequence keys a scene's settings with a track bound to no one, and each finish does what it
/// does for a component's property.
public class SettingsTrackTests
{
    [Fact]
    public void ReleaseKeepsTheLightWhereThePlayTookIt()
    {
        Sequence sequence = Dimming();
        Assert.False(sequence.Tracks[0].NeedsBinding);

        using Scene world = new Scene("sky");
        SeqSkySystem sky = world.AddSystem<SeqSkySystem>();
        SequencePlay play = new SequencePlay(world, sequence);
        play.Play();
        play.Advance(0.5f);
        Assert.True(Near(sky.Own.Light, 0.625f));
        play.Advance(1.0f);
        Assert.True(Near(sky.Own.Light, 0.25f));
    }

    [Fact]
    public void RestorePutsTheLightBack()
    {
        Sequence sequence = Dimming();
        using Scene world = new Scene("sky");
        SeqSkySystem sky = world.AddSystem<SeqSkySystem>();
        sky.Own.Light = 0.8f;

        SequencePlay play = new SequencePlay(world, sequence)
        {
            Finish = SequenceFinish.Restore,
        };
        play.Play();
        play.Advance(2.0f);
        Assert.True(Near(sky.Own.Light, 0.8f));
    }

    [Fact]
    public void HoldKeepsTheLightUntilStopped()
    {
        Sequence sequence = Dimming();
        using Scene world = new Scene("sky");
        SeqSkySystem sky = world.AddSystem<SeqSkySystem>();

        SequencePlay play = new SequencePlay(world, sequence)
        {
            Finish = SequenceFinish.Hold,
        };
        play.Play();
        play.Advance(2.0f);
        play.Stop();
        Assert.True(Near(sky.Own.Light, 0.25f));
    }

    /// A scene on a profile takes its values for the play; a release leaves it on its own values,
    /// as the play left them.
    [Fact]
    public void ASceneOnAProfileReleasedStaysOnItsOwnValues()
    {
        Sequence sequence = TwoSettings();
        using Scene world = new Scene("sky");
        SeqSkySystem sky = world.AddSystem<SeqSkySystem>();
        sky.Shared = new SeqSky(0.6f, 0.9f);
        sky.Profile = Guid.NewGuid();

        SequencePlay play = new SequencePlay(world, sequence);
        play.Play();
        play.Advance(2.0f);
        Assert.Equal(Guid.Empty, sky.Profile);
        Assert.True(Near(sky.Effective.Light, 0.0f));
        Assert.True(Near(sky.Effective.Sky, 0.5f));
        Assert.Equal(0, sky.ProfilesGiven);
    }

    /// A restore gives the profile back once, however many tracks wrote the scene's settings, and
    /// leaves the scene's own block as it was.
    [Fact]
    public void ASceneOnAProfileRestoredGetsTheProfileBackOnce()
    {
        Sequence sequence = TwoSettings();
        using Scene world = new Scene("sky");
        SeqSkySystem sky = world.AddSystem<SeqSkySystem>();

        // Stale: not in effect while on the profile.
        sky.Own = new SeqSky(0.1f, 0.2f);
        sky.Shared = new SeqSky(0.6f, 0.9f);
        Guid profile = Guid.NewGuid();
        sky.Profile = profile;

        SequencePlay play = new SequencePlay(world, sequence)
        {
            Finish = SequenceFinish.Restore,
        };
        play.Play();
        play.Advance(0.5f);
        Assert.Equal(Guid.Empty, sky.Profile);
        Assert.True(Near(sky.Effective.Light, 0.5f));
        play.Advance(2.0f);
        Assert.Equal(profile, sky.Profile);
        Assert.Equal(1, sky.ProfilesGiven);
        Assert.True(Near(sky.Effective.Light, 0.6f));
        Assert.True(Near(sky.Own.Light, 0.1f), "the scene's own block as it was");
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < 1e-3f;

    /// A scene's setting keyed from <paramref name="from"/> to <paramref name="to"/> over one
    /// second, bound to no one.
    private static PropertySequenceTrack SkySetting(string field, float from, float to)
    {
        PropertySequenceTrack track = new PropertySequenceTrack();
        track.Property.Source = PropertyTargetSources.Settings;
        track.Property.Target = "seqsky";
        track.Property.PropertyPath = field;
        track.Property.Kind = TrackValueKind.Float;
        track.Property.Channels[0].AddKey(new CurveKey(0.0f, from));
        track.Property.Channels[0].AddKey(new CurveKey(1.0f, to));
        return track;
    }

    private static Sequence Dimming()
    {
        Sequence sequence = new Sequence();
        sequence.Tracks.Add(SkySetting("Light", 1.0f, 0.25f));
        sequence.Duration = sequence.ComputeDuration();
        return sequence;
    }

    private static Sequence TwoSettings()
    {
        Sequence sequence = new Sequence();
        sequence.Tracks.Add(SkySetting("Light", 1.0f, 0.0f));
        sequence.Tracks.Add(SkySetting("Sky", 1.0f, 0.5f));
        sequence.Duration = sequence.ComputeDuration();
        return sequence;
    }
}
