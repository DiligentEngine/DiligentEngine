using System;
using System.Collections.Generic;
using System.IO;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using Xunit;

namespace Diligent.PropertyAnimation.Tests;

/// A scene's settings block, for the settings source.
///
/// A CLASS, where the Beef had a struct the system handed out by address. SceneSystem.Settings is
/// an object, so a block an animation writes through has to be one, as the scene port's own
/// settings fixture does.
[Reflect]
public sealed class TestLighting
{
    public float AmbientIntensity = 1.0f;
    public Color SkyTint = new Color(1, 1, 1, 1);

    public TestLighting Copy() =>
        new TestLighting
        {
            AmbientIntensity = AmbientIntensity,
            SkyTint = SkyTint,
        };
}

/// A scene system with a settings block that can take its values from a profile: the shape of the
/// environment's and the post-process's.
public sealed class TestLightingSystem : SceneSystem
{
    public TestLighting Own { get; private set; } = new TestLighting();

    /// The profile's values, and the one in use (nil: the block's own).
    public TestLighting ProfileValues { get; } = new TestLighting { AmbientIntensity = 3.0f };

    public Guid Profile { get; set; }

    public override Type SettingsType => typeof(TestLighting);

    public override object Settings => Own;

    public override string SettingsId => "lighting";

    public override Guid SettingsProfile => Profile;

    public override void UseSettingsProfile(Guid profile) => Profile = profile;

    public override void CopySettingsProfileIntoScene()
    {
        if (Profile != Guid.Empty)
        {
            // COPIED, not shared: the block is a reference now, so taking the profile's object
            // would let a later write reach back into the profile.
            Own = ProfileValues.Copy();
        }

        Profile = Guid.Empty;
    }
}

/// A source a domain registers for what it owns: here, a value of its own.
public sealed class WeatherTargetSource : PropertyTargetSource
{
    public float Rain { get; private set; }

    public override string Id => "weather";

    public override bool NeedsEntity => false;

    public override bool Resolve(Scene scene, string target, TrackTarget outTarget)
    {
        ArgumentNullException.ThrowIfNull(outTarget);

        if (!string.Equals(target, "sky", StringComparison.Ordinal))
        {
            return false;
        }

        outTarget.Type = typeof(TestLighting);
        return true;
    }

    public override PropertyValue Read(Scene scene, TrackTarget target, EntityHandle entity) =>
        PropertyValue.FromFloat(Rain);

    public override bool Write(Scene scene, TrackTarget target, EntityHandle entity,
        PropertyValue value)
    {
        Rain = value.Scalar;
        return true;
    }

    public override void Targets(Scene scene, EntityHandle entity,
        List<PropertyTargetInfo> outTargets)
    {
    }
}

/// A source whose properties are not fields: it binds a path as a key and knows each one's type,
/// "gust" a float and "haze" of any kind (its type left to each write).
public sealed class KeyedTargetSource : PropertyTargetSource
{
    public Dictionary<string, PropertyValue> Values { get; } = [];

    public override string Id => "keyed";

    public override bool NeedsEntity => false;

    public override bool Resolve(Scene scene, string target, TrackTarget outTarget) =>
        string.Equals(target, "wind", StringComparison.Ordinal);

    public override void Bind(TrackTarget target, string propertyPath)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (propertyPath == "gust")
        {
            target.Binding.BindKey(propertyPath, typeof(float));
        }
        else if (propertyPath == "haze")
        {
            target.Binding.BindKey(propertyPath, null);
        }
    }

    public override PropertyValue Read(Scene scene, TrackTarget target, EntityHandle entity) =>
        Values.TryGetValue(target.Binding.Key!, out PropertyValue value) ? value : PropertyValue.Empty;

    public override bool Write(Scene scene, TrackTarget target, EntityHandle entity,
        PropertyValue value)
    {
        Values[target.Binding.Key!] = value;
        return true;
    }

    public override void Targets(Scene scene, EntityHandle entity,
        List<PropertyTargetInfo> outTargets) =>
        outTargets.Add(new PropertyTargetInfo
        {
            Name = "wind",
            Properties = [new AnimatablePropertyInfo(Id, "wind", "gust", TrackValueKind.Float)],
        });
}

/// A track's target found by a registered source: an entity's component (or its transform), a
/// scene's settings, or what a domain registers.
///
/// This is the only suite that touches the process wide source registry, and the two built in
/// sources are answered without the lock, so no other suite races it. Should a second one be
/// added, both belong in one xunit collection, as the scene's contribution suites are.
public class TargetSourceTests
{
    [Fact]
    public void ASettingsTrackReadsAndWritesTheScenesOwnBlockByItsSettingsId()
    {
        using Scene scene = new Scene("settings");
        TestLightingSystem lighting = scene.AddSystem<TestLightingSystem>();
        Assert.Same(lighting, scene.FindSystemBySettingsId("lighting"));
        Assert.Null(scene.FindSystemBySettingsId("nothing"));

        PropertyTrack track = new PropertyTrack
        {
            Source = PropertyTargetSources.Settings,
            Target = "lighting",
            PropertyPath = "AmbientIntensity",
            Kind = TrackValueKind.Float,
        };
        TrackTarget target = new TrackTarget();
        TrackTargets.Resolve(scene, track, target);
        Assert.True(target.IsResolved);
        Assert.False(target.Source!.NeedsEntity, "a scene's settings play on no entity");
        Assert.True(Near(TrackTargets.Read(scene, target, EntityHandle.Invalid).Scalar, 1.0f));
        Assert.True(TrackTargets.Write(scene, target, EntityHandle.Invalid,
            PropertyValue.FromFloat(0.25f)));
        Assert.True(Near(lighting.Own.AmbientIntensity, 0.25f));

        // Why one does not resolve: the scene has no such settings, or no such source is
        // registered.
        track.Target = "fog";
        TrackTargets.Resolve(scene, track, target);
        Assert.Equal(TrackTargetStatus.UnknownTarget, target.Status);
        track.Source = "nobody";
        TrackTargets.Resolve(scene, track, target);
        Assert.Equal(TrackTargetStatus.UnknownSource, target.Status);
    }

    /// A settings track never writes a shared profile: before the first write the profile's values
    /// become the scene's own, and a restoring finish gives the profile back.
    [Fact]
    public void ASystemOnAProfileIsGivenItsValuesBeforeTheFirstWriteAndTheProfileBackOnRestore()
    {
        using Scene scene = new Scene("settings");
        TestLightingSystem lighting = scene.AddSystem<TestLightingSystem>();
        Guid profile = Guid.NewGuid();
        lighting.Profile = profile;

        TrackTarget target = new TrackTarget();
        TrackTargets.Resolve(scene, PropertyTargetSources.Settings, "lighting",
            "AmbientIntensity", target);
        Assert.True(target.IsResolved);
        PropertyTargetWrites? writes = target.Source!.BeginWrites(scene, target);
        Assert.NotNull(writes);
        Assert.True(lighting.Profile == Guid.Empty, "the scene's own values now");
        Assert.True(Near(lighting.Own.AmbientIntensity, 3.0f),
            "the profile's values, so it looks the same");
        _ = TrackTargets.Write(scene, target, EntityHandle.Invalid,
            PropertyValue.FromFloat(0.5f));
        writes.Restored();
        Assert.True(lighting.Profile == profile, "the profile back");

        // A system on its own values has nothing to give back.
        lighting.Profile = Guid.Empty;
        Assert.Null(target.Source.BeginWrites(scene, target));
    }

    [Fact]
    public void ADomainRegistersASourceAndTakesItBack()
    {
        Assert.Null(PropertyTargetSources.Find("weather"));
        PropertyTargetSources.Register(new WeatherTargetSource());
        WeatherTargetSource weather =
            Assert.IsType<WeatherTargetSource>(PropertyTargetSources.Find("weather"));

        List<PropertyTargetSource> all = [];
        PropertyTargetSources.All(all);
        Assert.True((all.Count >= 3)
            && (all[0].Id == PropertyTargetSources.Component)
            && (all[1].Id == PropertyTargetSources.Settings), "the two built in first");

        using Scene scene = new Scene("weather");
        TrackTarget target = new TrackTarget();
        TrackTargets.Resolve(scene, "weather", "sky", "AmbientIntensity", target);
        Assert.True(target.IsResolved);
        Assert.True(TrackTargets.Write(scene, target, EntityHandle.Invalid,
            PropertyValue.FromFloat(0.75f)));
        Assert.True(Near(weather.Rain, 0.75f));

        // A source under a built in id is refused; the built in stay.
        PropertyTargetSources.Register(new ComponentTargetSource());
        Assert.NotNull(PropertyTargetSources.Find(PropertyTargetSources.Component));
        PropertyTargetSources.Unregister(PropertyTargetSources.Component);
        Assert.NotNull(PropertyTargetSources.Find(PropertyTargetSources.Component));

        PropertyTargetSources.Unregister("weather");
        Assert.Null(PropertyTargetSources.Find("weather"));
        TrackTargets.Resolve(scene, "weather", "sky", "AmbientIntensity", target);
        Assert.True(target.Status == TrackTargetStatus.UnknownSource,
            "a plugin's source, not loaded");
    }

    /// A source binds a property by key where it has no fields to walk: a kind it knows is checked
    /// at resolve, one it leaves open is the source's to check, and a path it does not know stays
    /// unresolved.
    [Fact]
    public void ASourceBindsAPropertyByKeyWhereItHasNoFields()
    {
        KeyedTargetSource keyed = new KeyedTargetSource();
        PropertyTargetSources.Register(keyed);
        try
        {
            using Scene scene = new Scene("keyed");
            PropertyTrack gust = new PropertyTrack
            {
                Source = "keyed",
                Target = "wind",
                PropertyPath = "gust",
                Kind = TrackValueKind.Float,
            };
            TrackTarget target = new TrackTarget();
            TrackTargets.Resolve(scene, gust, target);
            Assert.True(target.IsResolved);
            Assert.Equal("gust", target.Binding.Key);
            Assert.Empty(target.Binding.Chain);
            Assert.True(TrackTargets.Write(scene, target, EntityHandle.Invalid,
                PropertyValue.FromFloat(0.5f)));
            Assert.True(Near(TrackTargets.Read(scene, target, EntityHandle.Invalid).Scalar, 0.5f));

            gust.Kind = TrackValueKind.Color;
            TrackTargets.Resolve(scene, gust, target);
            Assert.Equal(TrackTargetStatus.KindMismatch, target.Status);

            PropertyTrack haze = new PropertyTrack
            {
                Source = "keyed",
                Target = "wind",
                PropertyPath = "haze",
                Kind = TrackValueKind.Color,
            };
            TrackTargets.Resolve(scene, haze, target);
            Assert.True(target.IsResolved, "a key of no fixed type leaves the kind to the source");

            TrackTargets.Resolve(scene, "keyed", "wind", "calm", target);
            Assert.Equal(TrackTargetStatus.UnknownProperty, target.Status);
            TrackTargets.Resolve(scene, "keyed", "rain", "gust", target);
            Assert.Equal(TrackTargetStatus.UnknownTarget, target.Status);

            List<PropertyTargetInfo> targets = [];
            keyed.Targets(scene, EntityHandle.Invalid, targets);
            Assert.Equal("gust", Assert.Single(Assert.Single(targets).Properties!).PropertyPath);
        }
        finally
        {
            PropertyTargetSources.Unregister("keyed");
        }
    }

    /// A track carries its source and target through a write and a read.
    [Fact]
    public void ATrackKeepsItsSourceAndTargetThroughAWriteAndARead()
    {
        PropertyTrack settings = new PropertyTrack
        {
            Source = PropertyTargetSources.Settings,
            Target = "lighting",
            PropertyPath = "AmbientIntensity",
        };
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
        PropertyTrackSerialization.Serialize(writer, settings);

        _ = stream.Seek(0, SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        PropertyTrack read = new PropertyTrack();
        PropertyTrackSerialization.Serialize(reader, read);
        Assert.Equal(PropertyTargetSources.Settings, read.Source);
        Assert.Equal("lighting", read.Target);
        Assert.Equal("AmbientIntensity", read.PropertyPath);
    }

    private static bool Near(float a, float b, float epsilon = 0.001f) =>
        System.Math.Abs(a - b) <= epsilon;
}
