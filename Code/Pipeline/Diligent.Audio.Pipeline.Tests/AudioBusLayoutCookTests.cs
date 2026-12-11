using System;
using Diligent.Audio.Resource;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.Math;

namespace Diligent.Audio.Pipeline.Tests;

/// The mixer's bus layout, from flat authored fields to the effect chain the engine runs.
///
/// FLAT on the authoring side on purpose: a page of numbers is what a person edits, and the builder
/// is what turns a lowpass frequency and a delay time into an ordered chain.
public sealed class AudioBusLayoutCookTests
{
    private const string Root = "scratch_audio_bus";
    private const string ProductType = "Diligent.Audio.Resource.AudioBusLayoutSource";

    /// The flat fields become an ORDERED chain, and a value outside its range is clamped rather than
    /// carried: a delay that feeds back above unity never decays.
    [Fact]
    public void TheFlatFieldsCookIntoAnOrderedEffectChain()
    {
        MakeRoot();
        try
        {
            AudioBusLayoutAsset asset = new AudioBusLayoutAsset();
            asset.Music.Volume = 0.5f;
            asset.UI.Muted = true;
            asset.Effects.LowpassHz = 3000.0f;
            asset.Effects.DelaySeconds = 0.2f;

            // Above unity, so the builder clamps it.
            asset.Effects.DelayDecay = 1.5f;

            CookAndBind(asset, layout =>
            {
                Assert.True(IsNear(layout.Layout[AudioBus.Music].Volume, 0.5f));
                Assert.True(layout.Layout[AudioBus.UI].Muted);

                AudioBusSettings effects = layout.Layout[AudioBus.Effects];
                Assert.Equal(2, effects.Effects.Count);

                // The order is the chain's: filters before the delay that follows them.
                Assert.Equal(AudioBusEffectKind.Lowpass, effects.Effects[0].Kind);
                Assert.True(IsNear(effects.Effects[0].FrequencyHz, 3000.0f));
                Assert.Equal(AudioBusEffectKind.Delay, effects.Effects[1].Kind);
                Assert.True(IsNear(effects.Effects[1].DelayDecay, 0.99f));
            });
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    /// Custom buses cook into their own named section, sparse slots fold down, and a name that would
    /// collide is SKIPPED rather than shadowing what it collides with.
    [Fact]
    public void CustomBusSlotsFoldDownAndCollisionsAreSkipped()
    {
        MakeRoot();
        try
        {
            AudioBusLayoutAsset asset = new AudioBusLayoutAsset();
            asset.Custom[0].Name = "drums";

            // A fixed parent, matched without case.
            asset.Custom[0].Parent = "effects";
            asset.Custom[0].Bus.Volume = 0.6f;
            asset.Custom[0].Bus.LowpassHz = 2500.0f;

            // A gap before it, which folds away.
            asset.Custom[2].Name = "quiet";

            // A custom bus under another.
            asset.Custom[2].Parent = "drums";
            asset.Custom[2].Bus.Muted = true;

            // A duplicate name.
            asset.Custom[4].Name = "drums";

            // And one shadowing a fixed bus.
            asset.Custom[5].Name = "Music";

            CookAndBind(asset, layout =>
            {
                Assert.Equal(2, layout.Layout.CustomBuses.Count);

                Assert.Equal("drums", layout.Layout.CustomBuses[0].Name);
                Assert.Equal("effects", layout.Layout.CustomBuses[0].Parent);
                Assert.True(IsNear(layout.Layout.CustomBuses[0].Settings.Volume, 0.6f));
                Assert.Single(layout.Layout.CustomBuses[0].Settings.Effects);
                Assert.Equal(AudioBusEffectKind.Lowpass,
                    layout.Layout.CustomBuses[0].Settings.Effects[0].Kind);

                Assert.Equal("quiet", layout.Layout.CustomBuses[1].Name);
                Assert.True(layout.Layout.CustomBuses[1].Settings.Muted);
            });
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    private static bool IsNear(float a, float b, float tolerance = 0.001f) =>
        Abs(a - b) <= tolerance;

    private static void MakeRoot()
    {
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        AudioPipeline.RegisterAll();
        AudioResources.RegisterAll();
    }

    /// Binds the cooked layout, running the body with it.
    private static void CookAndBind(AudioBusLayoutAsset asset,
        Action<AudioBusLayoutResource> body)
    {
        NativeFileSystem mount = new NativeFileSystem(Root);
        SerializerFactory serializers =
            (stream, mode) => new BinarySerializerContext(stream, mode);
        ContentDatabase database = new ContentDatabase(mount, serializers, "rasset");

        Instance? instance = database.RootGroup.CreateInstance("mixer", ProductType);
        Assert.NotNull(instance);

        AssetBuildContext context = new AssetBuildContext
        {
            Output = instance,
        };
        Assert.True(new AudioBusLayoutAssetBuilder().Build(asset, context).IsOk);

        using ResourceManager manager = new ResourceManager(database);
        manager.AddFactory(new AudioBusLayoutFactory());

        AudioBusLayoutResource? bound = manager.Bind<AudioBusLayoutResource>(instance.Id).Get;
        Assert.NotNull(bound);
        body(bound);
    }
}
