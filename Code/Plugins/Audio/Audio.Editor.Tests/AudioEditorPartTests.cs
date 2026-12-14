using Diligent.Audio.Pipeline;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Xunit;

namespace Diligent.Editor.Audio.Tests;

/// The audio editor's registration, which the Editor part runs as the plugin loads: the clip, sound
/// cue and bus layout pages, the sound files' import preview and the Game audio preference; and its
/// unregistration, as the plugin unloads, which takes every one back.
public sealed class AudioEditorPartTests
{
    private static bool HasPreference(EditorContext context)
    {
        foreach (EditorSettingsContribution contribution in context.EditorSettingsContributions)
        {
            if (contribution.Category == GameAudioEditorSettings.Category)
            {
                return true;
            }
        }

        return false;
    }

    [Fact]
    public void WhatTheAudioEditorAddsGoesWhenItIsUnregistered()
    {
        AssetPageServicesSource none = new AssetPageServicesSource();
        EditorContext context = new EditorContext();
        AudioEditorRegistration added = AudioEditor.Register(context, none);
        Assert.NotNull(context.Pages.FindFactory(typeof(AudioClipAsset)));
        Assert.NotNull(context.Pages.FindFactory(typeof(SoundCueAsset)));
        Assert.NotNull(context.Pages.FindFactory(typeof(AudioBusLayoutAsset)));
        Assert.NotNull(context.ImportPreviews.Find(typeof(AudioClipAsset)));
        Assert.True(HasPreference(context));

        AudioEditor.Unregister(context, added);
        Assert.Null(context.Pages.FindFactory(typeof(AudioClipAsset)));
        Assert.Null(context.Pages.FindFactory(typeof(SoundCueAsset)));
        Assert.Null(context.Pages.FindFactory(typeof(AudioBusLayoutAsset)));
        Assert.Null(context.ImportPreviews.Find(typeof(AudioClipAsset)));
        Assert.False(HasPreference(context));
    }
}
