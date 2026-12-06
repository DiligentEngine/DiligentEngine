using Diligent.RHI;

namespace Diligent.RHI.Null;

public sealed class NullShaderModule : IShaderModule
{
    public NullShaderModule(string? entryPoint) => EntryPoint = entryPoint;

    public string? EntryPoint { get; }
}
