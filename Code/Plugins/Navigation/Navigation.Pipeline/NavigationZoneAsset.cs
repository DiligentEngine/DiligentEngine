using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Navigation;

/// The baked navmesh for one zone.
///
/// The blob is deliberately NOT stored inline: it is bulk, and the envelope can be text. It
/// travels in a sidecar stream beside the envelope instead, and NavigationZoneStorage is what
/// keeps the two in step.
///
/// Zones are authored in the scene, so the file name a plain asset carries goes unused.
[DisplayName("Navigation Zone")]
[Serialized(1)]
public sealed partial class NavigationZoneAsset : Asset
{
    /// The baked navmesh, being its header and its tiles. FILLED FROM THE SIDECAR on load, and
    /// skipped by the generated body because it is marked as not serialized.
    [NotSerialized]
    public List<byte> NavMeshBlob = [];
}
