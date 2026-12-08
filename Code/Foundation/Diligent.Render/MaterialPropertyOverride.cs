using Diligent.Core;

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

    /// The bytes written: 4 for a float, 16 for a Float4.
    public uint Size = sizeof(float);

    public Float4 Value = new Float4(0, 0, 0, 0);
    public string? Name = null;

    public MaterialPropertyOverride()
    {
    }
}
