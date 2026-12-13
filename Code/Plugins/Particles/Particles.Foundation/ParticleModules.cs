using Diligent.Core.Serialization;

namespace Particles;

/// Populates the serializable registry with every particle module, so a cooked effect can be
/// rebuilt from the type ids in its record.
///
/// [SerializableRegistry] reads the [Serialized] types declared in this project off the
/// declarations, which is why there is no hand kept list here.
[SerializableRegistry]
public static partial class ParticleModules
{
    /// Registers every module. Into the global registry unless another is given.
    ///
    /// Call once at startup, before loading a cooked particle effect.
    public static void RegisterModules(SerializableRegistry? registry = null)
    {
        SerializableRegistry target = registry ?? GlobalSerializableRegistry.Current;
        RegisterAll(target);

        // CollisionBehavior describes ITSELF rather than carrying [Serialized] (its fixed
        // shape arrays are not something the generated body can write), so the generated
        // RegisterAll cannot see it and it is named here.
        target.Register(TypeId.Of("Particles.CollisionBehavior"), () => new CollisionBehavior());
    }
}
