using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Audio;

/// The ears. The FIRST active one is the scene's primary; every active one collects, which is what
/// a split screen needs.
[SerializableComponent("audio.Listener")]
[DisplayName("Audio Listener")]
[Category("Audio")]
[Description("Hears the scene from the entity; the first active listener is the one used.")]
public struct AudioListenerComponent : ISerializable
{
    public bool IsActive = true;

    // ---- runtime ----

    [Hidden]
    public Float3 PreviousPosition = new Float3(0.0f, 0.0f, 0.0f);

    [Hidden]
    public bool HasPreviousPosition;

    public AudioListenerComponent()
    {
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "isActive", ref IsActive);
    }
}
