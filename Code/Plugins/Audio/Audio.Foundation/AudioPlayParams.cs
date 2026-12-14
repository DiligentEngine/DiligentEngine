using System;
using Diligent.Core;

namespace Diligent.Audio;

/// What one play asks for.
public struct AudioPlayParams
{
    public AudioBus Bus;

    /// BY NAME, when the applied layout has a custom bus so called: the voice routes there instead
    /// of the fixed bus above. An unknown name falls back to it, warned once, rather than refusing
    /// to play: content must never silence itself.
    ///
    /// BORROWED for the call; the engine copies what it keeps. A ReadOnlyMemory rather than the
    /// Beef's StringView, because a struct field cannot be a span.
    public ReadOnlyMemory<char> BusName;

    /// Multiplied with the clip's own authored gain.
    public float Volume;

    /// Real resampling, not a number that is stored and ignored.
    public float Pitch;

    /// Minus one left to plus one right, for a voice that is not spatial.
    public float Pan;

    /// Combined with the clip's own intent rather than replacing it.
    public bool Loop;

    /// Higher wins when the pool is full.
    public byte Priority;

    /// The scene this belongs to, for pausing and teardown. Nought is global.
    public ulong SceneGroup;

    /// The run a scene less voice belongs to (a game script's one shot): it routes through the
    /// run's groups, so the run's stop, pause, mute and bus gains reach it. Ignored when
    /// SceneGroup is set, since the scene group knows its run. Nought is outside every run.
    public ulong RunGroup;

    public bool StartPaused;

    /// Where in the clip the voice starts, in seconds (a sound a sequence enters part way
    /// through). A streamed clip may land at the nearest block its codec can seek to.
    public float StartSeconds;

    /// Whether a play of the same clip within the merge window folds into the one already going,
    /// which is what keeps a shotgun's pellets from stacking into one loud crack.
    ///
    /// A PERSISTENT SOURCE must opt out: several authored emitters playing one clip in the same
    /// instant are distinct voices at distinct places, and merging them silences all but one.
    public bool AllowDedupe;

    /// Nought to one. A splitter after the voice's chain feeds the scene's send reverb in parallel
    /// with the dry path, scaled by this. Nought splices no splitter at all. It needs a scene
    /// group, the send reverb being per scene.
    public float ReverbSend;

    // ---- spatial ----

    public bool Spatial;

    /// The cutoff glides from fully open at the near distance down to this by the far one, which
    /// is what makes a distant sound muffled rather than merely quiet. Nought puts no filter in
    /// the chain at all.
    public float DistanceLowpassHz;

    public Float3 Position;

    /// Feeds the pitch shift of movement, from the frame's own transform delta.
    public Float3 Velocity;

    public float MinDistance;
    public float MaxDistance;
    public AudioAttenuationModel AttenuationModel;
    public float Rolloff;
    public float DopplerFactor;

    public float ConeInnerAngleDegrees;
    public float ConeOuterAngleDegrees;
    public float ConeOuterGain;

    public AudioPlayParams()
    {
        Bus = AudioBus.Effects;
        BusName = default;
        Volume = 1.0f;
        Pitch = 1.0f;
        Pan = 0.0f;
        Loop = false;
        Priority = 128;
        SceneGroup = 0;
        RunGroup = 0;
        StartPaused = false;
        StartSeconds = 0.0f;
        AllowDedupe = true;
        ReverbSend = 0.0f;
        Spatial = false;
        DistanceLowpassHz = 4000.0f;
        Position = new Float3(0, 0, 0);
        Velocity = new Float3(0, 0, 0);
        MinDistance = 1.0f;
        MaxDistance = 100.0f;
        AttenuationModel = AudioAttenuationModel.Inverse;
        Rolloff = 1.0f;
        DopplerFactor = 1.0f;
        ConeInnerAngleDegrees = 360.0f;
        ConeOuterAngleDegrees = 360.0f;
        ConeOuterGain = 0.0f;
    }
}
