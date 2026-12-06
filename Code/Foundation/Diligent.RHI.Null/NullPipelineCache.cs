using System;
using Diligent.Core;
using Diligent.RHI;

namespace Diligent.RHI.Null;

/// A cache that stores nothing and reports nothing, which is a legitimate cache: a driver that
/// does not recognise the blob is expected to ignore it.
public sealed class NullPipelineCache : IPipelineCache
{
    public uint GetDataSize() => 0;

    /// Succeeds writing nothing, matching the zero size reported above.
    public Result GetData(Span<byte> outData) => Result.Ok;
}
