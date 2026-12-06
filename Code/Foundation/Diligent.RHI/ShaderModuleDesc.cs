using System;

namespace Diligent.RHI;

public struct ShaderModuleDesc
{
    /// The blob, in the device's PreferredShaderFormat. Bytecode for SPIR-V and DXIL, and source
    /// text for WGSL.
    public ReadOnlyMemory<byte> Code = default;

    public string? Label = null;

    /// The entry point the code was compiled for (VSMain, or main for the engine's own shaders);
    /// a ProgrammableStage that names none uses it. Empty for a module that holds several
    /// entries: every stage built from it must then name its own.
    public string? EntryPoint = null;

    public ShaderModuleDesc()
    {
    }
}
