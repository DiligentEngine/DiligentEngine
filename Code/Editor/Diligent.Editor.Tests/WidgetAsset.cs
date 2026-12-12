using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.Editor.Tests;

/// A concrete asset: the source file the base carries plus one setting.
[Serialized(1)]
public sealed partial class WidgetAsset : Asset
{
    public int Quality;
}
