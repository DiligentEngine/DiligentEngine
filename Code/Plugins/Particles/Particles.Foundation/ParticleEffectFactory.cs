using System;
using Diligent.Content;
using Diligent.Resource;

namespace Particles;

/// Reads a cooked effect and resolves what it references.
///
/// SYNCHRONOUS: those binds ARE the effect's dependency edges, and an edge is the manager's to
/// write on the thread that owns it. Each referenced asset still loads asynchronously on its
/// own.
public sealed class ParticleEffectFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<ParticleEffectResource>();

    public Type CookedType => typeof(ParticleEffectResource);

    public object? Create(ResourceManager manager, Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        if (instance.ReadObject() is not ParticleEffectResource resource)
        {
            return null;
        }

        resource.ResolveReferences(manager);
        return resource;
    }
}
