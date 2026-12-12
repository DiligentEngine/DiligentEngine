using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using System.Runtime.InteropServices;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Editor.Scene;

/// One serializable component of a captured entity: its manager's stable id and the bytes its
/// manager wrote, read back by whichever manager answers to that id.
public sealed class SubtreeComponentRecord
{
    public string TypeId = string.Empty;
    public List<byte> Blob { get; } = [];
}
