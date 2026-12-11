using System;
using System.Collections.Generic;
using Diligent.Audio;
using Diligent.Engine.Audio;
using Diligent.Engine.GUI;
using Diligent.Engine.Run;
using Diligent.Engine.Scenes;
using Diligent.Fonts.Resource;
using Diligent.Profiling;
using Diligent.Resource;
using Diligent.Run;
using Diligent.Runtime;
using Diligent.Scenes;
using Diligent.Textures.Resource;
using Xunit;

namespace Diligent.Engine.DefaultApp.Tests;

/// Every game has the engine's GUI: registered on the host's context, resolving guids through the
/// game's resource manager, and each run getting a screen tier of its own that goes when the run
/// does.
///
/// THE BEEF ALSO COUNTED THE `Gui` FACADES, one per run, which a run's scripts were given. The
/// facades are gone with the scripting; the per-run TIERS, which is what the facade resolved to,
/// are what the case asks about now.
[Collection("DefaultApp")]
public sealed class GuiWiringTests
{
    [Fact]
    public void EveryGameHasTheGuiAndItResolvesGuidsThroughTheGamesResourceManager()
    {
        using EmptyProject project = new EmptyProject("scratch_defaultapp_gui_wiring");
        ResourceManager resources = project.Resources;
        using StubHost host = new StubHost();
        using DefaultApplication app = new DefaultApplication();
        app.Configure(host);
        host.Subsystems.Startup();
        app.OnStartup(host);
        Assert.NotNull(app.Gui);
        Assert.Same(app.Gui, host.Subsystems.GetSubsystem<GuiSubsystem>());
        app.AttachResourceManager(resources, host);
        Assert.Same(resources, app.Gui.Resources.GetResourceManager());
        app.AttachResourceManager(null, host);
        Assert.Null(app.Gui.Resources.GetResourceManager());

        host.Subsystems.Shutdown();
        app.OnShutdown(host);
    }

    [Fact]
    public void AReleasedRunsScreenTierGoesWithIt()
    {
        using StubHost host = new StubHost();
        using DefaultApplication app = new DefaultApplication();
        app.Configure(host);
        host.Subsystems.Startup();
        app.OnStartup(host);
        app.Gui!.RunScreens = true;

        ApplicationRun? instance = app.CreateInstance(true);
        Assert.NotNull(instance);
        Assert.True(!ReferenceEquals(app.Gui.ScreenRootFor(instance), app.Gui.ScreenRoot),
            "an extra run's own tier");
        Assert.Equal(1, app.Gui.RunScreenCount);
        app.ReleaseInstance(instance);
        Assert.True(app.Gui.RunScreenCount == 0, "its screen tier gone with it");

        host.Subsystems.Shutdown();
        app.OnShutdown(host);
    }

    /// The overlay's widgets hold the GUI's element tables, and the host belongs to the app, so
    /// leaving it to the app's teardown let its nodes release tables the GUI had already freed, as
    /// the player exited under --profile-overlay. OnShutdown ends it.
    [Fact]
    public void ShutdownTakesTheProfilerOverlayDownWithTheGuiItDrewOn()
    {
        using StubHost host = new StubHost();
        using DefaultApplication app = new DefaultApplication();
        app.Configure(host);
        host.Subsystems.Startup();
        app.OnStartup(host);
        Assert.NotNull(app.Gui);
        Assert.True(!app.HasProfilerOverlay, "nothing until something asks for it");

        // F3, or --profile-overlay at the start.
        app.ProfilerOverlay.Show(app.Gui);
        Assert.True(app.HasProfilerOverlay);

        host.Subsystems.Shutdown();
        app.OnShutdown(host);
        Assert.True(!app.HasProfilerOverlay, "gone here, not with the app");
    }
}

/// A run's audio: its bus volumes and mutes are the run's own and its music stop is its run's,
/// while one outside every run works the engine's buses. The audio subsystem offers a RunAudio per
/// run among the run's services.
[Collection("DefaultApp")]
public sealed class RunAudioBusesTests
{
    [Fact]
    public void ARunsAudioSetsItsRunsBusesAndStopsItsRunsMusic()
    {
        AudioEngineSettings settings = new AudioEngineSettings
        {
            Headless = true,
            DedupeWindowSeconds = 0.0f,
        };
        AudioSubsystem audio = new AudioSubsystem(settings);
        SubsystemManager context = new SubsystemManager();
        _ = context.RegisterSubsystem(audio);
        context.Startup();
        try
        {
            AudioEngine engine = audio.Engine!;

            // An ApplicationRun is the real one.
            using TestRun run = new TestRun();
            RunAudio inRun = new RunAudio(audio, () => null, run);
            RunAudio outside = new RunAudio(audio, () => null);

            // In a run the bus volumes and mutes are the run's: the editor's buses do not move.
            inRun.SetBusVolume(AudioBus.Music, 0.5f);
            inRun.SetBusMuted(AudioBus.Effects, true);
            ulong group = audio.FindRunGroup(run);
            Assert.True(group != 0, "the run's group was made on first use");
            Assert.Equal(0.5f, engine.RunBusVolume(group, AudioBus.Music));
            Assert.True(engine.RunBusMuted(group, AudioBus.Effects));
            Assert.Equal(1.0f, engine.BusVolume(AudioBus.Music));
            Assert.False(engine.BusMuted(AudioBus.Effects));
            Assert.Equal(0.5f, inRun.BusVolume(AudioBus.Music));
            Assert.True(inRun.BusMuted(AudioBus.Effects));

            // Outside every run, the engine's.
            outside.SetBusVolume(AudioBus.Music, 0.75f);
            Assert.Equal(0.75f, engine.BusVolume(AudioBus.Music));
            Assert.Equal(0.75f, outside.BusVolume(AudioBus.Music));
            Assert.True(inRun.BusVolume(AudioBus.Music) == 0.5f, "the run keeps its own");

            // The run's music stops through its own, not the music outside the run.
            AudioClip clip = MakeToneClip(2.0f);
            AudioClip other = MakeToneClip(2.0f, 4000);
            VoiceHandle runMusic = audio.PlayMusic(clip, 0.0f, 1.0f, group);
            VoiceHandle editorMusic = audio.PlayMusic(other, 0.0f);
            Assert.True(runMusic.IsValid && editorMusic.IsValid);
            inRun.StopMusic(0.05f);
            for (int i = 0; i < 3; i++)
            {
                audio.Update(0.1f);
            }

            Assert.False(engine.IsValidHandle(runMusic));
            Assert.True(engine.IsPlaying(editorMusic));
            context.Shutdown();
        }
        finally
        {
            // The context drives a registered subsystem but does not own it: it goes first.
            context.Dispose();
            audio.Dispose();
        }
    }

    /// A sine encoded as a real wav, decoded as a cooked clip would be.
    private static AudioClip MakeToneClip(float seconds, uint sampleRate = 8000)
    {
        List<short> samples = [];
        for (int frame = 0; frame < (int)(seconds * sampleRate); frame++)
        {
            samples.Add((short)(0.5f
                * MathF.Sin(2.0f * 3.14159265f * 440.0f * frame / sampleRate) * 32000.0f));
        }

        AudioClip clip = new AudioClip();
        Assert.True(AudioCodec.EncodeWav(samples.ToArray(), 1, sampleRate, clip.EncodedData));
        Assert.True(AudioCodec.Probe(clip.EncodedBytes, out AudioClipMetadata metadata));
        clip.Channels = metadata.Channels;
        clip.SampleRate = metadata.SampleRate;
        clip.FrameCount = metadata.FrameCount;
        clip.DurationSeconds = metadata.DurationSeconds;
        return clip;
    }

    /// A run of its own (an ApplicationRun is the real one).
    private sealed class TestRun : RunBase
    {
        public TestRun()
            : base("test")
        {
        }
    }
}

/// The runtime's factory set is the engine composition's: attaching a manager registers every
/// factory the composition describes and this host's services allow.
///
/// The incident the pins guard: a factory existed and was tested on its own, but NO host ever
/// registered it, so binding that product failed silently in every runtime. It was masked in the
/// editor by a development tree fallback and visible only in an export, which has no source tree.
/// The count is the composition's now, so a factory a domain declares can no longer be left
/// behind; the pins keep the incident's class of failure loud.
[Collection("DefaultApp")]
public sealed class StandardFactoriesTests
{
    [Fact]
    public void AttachingAManagerRegistersTheCompositionsHeadlessSetWithThePins()
    {
        // Nothing in the database: nothing here resolves an asset, and the set of factories is
        // what is being measured.
        using EmptyProject project = new EmptyProject("scratch_defaultapp_factories");
        ResourceManager resources = project.Resources;
        using StubHost host = new StubHost();

        using DefaultApplication app = new DefaultApplication();
        app.AttachResourceManager(resources, host);

        // The runtime's set IS the composition's headless set: what a host with no device and no
        // shader system can create. A factory a domain declares is in both by construction.
        using ResourceFactorySet headless = new ResourceFactorySet();
        Composition.EngineComposition.CreateFactories(headless, new NoResourceServices());
        List<ResourceFactoryDesc> descriptions = [];
        Composition.EngineComposition.FactoryDescriptions(descriptions);
        Assert.True(resources.FactoryCount == headless.Count,
            $"{resources.FactoryCount} factories");
        Assert.Equal(descriptions.Count - 2, resources.FactoryCount);
        foreach (IResourceFactory factory in headless.Factories)
        {
            Assert.True(resources.HasFactory(factory.ProductTypeId));
        }

        // And the app reports the two it skipped, each by the service it wanted.
        Assert.Equal(2, app.Factories.Skipped.Count);

        // The incident pin: the cooked default interface font must be constructible in every
        // runtime host, a shipped player having no development tree to fall back on.
        Assert.True(resources.HasFactory(ResourceManager.ProductTypeIdOf<Font>()));

        // The heightfield a collider or a terrain names is the engine's (physics registers it);
        // the terrain's own resources come with the terrain plugin.
        Assert.True(resources.HasFactory(
            ResourceManager.ProductTypeIdOf<Heightfield.Heightfield>()));

        // And the device gating, documented: no graphics device on the host means no texture
        // factory.
        Assert.False(resources.HasFactory(ResourceManager.ProductTypeIdOf<Texture>()));
    }

    /// Shutdown destroys the factories while the device is alive (the texture factory holds it),
    /// not with the application. A borrowed manager outlives the application, so it is left holding
    /// none of them rather than pointers to destroyed ones.
    [Fact]
    public void ShutdownDestroysTheFactoriesAndABorrowedManagerForgetsThem()
    {
        using EmptyProject project = new EmptyProject("scratch_defaultapp_factories_shutdown");
        ResourceManager resources = project.Resources;
        using StubHost host = new StubHost();
        using DefaultApplication app = new DefaultApplication();
        app.AttachResourceManager(resources, host);
        Assert.True(resources.FactoryCount > 0);
        Assert.Equal(resources.FactoryCount, app.Factories.Count);

        app.OnShutdown(host);
        Assert.Equal(0, app.Factories.Count);
        Assert.Equal(0, resources.FactoryCount);
        Assert.False(resources.HasFactory(ResourceManager.ProductTypeIdOf<Font>()));
    }
}

/// The application's profiler overlay (on the GUI): off until shown, then on the GUI's overlay
/// layer taking no pointer (so the layer stays passive), the profiler armed while it shows and its
/// views reading the frames that end; hidden, it leaves the layer and lets the profiler go.
[Collection("DefaultApp")]
public sealed class ProfilerOverlayHostTests
{
    [Fact]
    public void OffUntilShownThenOnTheOverlayLayerArmedAndReading()
    {
        using SubsystemManager context = new SubsystemManager();
        SceneSubsystem scenes = context.AddSubsystem<SceneSubsystem>();
        using SceneManager sceneManager = new SceneManager();
        scenes.RegisterManager(sceneManager);
        using GuiSubsystem gui = new GuiSubsystem(null);
        _ = context.RegisterSubsystem(gui);
        context.Startup();

        Profiler profiler = new Profiler();
        using ProfilerOverlayHost host = new ProfilerOverlayHost(profiler);
        int before = gui.OverlayCount;
        Assert.False(host.Shown);
        Assert.Null(host.Overlay);
        Assert.False(profiler.Armed);

        host.Toggle(gui);
        Assert.True(host.Shown);
        Assert.NotNull(host.Overlay);
        Assert.Equal(before + 1, gui.OverlayCount);
        Assert.Same(gui.OverlayLayer, host.Overlay.Parent);
        Assert.True(!host.Overlay.HitTestVisible,
            "the layer stays passive: the game keeps the pointer");
        Assert.True(profiler.Armed);

        // A frame recorded while shown reaches its views at the next refresh.
        profiler.BeginFrame();
        Assert.True(profiler.BeginScope("Update"));
        profiler.EndScope();
        profiler.EndFrame();
        host.Refresh();
        Assert.Single(host.Overlay.Scopes);
        Assert.Equal("Update", host.Overlay.Scopes[0].Name);

        host.Toggle(gui);
        Assert.False(host.Shown);
        Assert.Equal(before, gui.OverlayCount);
        Assert.False(profiler.Armed);

        // Shown again: the same overlay, and once only.
        host.Show(gui);
        host.Show(gui);
        Assert.Equal(before + 1, gui.OverlayCount);
        host.Hide();
        Assert.False(profiler.Armed);
    }
}
