using System;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Samples.Framework;

/// Compiling HLSL straight to a shader module.
///
/// The samples have no shader system: an RHI sample's shaders are files under Data/Samples/RHI
/// (SampleShaders), and a sample wants a module back. This is the one call that compiles one, and
/// it is where the target is decided so no sample has to remember it; the rest is
/// CompileOptions.Direct, which a cooked pack of the same file takes too.
public static class ShaderHelpers
{
    /// Compiles HLSL and creates the module for it.
    ///
    /// The TARGET follows the device: DXIL for DX12, SPIR-V everywhere else. A sample never states
    /// which, so the same source runs on either backend.
    public static Result<ShaderModuleHandle> CompileToModule(ShaderCompiler compiler,
        IDevice device, ReadOnlySpan<byte> hlsl,

        // QUALIFIED: Diligent.RHI has its own ShaderStage, a bit field naming a SET of stages, and
        // a compile targets exactly one.
        Shaders.ShaderStage stage, string entryPoint, string label, string shaderModel = "6_0")
    {
        ArgumentNullException.ThrowIfNull(compiler);
        ArgumentNullException.ThrowIfNull(device);

        bool isDX12 = device.Type == DeviceType.DX12;
        ShaderTarget target = isDX12 ? ShaderTarget.DXIL : ShaderTarget.SPIRV;

        // The options a cooked pack of the same file uses too (Tools.ShaderPack --entries): only a
        // SPIR-V target takes the shifts, DX12 having register spaces natively.
        CompileOptions options = CompileOptions.Direct(target, shaderModel,
            device.Type == DeviceType.WebGPU);
        options.SourceName = label;

        CompileResult compiled = compiler.Compile(hlsl, stage, entryPoint, target, options);
        if (!compiled.Success)
        {
            Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Samples.Framework: shader compile failed ({label}): {compiled.Messages}"));
            return ErrorCode.Unknown;
        }

        ShaderModuleDesc desc = new ShaderModuleDesc
        {
            Code = compiled.Bytecode ?? [],
            Label = label,
            EntryPoint = entryPoint,
        };

        return device.CreateShaderModule(desc);
    }
}
