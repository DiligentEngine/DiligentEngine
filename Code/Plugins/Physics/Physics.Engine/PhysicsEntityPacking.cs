using Diligent.Scenes;

namespace Diligent.Engine.Physics;

/// Packing an entity handle into a body's user word, and back.
///
/// The whole handle rides, index and generation both, so the reverse map is LOSSLESS. An
/// identity's low bits would not be: two entities can share them, and a contact would then name
/// the wrong one.
public static class PhysicsEntityPacking
{
    public static ulong PackEntity(EntityHandle entity) =>
        ((ulong)entity.Index << 32) | entity.Generation;

    public static EntityHandle UnpackEntity(ulong value) =>
        new EntityHandle((uint)(value >> 32), (uint)(value & 0xFFFFFFFF));
}
