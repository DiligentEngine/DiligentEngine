using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Scene;

/// What the camera preview should do this frame.
public struct CameraPreviewResolution
{
    /// The camera entity to preview; unassigned for none.
    public EntityHandle Target = EntityHandle.Invalid;

    /// Whether the preview renders this frame.
    public bool Visible;

    /// The caller should clear its pin: the pinned entity went stale.
    public bool Unpin;

    public CameraPreviewResolution()
    {
    }

    public CameraPreviewResolution(EntityHandle target, bool visible, bool unpin)
    {
        Target = target;
        Visible = visible;
        Unpin = unpin;
    }
}
