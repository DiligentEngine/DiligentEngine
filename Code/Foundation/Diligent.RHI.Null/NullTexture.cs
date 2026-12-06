using Diligent.RHI;

namespace Diligent.RHI.Null;

public sealed class NullTexture : ITexture
{
    /// The device's Describe answers this. A property, where the Beef also exposed a pointer to
    /// the field, because its IDevice.Describe returned one; the C# one returns a nullable.
    public TextureDesc Desc { get; private set; }

    public void Initialize(TextureDesc desc) => Desc = desc;
}
