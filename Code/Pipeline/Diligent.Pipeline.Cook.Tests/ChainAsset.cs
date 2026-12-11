using System;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.Pipeline.Cook.Tests;

/// An asset that READS one instance and REFERENCES another, which is the whole point: the two kinds
/// of dependency behave differently and a case needs both in one place to see it.
[Serialized]
public partial class ChainAsset : Asset
{
    public Guid ReadDep = Guid.Empty;
    public Guid RefDep = Guid.Empty;

    /// It declares its "payload" stream, a sidecar its envelope's hash does not cover.
    public bool Streamed;
}
