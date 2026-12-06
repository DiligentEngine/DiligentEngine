namespace Diligent.RHI;

public struct SamplerDesc
{
    public FilterMode MinFilter = FilterMode.Linear;
    public FilterMode MagFilter = FilterMode.Linear;
    public MipmapFilterMode MipmapFilter = MipmapFilterMode.Linear;
    public AddressMode AddressU = AddressMode.Repeat;
    public AddressMode AddressV = AddressMode.Repeat;
    public AddressMode AddressW = AddressMode.Repeat;
    public float MipLodBias = 0.0f;
    public float MinLod = 0.0f;

    /// A thousand rather than a real maximum: it is past any mip chain, so it means "no clamp"
    /// without needing to know the texture.
    public float MaxLod = 1000.0f;

    public ushort MaxAnisotropy = 1;

    /// Set to make this a COMPARISON sampler, which is what shadow map filtering uses. Null
    /// leaves it an ordinary one.
    public CompareFunction? Compare = null;

    public SamplerBorderColor BorderColor = SamplerBorderColor.TransparentBlack;
    public string? Label = null;

    public SamplerDesc()
    {
    }
}
