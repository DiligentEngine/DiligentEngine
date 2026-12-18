using System;
using Diligent.Core;
using Diligent.Materials;

namespace Diligent.Render;

/// One material property set for one mesh alone, borrowed into its draw from the owner: the draw's
/// material in `Slot` gets an instance of its own carrying `Value`, as the material authors it (a
/// colour sRGB rgba, an HDR colour sRGB rgb with its intensity in w).
///
/// The Beef held `Name` as a borrowed `String` the owner kept and freed. A C# string reference
/// carries its own lifetime, so nothing is borrowed and nothing has to outlive the draw.
public struct MaterialPropertyOverride
{
    public uint Slot = 0;

    /// The bytes written: 4 for a float, 8 for a Float2, 12 for a Float3, 16 for a Float4.
    public uint Size = sizeof(float);

    public Float4 Value = new Float4(0, 0, 0, 0);
    public string? Name = null;

    public MaterialPropertyOverride()
    {
    }

    /// Writes the value into `instance` at its width: a material instance refuses a write wider
    /// than its property, so a float3 written as a Float4 would leave it as it was.
    public readonly void ApplyTo(MaterialInstance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        if (Name == null)
        {
            return;
        }

        switch (Size)
        {
            case sizeof(float):
                instance.SetFloat(Name, Value.X);
                break;
            case 2 * sizeof(float):
                instance.SetFloat2(Name, new Float2(Value.X, Value.Y));
                break;
            case 3 * sizeof(float):
                instance.SetFloat3(Name, new Float3(Value.X, Value.Y, Value.Z));
                break;
            default:
                instance.SetFloat4(Name, Value);
                break;
        }
    }
}
