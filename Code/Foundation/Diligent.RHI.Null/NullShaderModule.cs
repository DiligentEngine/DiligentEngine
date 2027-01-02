namespace Diligent.RHI.Null;

using Diligent.RHI;

public sealed class NullShaderModule : IShaderModule
{
    public NullShaderModule(string? entryPoint) => EntryPoint = entryPoint;

    public string? EntryPoint { get; }
}
