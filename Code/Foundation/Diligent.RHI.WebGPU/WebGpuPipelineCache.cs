using System;
using Diligent.Core;

namespace Diligent.RHI.WebGPU;

/// A pipeline cache that holds nothing.
///
/// WebGPU has no cache object, the browser or driver caching internally, and the RHI treats
/// caches as best effort. So creating one SUCCEEDS with an empty cache rather than failing:
/// pipelines ignore it and there is never any data to serve.
public sealed class WebGpuPipelineCache : IPipelineCache
{
    public uint GetDataSize() => 0;

    public Result GetData(Span<byte> outData) => Result.Ok;
}
