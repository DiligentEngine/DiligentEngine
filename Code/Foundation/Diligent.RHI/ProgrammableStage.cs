namespace Diligent.RHI;

/// One programmable stage: a module, the function within it, and which stage it is. An empty
/// EntryPoint means the module's own (ShaderModuleDesc.EntryPoint); see ResolvedEntryPoint.
public struct ProgrammableStage
{
    public ShaderModuleHandle Module = ShaderModuleHandle.Invalid;
    public string? EntryPoint = null;
    public ShaderStage Stage = ShaderStage.None;

    public ProgrammableStage()
    {
    }

    /// A stage that runs its module's own entry point, the one the module was compiled for.
    public ProgrammableStage(ShaderModuleHandle module, ShaderStage stage)
    {
        Module = module;
        Stage = stage;
    }

    public ProgrammableStage(ShaderModuleHandle module, string? entryPoint, ShaderStage stage)
    {
        Module = module;
        EntryPoint = entryPoint;
        Stage = stage;
    }

    /// The entry point this stage runs: the one it names, else its module's own. Empty when
    /// neither says, which a backend refuses (a module of several entries needs the stage to
    /// choose).
    public readonly string? ResolvedEntryPoint(IDevice device)
    {
        if (!string.IsNullOrEmpty(EntryPoint))
        {
            return EntryPoint;
        }

        return Module.IsValid ? device.EntryPointOf(Module) : null;
    }

    /// The same, for a backend that holds the module itself: moduleEntryPoint is its own.
    public readonly string? ResolvedEntryPoint(string? moduleEntryPoint) =>
        string.IsNullOrEmpty(EntryPoint) ? moduleEntryPoint : EntryPoint;
}
