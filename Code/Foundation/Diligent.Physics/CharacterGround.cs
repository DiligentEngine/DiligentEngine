namespace Diligent.Physics;

public enum CharacterGround : byte
{
    OnGround,

    /// Touching ground too steep to stand on, which is a slide rather than a stand.
    OnSteepGround,

    NotSupported,
    InAir,
}
