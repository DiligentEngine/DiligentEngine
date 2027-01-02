namespace Diligent.Shaders;

using global::System;
using global::System.Collections.Generic;
using global::System.Globalization;
using global::System.Text;
using global::System.Threading;
using Diligent.Core;
using Diligent.Core.IO;

/// Turns one HLSL stage into browser conformant WGSL, at cook time.
///
///   HLSL  -DXC->  SPIR-V, at vulkan1.1 with the engine's standard binding shifts
///         -naga-> WGSL, its long float literals written with an exponent
///                 (ShortenLongFloatLiterals)
///         -tint-> validated against what Chrome actually accepts
///
/// COOK TIME ONLY. It shells out to the vendored naga and tint executables, so it has no
/// place in a running game. naga is the version matched translator, its own naga being what
/// wgpu validates WGSL with; tint errors on the uniformity violations naga only warns about,
/// which is why it is a second gate rather than a redundant one.
///
/// The intermediate SPIR-V and WGSL are written to a scratch directory because naga reads a
/// file and writes a file: its emit path does not stream.
public sealed class WgslTranslator
{
    /// How long naga or tint may take on one shader before the cook gives it up: a
    /// translation takes well under a second, and a hung tool would otherwise stall the cook
    /// for good.
    private const int ToolTimeoutMilliseconds = 120000;

    /// Every translator's, so two over one scratch directory never share a path.
    private static ulong s_counter;

    private readonly ShaderCompiler m_compiler;

    private readonly string m_scratchDirectory;

    private string m_nagaPath = string.Empty;

    private string m_tintPath = string.Empty;

    private bool m_validate = true;

    /// The compiler is BORROWED and must outlive this. The scratch directory must exist and
    /// be writable.
    public WgslTranslator(ShaderCompiler compiler, string scratchDirectory)
    {
        m_compiler = compiler;
        m_scratchDirectory = scratchDirectory;
    }

    /// A translator like this one over another compiler, for another thread.
    public WgslTranslator Over(ShaderCompiler compiler) =>
        new WgslTranslator(compiler, m_scratchDirectory)
        {
            m_nagaPath = m_nagaPath,
            m_tintPath = m_tintPath,
            m_validate = m_validate,
        };

    public bool HasNaga => m_nagaPath.Length != 0;

    public bool HasTint => m_tintPath.Length != 0;

    public void SetNagaPath(string path) => m_nagaPath = path;

    public void SetTintPath(string path) => m_tintPath = path;

    /// Whether to run tint over naga's output. On by default.
    ///
    /// Turning it off is an explicit opt-out that the caller owns the risk of, which is why a
    /// missing tint is a failure rather than a silent skip.
    public void SetValidateWithTint(bool validate) => m_validate = validate;

    /// Appends wgsl to outWgsl with every long float literal written with an exponent. naga
    /// writes a float literal in full decimal digits ("1000000000000000000000000000000f" for
    /// 1e30), and WebKit's WGSL parser (Safari's WebGPU, and every browser on iOS) refuses one
    /// that long, so the shader fails to compile there and the game draws nothing. A literal
    /// whose whole-number part has more than nine digits (and no fraction or exponent of its
    /// own) is written with one digit before the point and an exponent instead: the same
    /// value, since naga writes the shortest digits that read back as the same f32.
    /// Everything else is kept.
    public static void ShortenLongFloatLiterals(ReadOnlySpan<char> wgsl, StringBuilder outWgsl)
    {
        ArgumentNullException.ThrowIfNull(outWgsl);

        int i = 0;
        while (i < wgsl.Length)
        {
            bool starts = IsDigit(wgsl[i]) && ((i == 0) || !IsWord(wgsl[i - 1]));
            if (!starts)
            {
                outWgsl.Append(wgsl[i]);
                i++;
                continue;
            }

            int end = i;
            while ((end < wgsl.Length) && IsDigit(wgsl[end]))
            {
                end++;
            }

            int digits = end - i;
            bool floatSuffix = (end < wgsl.Length) && (wgsl[end] == 'f')
                && ((end + 1 == wgsl.Length) || !IsWord(wgsl[end + 1]));
            if ((digits <= 9) || !floatSuffix || (wgsl[i] == '0'))
            {
                outWgsl.Append(wgsl[i..end]);
                i = end;
                continue;
            }

            // The significant digits (trailing zeros dropped) and the power of ten of the
            // first.
            int significant = digits;
            while ((significant > 1) && (wgsl[i + significant - 1] == '0'))
            {
                significant--;
            }

            outWgsl.Append(wgsl[i]);
            if (significant > 1)
            {
                outWgsl.Append('.');
                outWgsl.Append(wgsl.Slice(i + 1, significant - 1));
            }

            outWgsl.Append(CultureInfo.InvariantCulture, $"e{digits - 1}f");
            i = end + 1;
        }

        static bool IsDigit(char c) => (c >= '0') && (c <= '9');

        static bool IsWord(char c) => IsDigit(c) || ((c >= 'a') && (c <= 'z'))
            || ((c >= 'A') && (c <= 'Z')) || (c == '_') || (c == '.');
    }

    /// entryPoint is the stage's function in hlsl; the WGSL keeps its name (naga carries the
    /// SPIR-V entry name through), so a pipeline asks for the same name on every backend.
    public void Translate(string hlsl, ShaderStage stage, string entryPoint, ShaderFlags flags,
        string[]? includePaths, WgslCookResult outResult)
    {
        ArgumentNullException.ThrowIfNull(hlsl);
        ArgumentNullException.ThrowIfNull(outResult);

        outResult.Success = false;
        outResult.FailedStage = WgslCookStage.Ok;
        outResult.Wgsl = string.Empty;
        outResult.Error = string.Empty;

        if (m_nagaPath.Length == 0)
        {
            outResult.FailedStage = WgslCookStage.Translate;
            outResult.Error = "no naga binary was configured, so WGSL cannot be produced";
            return;
        }

        if (!CompileToSpirv(hlsl, stage, entryPoint, flags, includePaths,
            out byte[]? spirv, outResult))
        {
            return;
        }

        ulong id = Interlocked.Increment(ref s_counter);
        string spirvPath = ScratchPath(id, ".spv");
        string wgslPath = ScratchPath(id, ".wgsl");
        try
        {
            if (!FileSystem.WriteFile(spirvPath, spirv!).IsOk)
            {
                outResult.FailedStage = WgslCookStage.Translate;
                outResult.Error =
                    "could not write the intermediate SPIR-V to the scratch directory";
                return;
            }

            if (!RunNaga(spirvPath, wgslPath, outResult))
            {
                return;
            }

            List<byte> wgslBytes = [];
            if (!FileSystem.ReadFile(wgslPath, wgslBytes).IsOk || (wgslBytes.Count == 0))
            {
                outResult.FailedStage = WgslCookStage.Translate;
                outResult.Error = "naga reported success but produced no WGSL";
                return;
            }

            StringBuilder shortened = new StringBuilder();
            ShortenLongFloatLiterals(Encoding.UTF8.GetString(wgslBytes.ToArray()), shortened);
            outResult.Wgsl = shortened.ToString();

            // tint validates what ships.
            if (!FileSystem.WriteFile(wgslPath, Encoding.UTF8.GetBytes(outResult.Wgsl)).IsOk)
            {
                outResult.FailedStage = WgslCookStage.Translate;
                outResult.Error = "could not write the WGSL back to the scratch directory";
                return;
            }

            if (!RunTint(wgslPath, outResult))
            {
                return;
            }

            outResult.Success = true;
            outResult.FailedStage = WgslCookStage.Ok;
        }
        finally
        {
            FileSystem.DeleteFile(spirvPath);
            FileSystem.DeleteFile(wgslPath);
        }
    }

    /// Why a tool failed, always naming the tool.
    ///
    /// Unconditionally, not only when the process could not be started: on this platform a
    /// missing executable still spawns and then exits non zero with nothing on either pipe,
    /// which would leave an empty message for the one failure that most needs explaining.
    /// Naming it costs a few words and never loses the tool's own diagnostic, which is
    /// appended when there is one.
    private static string Describe(string tool, string path, ProcessResult result)
    {
        StringBuilder error = new StringBuilder();
        if (result.TimedOut)
        {
            error.Append(CultureInfo.InvariantCulture,
                $"{tool} at {path} did not finish in time");
        }
        else if (!result.Ran)
        {
            error.Append(CultureInfo.InvariantCulture, $"could not run {tool} at {path}");
        }
        else
        {
            error.Append(CultureInfo.InvariantCulture,
                $"{tool} at {path} failed with exit code {result.ExitCode}");
        }

        if (result.Output.Length != 0)
        {
            error.Append(": ");
            error.Append(result.Output);
        }

        return error.ToString();
    }

    /// The DXC half, with the WebGPU compile settings the runtime would use.
    private bool CompileToSpirv(string hlsl, ShaderStage stage, string entryPoint,
        ShaderFlags flags, string[]? includePaths, out byte[]? outSpirv,
        WgslCookResult outResult)
    {
        outSpirv = null;

        List<ShaderDefine> defines = [];
        ShaderFlagNames.AppendDefines(flags, defines);

        // A browser has no push constants and REJECTS a WGSL var<push_constant>. Compiling
        // the push constant blocks as ordinary constant buffers makes naga emit a uniform the
        // browser accepts, which the WebGPU backend then feeds per draw.
        defines.Add(new ShaderDefine("PUSH_CONSTANT_AS_CBUFFER", "1"));

        CompileOptions options = new CompileOptions();
        options.ShaderModel = "6_0";
        options.OptimizationLevel = 3;

        // vulkan1.1, not 1.3: naga rejects the SPIR-V 1.4 and later instructions DXC emits
        // above 1.1.
        options.SpirvTargetEnvironment = "vulkan1.1";
        options.BindingShifts = BindingShifts.Standard;
        options.BindingShiftSets = 4;
        options.Defines = [.. defines];
        options.IncludePaths = includePaths;
        options.PreserveInterface = ShaderVariants.ParsePreserveInterfaceDirective(hlsl);

        CompileResult compiled = m_compiler.Compile(Encoding.UTF8.GetBytes(hlsl), stage,
            entryPoint, ShaderTarget.SPIRV, options);

        if (!compiled.Success)
        {
            outResult.FailedStage = WgslCookStage.Compile;
            outResult.Error = string.IsNullOrEmpty(compiled.Messages)
                ? "the DXC compile failed"
                : compiled.Messages;
            return false;
        }

        outSpirv = compiled.Bytecode;
        return true;
    }

    private bool RunNaga(string spirvPath, string wgslPath, WgslCookResult outResult)
    {
        // --keep-coordinate-space is LOAD BEARING. Without it naga bakes a clip space Y
        // adjustment into the WGSL that wgpu's own SPIR-V front end does NOT apply, so a
        // cooked WGSL build renders mirrored against both the SPIR-V path and Vulkan. With
        // it, every WebGPU path shares Vulkan's raster orientation and the renderer needs no
        // compensating flip anywhere.
        string[] arguments = ["--keep-coordinate-space", spirvPath, wgslPath];

        ProcessResult result = new ProcessResult();
        Process.Run(m_nagaPath, arguments, result, ToolTimeoutMilliseconds);
        if (result.Ok)
        {
            return true;
        }

        outResult.FailedStage = WgslCookStage.Translate;
        outResult.Error = Describe("naga", m_nagaPath, result);
        return false;
    }

    private bool RunTint(string wgslPath, WgslCookResult outResult)
    {
        if (!m_validate)
        {
            return true;
        }

        // Validation asked for but no tint: FAIL rather than skip. Unvalidated WGSL is
        // exactly the class of output a browser rejects at runtime, and tint is vendored to
        // catch that here. A host that genuinely has none opts out on purpose.
        if (m_tintPath.Length == 0)
        {
            outResult.FailedStage = WgslCookStage.Validate;
            outResult.Error = "no tint binary was configured, so the WGSL cannot be validated;"
                + " pass validate=false to cook it unvalidated and own the risk";
            return false;
        }

        string[] arguments = ["--format", "wgsl", wgslPath];
        ProcessResult result = new ProcessResult();
        Process.Run(m_tintPath, arguments, result, ToolTimeoutMilliseconds);
        if (result.Ok)
        {
            return true;
        }

        outResult.FailedStage = WgslCookStage.Validate;
        outResult.Error = Describe("tint", m_tintPath, result);
        return false;
    }

    /// A unique path in the scratch directory, so concurrent translations do not collide on
    /// one another's intermediates.
    private string ScratchPath(ulong id, string extension) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{m_scratchDirectory}/wgslcook_{id}{extension}");
}
