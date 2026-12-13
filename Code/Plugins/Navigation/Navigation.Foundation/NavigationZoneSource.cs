using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Navigation;

/// The cooked record for a zone: the serialized navmesh blob, and nothing else.
///
/// Baked in the ZONE'S own frame, which is where the runtime places it too: a navmesh baked in
/// one frame and queried in another puts every wall in the wrong place.
///
/// Version 2 was the Beef's, where the frame stamp left the record and the blob alone is what a
/// zone carries. The port keeps the number and writes the body through the generator, as every
/// cooked record here does, which is a DIFFERENT WIRE from the Beef's: a project's navmesh is
/// baked from its geometry, so it is reproduced rather than migrated.
[Serialized(2)]
public sealed partial class NavigationZoneSource
{
    /// The header and the Detour tiles behind it.
    /// A FIELD, not a property: a generated serializer body walks fields, and DLG0003 says so
    /// rather than letting the value quietly not be stored.
    public List<byte> NavMeshBlob = [];
}
