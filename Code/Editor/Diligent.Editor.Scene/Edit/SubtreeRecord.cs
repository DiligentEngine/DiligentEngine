using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using System.Runtime.InteropServices;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Editor.Scene;

/// One entity of a captured subtree, parents before children.
///
/// `Id` is the ORIGINAL guid: a paste mints fresh ids and uses it only to relink parents within the
/// records, while a destroy's undo recreates the entity under it. `Parent` is nil for the subtree
/// root in a clipboard capture, and the actual parent, which may lie outside the subtree, in a
/// destroy record.
public sealed class SubtreeRecord
{
    public Guid Id;
    public Guid Parent;
    public string Name = string.Empty;
    public Transform Local = new Transform();
    public bool Active = true;
    public List<SubtreeComponentRecord> Components { get; } = [];
}
