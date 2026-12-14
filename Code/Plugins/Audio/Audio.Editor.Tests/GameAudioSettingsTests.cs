using System;
using Diligent.Core.Serialization;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Engine.Audio;
using Diligent.Graphics;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Shell;
using Xunit;

using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Audio.Tests;

/// The editor's game audio preference is audio's: registering the audio pages offers it, it reads
/// and writes the user's editor settings, and its value reaches the audio of the host the Game tabs
/// play in, when it registers and on each change.
public sealed class GameAudioSettingsTests
{
    [Fact]
    public void TheAudioPagesBringThePreferenceKeptInTheUsersEditorSettings()
    {
        AssetPageServicesSource none = new AssetPageServicesSource();
        EditorContext context = new EditorContext();
        Assert.False(GameAudioEditorSettings.HearAllRunsPreference(context));

        SettingsStore store = new SettingsStore();
        context.UserEditorSettings = store;
        Assert.False(GameAudioEditorSettings.HearAllRunsPreference(context));

        AudioEditor.Register(context, none);
        EditorSettingsContribution? gameAudio = GameAudio(context);
        Assert.NotNull(gameAudio);
        Assert.Single(gameAudio.Bools);
        Assert.False(gameAudio.Bools[0].Get());

        // What the Preferences toggle does.
        gameAudio.Bools[0].Set(true);
        Assert.True(gameAudio.Bools[0].Get());
        Assert.True(GameAudioEditorSettings.HearAllRunsPreference(context));
        Assert.True(store.Find<GameAudioEditorSettings>()!.HearAllInstances);

        // Saved before the preference moved here, it still loads as it.
        Assert.True(SerializableRenames.TryCurrentName(
            "Diligent.Editor.Core.GameAudioEditorSettings", out string? current));
        Assert.Equal(typeof(GameAudioEditorSettings).FullName, current);
        context.UserEditorSettings = null;
    }

    [Fact]
    public void ThePreferenceReachesTheAudioOfTheHostTheGameTabsPlayIn()
    {
        using HostOnly host = new HostOnly();
        AudioSubsystem audio = host.Subsystems.RegisterSubsystem(new AudioSubsystem());
        AssetPageServicesSource source = new AssetPageServicesSource(() =>
            new AssetPageServices { Host = host });

        // Saved on: given to the host's audio as the pages register.
        EditorContext context = new EditorContext();
        SettingsStore store = new SettingsStore();
        store.Section<GameAudioEditorSettings>().HearAllInstances = true;
        context.UserEditorSettings = store;
        Assert.False(audio.HearAllRuns);
        AudioEditor.Register(context, source);
        Assert.True(audio.HearAllRuns);

        // Turned off in Preferences: the audio hears it at once.
        GameAudio(context)!.Bools[0].Set(false);
        Assert.False(audio.HearAllRuns);
        GameAudio(context)!.Bools[0].Set(true);
        Assert.True(audio.HearAllRuns);
        context.UserEditorSettings = null;
    }

    private static EditorSettingsContribution? GameAudio(EditorContext context)
    {
        foreach (EditorSettingsContribution contribution in context.EditorSettingsContributions)
        {
            if (contribution.Category == "Game audio")
            {
                return contribution;
            }
        }

        return null;
    }

    private sealed class HostOnly : IApplicationHost, IDisposable
    {
        public SubsystemManager Subsystems { get; } = new SubsystemManager();

        public IShell? Shell => null;

        public GraphicsDevice? Graphics => null;

        public RenderWindow? MainRenderWindow => null;

        public RenderWindow? OpenWindow(WindowSettings windowSettings,
            RenderWindowDesc renderDesc) => null;

        public void CloseWindow(RenderWindow? window)
        {
        }

        public void RequestExit(int code = 0)
        {
        }

        public void Dispose() => Subsystems.Dispose();
    }
}
