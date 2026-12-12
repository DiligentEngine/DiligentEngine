using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using System.Runtime.InteropServices;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Editor.Scene;

/// One reflected field's value, remembered so a removed component that has no serialized form can
/// still come back with its values.
public sealed class PropertySnapshot
{
    public string Name = string.Empty;
    public object? Value;
}
