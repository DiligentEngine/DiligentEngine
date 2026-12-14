using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.Physics.Pipeline;

/// Authored surface properties.
[Category("Physics")]
[DisplayName("Physical Material")]
[Serialized]
public sealed partial class PhysicalMaterialAsset : Asset
{
    [Range(0.0f, 2.0f, 0.01f)]
    public float Friction = 0.5f;

    [Range(0.0f, 1.0f, 0.01f)]
    public float Restitution;

    [DisplayName("Density (kg/m^3)")]
    [Range(0.0f, 20000.0f, 1.0f)]
    public float Density = 1000.0f;
}
