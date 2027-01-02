namespace Diligent.Materials.Pipeline;

using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Materials.Resource;
using Diligent.Pipeline.Core;

/// The authored material. Its source IS the runtime source, so writing it out IS the cook.
[Category("Materials")]
[DisplayName("Material")]
[Serialized]
public sealed partial class MaterialAsset : Asset
{
    public MaterialSource Source = new MaterialSource();
}
