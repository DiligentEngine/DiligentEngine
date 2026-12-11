using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Spline;

/// Moves its entity along ANOTHER entity's spline at a constant speed.
///
/// The distance is serialized, so an authored start offset survives a save. A follow that does not
/// loop stops at the end; a closed curve always wraps, whatever the flag says.
[SerializableComponent("path_follow")]
[DisplayName("Path Follow")]
[Category("Utility")]
[Description("Moves the entity along another entity's spline at a set speed, optionally facing its direction.")]
public struct PathFollowComponent : ISerializable
{
    /// The entity carrying the spline.
    public EntityRef Spline = new EntityRef();

    /// World units per second along the curve.
    public float Speed = 1.0f;

    /// Where along the curve it currently is.
    public float Distance;

    public bool Playing = true;

    public bool Loop = true;

    /// Face -Z along the curve direction.
    public bool AlignToTangent = true;

    public PathFollowComponent()
    {
    }

    public void Serialize(ISerializer ar)
    {
        SerializeValue(ar, "spline", ref Spline.Id);
        SerializeValue(ar, "speed", ref Speed);
        SerializeValue(ar, "distance", ref Distance);
        SerializeValue(ar, "playing", ref Playing);
        SerializeValue(ar, "loop", ref Loop);
        SerializeValue(ar, "alignToTangent", ref AlignToTangent);
    }
}
