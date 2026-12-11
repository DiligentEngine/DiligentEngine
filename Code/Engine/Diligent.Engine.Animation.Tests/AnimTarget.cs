using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Animation.Tests;

/// What a clip animates in these tests: a vector and a scalar, so a track can be pointed at
/// either and a mismatched kind has somewhere to go wrong.
[SerializableComponent("anim_target")]
public struct AnimTarget : ISerializable
{
    public Float3 Position = new Float3(0, 0, 0);
    public float Value = 0.0f;

    public AnimTarget()
    {
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.Key("position");
        Serializing.Serialize(ar, ref Position);
        SerializeValue(ar, "value", ref Value);
    }
}
