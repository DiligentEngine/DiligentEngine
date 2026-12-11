using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.Shaders.Pipeline;

/// A custom shader: its logical name, ONE .hlsl file holding both stages (the file name a plain
/// asset carries, mount relative at cook time), and the entry point each stage's function is called
/// in it.
[Category("Rendering")]
[DisplayName("Shader")]
[Serialized]
public sealed partial class ShaderAsset : Asset
{
    /// How a material refers to this shader.
    [DisplayName("Name")]
    public string Name = string.Empty;

    [DisplayName("Vertex Entry Point")]
    [Description("The vertex stage's function in the file")]
    public string VertexEntryPoint = "VSMain";

    [DisplayName("Fragment Entry Point")]
    [Description("The fragment stage's function in the file")]
    public string FragmentEntryPoint = "PSMain";
}
