using System;
using Diligent.Behavior;
using Diligent.Engine.Audio;
using Diligent.Engine.Behavior;
using Diligent.Engine.Run;
using Diligent.Scenes;

/// Orchestra: on the dais, plays the evening's cues in turn, each for its while, and tells the
/// ball (the "Cue" event: 0 stroll, 1 gather, 2 dance). Guests follow the cue (Guest); a player
/// who does not stands out. The cue is replicated, so a joining player hears the same music: each
/// peer plays the cue's piece (sounds.py: a waltz, an air, a dance), crossfading from the last.
public sealed class Orchestra : EntityBehavior
{
    private const int Stroll = 0;

    private const int Gather = 1;

    private const int Dance = 2;

    private const float MusicVolume = 0.55f;

    private const float Crossfade = 2.0f;

    private static readonly Guid Waltz = new Guid("239a5b68-8c3c-4c3f-b8f4-54a3a2755d86");

    private static readonly Guid Air = new Guid("4f8baf02-095f-4041-b41a-2580a554f0db");

    private static readonly Guid DanceMusic = new Guid("e40044f8-8b57-46d5-827d-3d94c63b6ea2");

    /// Seconds of strolling.
    private float m_strollSeconds = 40.0f;

    /// Seconds of gathering to talk.
    private float m_gatherSeconds = 20.0f;

    /// Seconds of dancing.
    private float m_danceSeconds = 25.0f;

    /// The cue playing now (0 stroll, 1 gather, 2 dance). Replicated.
    private int m_cue;

    private float m_left;

    private int m_told = -1;

    private int m_step;

    public Orchestra()
    {
        Properties.Bind("strollSeconds", () => m_strollSeconds, v => m_strollSeconds = v);
        Properties.Bind("gatherSeconds", () => m_gatherSeconds, v => m_gatherSeconds = v);
        Properties.Bind("danceSeconds", () => m_danceSeconds, v => m_danceSeconds = v);
        Properties.Bind("cue", () => m_cue, v => m_cue = v, replicated: true);
    }

    private bool IsClient => FindService<NetworkController>()?.IsClient ?? false;

    public override void OnStart() => m_left = m_strollSeconds;

    public override void OnUpdate(float deltaTime)
    {
        if (!IsClient)
        {
            m_left -= deltaTime;
            if (m_left <= 0.0f)
            {
                // The evening's order: stroll, gather, stroll, dance, round again.
                m_step = (m_step + 1) % 4;
                m_cue = (m_step == 1) ? Gather : ((m_step == 3) ? Dance : Stroll);
                m_left = (m_cue == Gather) ? m_gatherSeconds
                    : ((m_cue == Dance) ? m_danceSeconds : m_strollSeconds);
            }
        }

        // Every peer tells its own ball when the (replicated) cue changes.
        if (m_cue == m_told)
        {
            return;
        }

        m_told = m_cue;
        Scene?.GetSystem<BehaviorSystem>()?.Emit("Cue", BehaviorValue.FromInt(m_cue));
        _ = FindService<RunAudio>()?.PlayMusic(
            (m_cue == Gather) ? Air : ((m_cue == Dance) ? DanceMusic : Waltz), Crossfade, MusicVolume);
    }
}
