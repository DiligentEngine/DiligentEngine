using System.Collections.Generic;
using Diligent.Core.Serialization;
using static Diligent.Core.Serialization.Serializing;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Scene;

/// The settings section holding every scene's view state, one entry per scene edited.
[Serialized(3)]
public sealed partial class SceneViewSettings
{
    public List<SceneViewPref> Prefs = [];
}
