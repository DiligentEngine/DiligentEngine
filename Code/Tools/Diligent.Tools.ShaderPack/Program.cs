using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Shaders;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Tools.ShaderPack;

/// Cooks the engine shader corpus into a shader pack.
///
/// The standalone shader half of what the exporter does: enumerate a shader directory, compile
/// every stage and variant to the requested backend blobs, and write the pack.
///
///     Diligent.Tools.ShaderPack &lt;shaderDir&gt; &lt;output.dpak&gt; [wgsl] [spirv] [dxil]
///     Diligent.Tools.ShaderPack --entries &lt;dir&gt; &lt;output.dpak&gt; [spirv] [dxil]
///
/// --entries cooks shaders that name their entry points in their own comments
/// (`// entry: vertex VSMain`, the RHI samples' under Data/Samples/RHI): every .hlsl under the
/// directory, each entry under "&lt;file&gt;:&lt;entry&gt;". It defaults to spirv, the format a
/// device without a shader compiler (Android) reads.
///
/// A DESKTOP authoring tool by necessity. It needs DXC, and WGSL additionally needs naga and tint,
/// none of which exist in a browser, which is the point: the WGSL pack this produces is what a web
/// build ships and loads at run time, because it cannot compile anything itself.
public static class Program
{
    /// Where the WGSL translator puts its intermediates. Must exist before the cook.
    private const string ScratchDirectory = ".shaderpackcook-scratch";

    public static int Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        bool entries = (args.Length > 0) && (args[0] == "--entries");
        int first = entries ? 1 : 0;
        if (args.Length < first + 2)
        {
            PrintUsage();
            return 2;
        }

        string shaderDirectory = args[first];
        string outputPath = args[first + 1];

        List<CookedShaderFormat> formats = [];
        for (int i = first + 2; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "wgsl":
                    formats.Add(CookedShaderFormat.Wgsl);
                    break;

                case "spirv":
                    formats.Add(CookedShaderFormat.SpirV);
                    break;

                case "dxil":
                    formats.Add(CookedShaderFormat.Dxil);
                    break;

                default:
                    Console.Error.WriteLine($"Tools.ShaderPack: unknown format '{args[i]}'");
                    PrintUsage();
                    return 2;
            }
        }

        // WGSL by default, that being the one a browser cannot produce for itself; SPIR-V for
        // entry shaders, the one a device without a compiler reads.
        if (formats.Count == 0)
        {
            formats.Add(entries ? CookedShaderFormat.SpirV : CookedShaderFormat.Wgsl);
        }

        using ShaderCompiler compiler = new ShaderCompiler();
        if (compiler.Initialize().IsError)
        {
            Console.Error.WriteLine("Tools.ShaderPack: DXC runtime unavailable");
            return 1;
        }

        CookedShaderPack pack = new CookedShaderPack();
        ShaderCookReport report = new ShaderCookReport();
        if (entries)
        {
            ShaderEntryCookOptions entryOptions = new ShaderEntryCookOptions
            {
                ShaderDirectory = shaderDirectory,
                Formats = [.. formats],
            };
            ShaderPackCooker.CookEntryShaders(compiler, entryOptions, pack, report);
        }
        else
        {
            _ = CreateDirectory(ScratchDirectory);

            ShaderCookOptions options = new ShaderCookOptions
            {
                ShaderDirectory = shaderDirectory,
                ScratchDirectory = ScratchDirectory,
                Formats = [.. formats],
            };
            ShaderPackCooker.CookEngineShaders(compiler, options, pack, report);
        }

        foreach (string error in report.Errors)
        {
            Console.Error.WriteLine($"cook error: {error}");
        }

        Console.Error.WriteLine(
            $"Tools.ShaderPack: files={report.FilesCooked} variants={report.VariantsCooked} success={report.Success}");

        // A partially filled pack is NOT written. The cooker leaves one behind on purpose so a
        // caller can see what did cook, but a shipped build must refuse it.
        if (!report.Success)
        {
            return 1;
        }

        FileStream output = new FileStream(outputPath, FileMode.Write);
        if (!output.IsValid || pack.Write(output).IsError)
        {
            Console.Error.WriteLine($"Tools.ShaderPack: could not write '{outputPath}'");
            return 1;
        }

        output.Dispose();
        Console.Error.WriteLine(
            $"Tools.ShaderPack: wrote '{outputPath}' ({pack.Count} entries)");
        return 0;
    }

    private static void PrintUsage() => Console.Error.WriteLine(
        "usage: Diligent.Tools.ShaderPack <shaderDir> <output.dpak> [wgsl] [spirv] [dxil]\n"
        + "       Diligent.Tools.ShaderPack --entries <dir> <output.dpak> [spirv] [dxil]");
}
