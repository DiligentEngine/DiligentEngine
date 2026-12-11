using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.VG.Pipeline;

/// A vector image: a LINKED `.svg` in Sources/, like a UI document or a script. A UI theme names one
/// with `@icon name "{guid}"` and draws it with `svg(name, tint=...)`.
[DisplayName("Vector Image")]
[Category("Vector Graphics")]
[Serialized]
public sealed partial class VectorImageAsset : Asset
{
}
