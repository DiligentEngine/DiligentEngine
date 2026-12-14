using Diligent.Resource;
using Diligent.Sequencing;

namespace Diligent.Engine.Audio;

/// The audio's sequence track kinds, as a resource module so every composition that reads sequences
/// with the audio knows them; the sequence libraries know nothing of audio.
public static class AudioSequenceTracks
{
    private static ResourceModule? s_module;

    public static ResourceModule Module =>
        s_module ??= new ResourceModule("audio.sequence", Register, null);

    /// Idempotent; call before reading a sequence that may hold one.
    public static void Register()
    {
        SequenceTracks.RegisterTypes();
        SequenceTracks.Register<SoundSequenceTrack>();
    }
}
