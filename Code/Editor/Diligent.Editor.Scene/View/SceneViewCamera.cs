using System.Collections.Generic;
using Diligent.Core;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Scene;

/// Where a scene page's editor camera stood, as much of it as is worth storing.
///
/// The camera itself is a live object with input state; this is the orbit framing, which is all a
/// reopened page needs to come back where it was left.
public struct SceneViewCamera
{
    public Float3 Position = Float3.Zero;
    public float Yaw;
    public float Pitch;
    public float FocusDistance = 12.0f;

    /// Whether the view draws without perspective.
    public bool Orthographic;

    public SceneViewCamera()
    {
    }
}
