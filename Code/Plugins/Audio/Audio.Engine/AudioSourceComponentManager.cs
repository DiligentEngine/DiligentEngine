using Diligent.Resource;
using Diligent.Scenes;

namespace Diligent.Engine.Audio;

/// The pool of audio sources.
///
/// The Beef also created and freed each component's bus name here, a component being a struct in a
/// packed pool that cannot own heap data itself; a C# string needs neither.
public sealed class AudioSourceComponentManager
    : ResourceBindingComponentManager<AudioSourceComponent>
{
    /// BORROWED: the scene's audio system while the scene plays, else null.
    private IAudioReleaser? m_releaser;

    public void SetReleaser(IAudioReleaser? releaser) => m_releaser = releaser;

    /// A removed source's voice stops with it.
    ///
    /// The base sweeps the components through here on teardown; mid teardown the audio system may
    /// be gone, so no voice is handed over then.
    protected override void OnComponentDestroyed(ref AudioSourceComponent component,
        EntityHandle entity)
    {
        if ((m_releaser != null) && component.Voice.IsValid)
        {
            m_releaser.ReleaseVoice(component.Voice);
        }

        component.Voice = default;
        ResourceHold.Drop(ref component.VoiceHold);
    }
}
