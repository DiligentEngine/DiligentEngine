using System;
using Diligent.Core.Serialization;
using Diligent.Settings;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Audio;

/// The audio plugin's project settings, read from the project's entry for the plugin when it loads
/// (PluginContext.Settings&lt;T&gt;) and edited in Project Settings.
public sealed class AudioSettings : ISerializable
{
    /// The cooked mixer (an AudioBusLayoutAsset) applied when the game's run starts; empty is the
    /// built-in neutral four buses.
    [Setting("Default bus layout", "AudioBusLayoutAsset", "(built-in)", "Audio")]
    public Guid DefaultBusLayoutId;

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "defaultBusLayoutId", ref DefaultBusLayoutId);
    }
}
