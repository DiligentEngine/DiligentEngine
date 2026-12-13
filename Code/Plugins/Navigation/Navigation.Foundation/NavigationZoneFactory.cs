using System;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Resource;

namespace Navigation;

/// Builds a cooked zone into the loaded navmesh a zone component binds.
///
/// SYNCHRONOUS: loading a blob builds the backend's own mesh and adds its tiles, which is not
/// a pure function of the bytes and does not belong on a worker beside every other decode.
public sealed class NavigationZoneFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<NavigationZoneResource>();

    public Type CookedType => typeof(NavigationZoneSource);

    public object? Create(ResourceManager manager, Instance instance)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(instance);

        // Something else stored under this type name is not a zone rather than a zone that
        // failed to read.
        if (instance.ReadObject() is not NavigationZoneSource source)
        {
            return null;
        }

        NavigationZoneResource zone = new NavigationZoneResource();
        if (source.NavMeshBlob.Count > 0)
        {
            // A malformed blob leaves the mesh INVALID and the product still built, so the
            // bind resolves and the subsystem skips that zone rather than the load failing.
            _ = zone.Mesh.Load(CollectionsMarshal.AsSpan(source.NavMeshBlob));
        }

        return zone;
    }
}
