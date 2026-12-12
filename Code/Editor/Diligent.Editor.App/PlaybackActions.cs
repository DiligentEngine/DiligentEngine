using System;
using Diligent.Editor.Core;

namespace Diligent.Editor.App;

/// The playback actions over any IPlaybackPage: playback.play (a toggle, checked while playing:
/// start, pause, resume), playback.stop (stop and rewind) and playback.restart. A page binds its
/// transport's buttons to them (BindAction).
public static class PlaybackActions
{
    public static void Register(EditorActionRegistry actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        EditorActionDeclaration play = new EditorActionDeclaration("playback.play", "Play",
            "Play, pause or resume the page's preview")
        {
            Kind = EditorActionKind.Toggle,
            Enabled = static page => (page is IPlaybackPage playback) && playback.CanPlay,
            Checked = static page => (page is IPlaybackPage playback) && playback.IsPlaying,
            Execute = static page =>
            {
                if (page is IPlaybackPage playback)
                {
                    if (playback.IsPlaying)
                    {
                        playback.Pause();
                    }
                    else
                    {
                        playback.Play();
                    }
                }
            },
        };
        actions.Register(play);

        EditorActionDeclaration stop = new EditorActionDeclaration("playback.stop", "Stop",
            "Stop the page's preview and rewind it")
        {
            Enabled = static page => (page is IPlaybackPage playback) && playback.CanPlay,
            Execute = static page => (page as IPlaybackPage)?.StopPlayback(),
        };
        actions.Register(stop);

        EditorActionDeclaration restart = new EditorActionDeclaration("playback.restart",
            "Restart", "Play the page's preview from the start")
        {
            Enabled = static page => (page is IPlaybackPage playback) && playback.CanPlay,
            Execute = static page => (page as IPlaybackPage)?.Restart(),
        };
        actions.Register(restart);
    }
}
