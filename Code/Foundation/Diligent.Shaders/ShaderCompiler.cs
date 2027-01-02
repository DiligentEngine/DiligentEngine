namespace Diligent.Shaders;

using global::System;
using global::System.Collections.Generic;
using global::System.Globalization;
using global::System.Text;
using Diligent.Core;
using Dxc;

/// Compiles HLSL to SPIR-V or DXIL through DXC.
///
/// Stateless with respect to shaders: it holds only the DXC interfaces, and everything about
/// a particular compile arrives in CompileOptions. The layer that caches variants sits above
/// this and is what needs an RHI device; this one has none, which is what lets it be used by
/// a cook that never opens a device.
///
/// IDisposable where the Beef had a destructor: the DXC objects are COM, and their release is
/// the collector's through the wrappers, but the ORDER still matters to DXC, so Shutdown drops
/// them deliberately rather than leaving it to a finalizer on another thread.
public sealed class ShaderCompiler : IDisposable
{
    private IDxcCompiler3? m_compiler;

    private IDxcUtils? m_utils;

    private IDxcIncludeHandler? m_includeHandler;

    private bool m_initialized;

    public bool IsInitialized => m_initialized;

    /// Creates the DXC interfaces.
    ///
    /// Idempotent, so a second call on a live compiler is a no-op rather than a leak of the
    /// first set.
    public Result Initialize()
    {
        if (m_initialized)
        {
            return Result.Ok;
        }

        // A browser has no DXC, ever: shaders there come from the cooked pack alone. Asked
        // rather than tried, because the attempt is not a failure there but a trap: the AOT
        // compiled module calls the unlinked DxcCreateInstance through a null table entry
        // ("RuntimeError: null function"), which no exception handler sees.
        if (OperatingSystem.IsBrowser())
        {
            return ErrorCode.NotSupported;
        }

        if (Dxc.CreateCompiler(out m_compiler) != Hresult.S_OK)
        {
            Console.Error.WriteLine(
                "Diligent.Shaders: DxcCreateInstance(IDxcCompiler3) failed");
            Shutdown();
            return ErrorCode.Unknown;
        }

        if (Dxc.CreateUtils(out m_utils) != Hresult.S_OK)
        {
            Console.Error.WriteLine("Diligent.Shaders: DxcCreateInstance(IDxcUtils) failed");
            Shutdown();
            return ErrorCode.Unknown;
        }

        // The default handler resolves #include against the -I paths, which is what makes a
        // shared .hlsli work.
        try
        {
            m_utils!.CreateDefaultIncludeHandler(out m_includeHandler);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            m_includeHandler = null;
        }

        if (m_includeHandler == null)
        {
            Console.Error.WriteLine("Diligent.Shaders: CreateDefaultIncludeHandler failed");
            Shutdown();
            return ErrorCode.Unknown;
        }

        m_initialized = true;
        return Result.Ok;
    }

    public void Shutdown()
    {
        m_includeHandler = null;
        m_utils = null;
        m_compiler = null;
        m_initialized = false;
    }

    public void Dispose() => Shutdown();

    /// Compiles source for one stage.
    ///
    /// A failed compile is a RESULT, not an error: the caller wants the messages, and losing
    /// them would turn a shader typo into an unexplained refusal.
    public unsafe CompileResult Compile(ReadOnlySpan<byte> source, ShaderStage stage,
        string entryPoint, ShaderTarget target, CompileOptions options)
    {
        CompileResult result = default;

        if (!m_initialized)
        {
            result.Messages = "the shader compiler was not initialized";
            return result;
        }

        List<string> arguments = [];
        BuildArguments(stage, entryPoint, target, options, arguments);

        // An effect block in the source itself expands as one in an include does (after any
        // properties expansion, which the caller has made).
        byte[]? expandedBytes = null;
        string sourceText = Encoding.UTF8.GetString(source);
        if (ShaderProperties.HasEffect(sourceText))
        {
            List<ShaderEffectBlock> blocks = [];
            StringBuilder expanded = new StringBuilder();
            ShaderProperties.ExpandEffects(sourceText, options.SourceName, expanded, blocks);
            expandedBytes = Encoding.UTF8.GetBytes(expanded.ToString());
        }

        ReadOnlySpan<byte> compiled = expandedBytes ?? source;

        // Every compile gets the engine's handler, built for this one call (DXC does not
        // retain it): the caller's resolver when it has one, else the disk through DXC's
        // default handler, effect blocks expanded either way.
        EngineIncludeHandler handler = new EngineIncludeHandler(m_utils!,
            options.IncludeResolver, m_includeHandler);

        using DxcArguments commandLine = new DxcArguments(arguments);
        Guid resultIid = typeof(IDxcResult).GUID;
        int hr;
        nint resultPointer;
        fixed (byte* bytes = compiled)
        {
            DxcBuffer sourceBuffer = default;
            sourceBuffer.Ptr = (nint)bytes;
            sourceBuffer.Size = (nuint)compiled.Length;
            sourceBuffer.Encoding = DXC_CP.DXC_CP_UTF8;

            hr = m_compiler!.Compile(&sourceBuffer, commandLine.Pointer, commandLine.Count,
                handler, resultIid, out resultPointer);
        }

        if ((hr != Hresult.S_OK) || (resultPointer == 0))
        {
            result.Messages = string.Create(CultureInfo.InvariantCulture,
                $"IDxcCompiler3::Compile returned HRESULT {hr}");
            return result;
        }

        IDxcResult dxcResult = Dxc.Wrap<IDxcResult>(resultPointer);

        result.Messages = CollectMessages(dxcResult);

        dxcResult.GetStatus(out int status);
        if (status != Hresult.S_OK)
        {
            return result;
        }

        CollectBytecode(dxcResult, ref result);
        return result;
    }

    /// The DXC command line for a compile.
    ///
    /// Plain strings, where the Beef had to keep owned strings alive and hand DXC views of
    /// them: DxcArguments takes the list and widens every one of them into unmanaged memory
    /// that lives exactly as long as the call.
    private static void BuildArguments(ShaderStage stage, string entryPoint,
        ShaderTarget target, CompileOptions options, List<string> arguments)
    {
        // The positional argument: the input's file name, which DXC's messages then name.
        if (!string.IsNullOrEmpty(options.SourceName))
        {
            arguments.Add(options.SourceName);
        }

        arguments.Add("-E");
        arguments.Add(string.IsNullOrEmpty(entryPoint) ? "main" : entryPoint);

        arguments.Add("-T");
        arguments.Add(string.Create(CultureInfo.InvariantCulture,
            $"{StageProfilePrefix(stage)}_{options.ShaderModel}"));

        if (target == ShaderTarget.SPIRV)
        {
            AppendSpirvArguments(options, arguments);
        }

        // Zpr is row major, Zpc column major. The engine is row vector and row major, but a
        // shader compiled the other way still works as long as the CPU side agrees, so this
        // stays an option rather than a constant.
        arguments.Add(options.RowMajorMatrices ? "-Zpr" : "-Zpc");

        arguments.Add(options.OptimizationLevel switch
        {
            0 => "-O0",
            1 => "-O1",
            2 => "-O2",
            _ => "-O3",
        });

        if (options.EnableDebugInfo)
        {
            arguments.Add("-Zi");
        }

        foreach (ShaderDefine define in options.Defines ?? [])
        {
            StringBuilder argument = new StringBuilder("-D");
            argument.Append(define.Name);
            if (!string.IsNullOrEmpty(define.Value))
            {
                argument.Append('=');
                argument.Append(define.Value);
            }

            arguments.Add(argument.ToString());
        }

        foreach (string path in options.IncludePaths ?? [])
        {
            if (options.IncludeResolver != null)
            {
                // The resolver answers every include, so -I would never be reached.
                break;
            }

            arguments.Add("-I");
            arguments.Add(path);
        }

        // HLSL carries attributes that mean nothing to one backend or the other, and the
        // warning is noise rather than signal.
        arguments.Add("-Wno-ignored-attributes");
    }

    private static void AppendSpirvArguments(CompileOptions options, List<string> arguments)
    {
        arguments.Add("-spirv");
        if (options.PreserveInterface)
        {
            arguments.Add("-fspv-preserve-interface");
        }

        arguments.Add(string.Create(CultureInfo.InvariantCulture,
            $"-fspv-target-env={options.SpirvTargetEnvironment}"));

        // DXC takes a shift PER descriptor set, so a shader that uses set 3 needs the shift
        // declared for set 3 or its bindings land unshifted.
        for (uint set = 0; set < options.BindingShiftSets; ++set)
        {
            string setText = set.ToString(CultureInfo.InvariantCulture);

            void PushShift(string flag, uint shift)
            {
                // A zero shift is the identity, and passing it would only lengthen the
                // command line.
                if (shift == 0)
                {
                    return;
                }

                arguments.Add(flag);
                arguments.Add(shift.ToString(CultureInfo.InvariantCulture));
                arguments.Add(setText);
            }

            PushShift("-fvk-b-shift", options.BindingShifts.ConstantBufferShift);
            PushShift("-fvk-t-shift", options.BindingShifts.TextureShift);
            PushShift("-fvk-s-shift", options.BindingShifts.SamplerShift);
            PushShift("-fvk-u-shift", options.BindingShifts.UavShift);
        }
    }

    /// Diagnostics, which are collected whether or not the compile succeeded.
    private static string CollectMessages(IDxcResult dxcResult)
    {
        if (!dxcResult.HasOutput(DXC_OUT_KIND.DXC_OUT_ERRORS))
        {
            return string.Empty;
        }

        Guid utf8Iid = typeof(IDxcBlobUtf8).GUID;
        if ((dxcResult.GetOutput(DXC_OUT_KIND.DXC_OUT_ERRORS, utf8Iid, out nint errorPointer,
            out nint _) != Hresult.S_OK) || (errorPointer == 0))
        {
            return string.Empty;
        }

        return Blob.AsString(Dxc.Wrap<IDxcBlobUtf8>(errorPointer)) ?? string.Empty;
    }

    private static void CollectBytecode(IDxcResult dxcResult, ref CompileResult result)
    {
        if (!dxcResult.HasOutput(DXC_OUT_KIND.DXC_OUT_OBJECT))
        {
            return;
        }

        Guid blobIid = typeof(IDxcBlob).GUID;
        if ((dxcResult.GetOutput(DXC_OUT_KIND.DXC_OUT_OBJECT, blobIid, out nint objectPointer,
            out nint _) != Hresult.S_OK) || (objectPointer == 0))
        {
            return;
        }

        ReadOnlySpan<byte> bytes = Blob.AsSpan(Dxc.Wrap<IDxcBlob>(objectPointer));
        if (bytes.Length > 0)
        {
            result.Bytecode = bytes.ToArray();
            result.Success = true;
        }
    }

    /// The DXC profile prefix for a stage.
    ///
    /// Every ray tracing stage compiles as a LIBRARY: they are entry points inside one module
    /// rather than separate programs, which is why they share "lib".
    private static string StageProfilePrefix(ShaderStage stage) => stage switch
    {
        ShaderStage.Vertex => "vs",
        ShaderStage.Fragment => "ps",
        ShaderStage.Compute => "cs",
        ShaderStage.Mesh => "ms",
        ShaderStage.Task => "as",
        _ => "lib",
    };
}
