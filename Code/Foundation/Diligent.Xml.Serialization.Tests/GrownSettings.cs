using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.Xml.Serialization.Tests;

/// A settings shape that grew: Extras was appended after files were saved without it.
///
/// `partial` because the generator adds the Serialize body to another part of the declaration,
/// where Beef's comptime could add it to any type at all.
[Serialized(1)]
internal sealed partial class GrownSettings
{
    public int Size;

    public string Name = string.Empty;

    [Appended]
    public List<Guid> Extras = [];

    [Appended]
    public float Scale = 1.0f;
}
