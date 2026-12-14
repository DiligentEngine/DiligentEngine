using Diligent.Core;

namespace Diligent.Engine.Audio;

/// One listener's world pose for a frame.
public struct ListenerPose
{
    public Float3 Position = new Float3(0.0f, 0.0f, 0.0f);
    public Float3 Forward = new Float3(0.0f, 0.0f, -1.0f);
    public Float3 Up = new Float3(0.0f, 1.0f, 0.0f);
    public Float3 Velocity = new Float3(0.0f, 0.0f, 0.0f);

    public ListenerPose()
    {
    }
}
