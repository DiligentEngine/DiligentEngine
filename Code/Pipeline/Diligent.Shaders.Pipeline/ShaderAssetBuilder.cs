namespace Diligent.Shaders.Pipeline;

using global::System;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Pipeline.Core;
using Diligent.Shaders.Resource;

/// Cooks a shader asset: reads its one file (a low-level shader, or a surface shader assembled from
/// the engine's templates into its forward, depth and pick programs), replaces its properties block
/// with the generated set-2 declarations, and COMPILES every variant both stages declare, with the
/// engine's shader library on the include path. A failure fails the cook with
/// `File.hlsl:line: message` (the cook keeps the last good product), so a broken shader is caught
/// here rather than at draw time, every frame. Success writes a ShaderSource carrying the expanded
/// source, both entries, both lattices and the property table every material on the shader is laid
/// out by.
public sealed class ShaderAssetBuilder : IAssetBuilder
{
    /// The data root's Shaders folder, the include path; empty when no data root was given.
    private readonly string m_shaderLibrary;

    /// `dataRoot`: the engine's data root, whose shader library (`Shaders/`) is on every custom
    /// shader's include path. Empty: includes resolve nowhere.
    public ShaderAssetBuilder()
        : this(string.Empty)
    {
    }

    /// <inheritdoc cref="ShaderAssetBuilder()"/>
    public ShaderAssetBuilder(string dataRoot)
    {
        m_shaderLibrary = string.IsNullOrEmpty(dataRoot)
            ? string.Empty
            : Path.Join(dataRoot, ShaderSystemHost.ShaderFolder);
    }

    public Type AssetType => typeof(ShaderAsset);

    public Type ProductType => typeof(ShaderSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    /// 2: the product names each stage's entry point. 3: one file, compiled at cook time; the
    /// product carries the expanded source, the lattices and the property table. 4: the product
    /// carries programs beside the main one (a surface shader's depth and pick). 5: a surface
    /// shader's vertex lattices declare WIND (its material's Wind group sways it), and an effect
    /// block expands to a ConstantBuffer read as `Wind.Strength`. 6: a surface shader's forward
    /// lattices declare NO_MOTION (a view nothing reads motion vectors in skips them). 7: a
    /// properties block expands to its material table form too, and a surface shader's forward
    /// lattices declare MATERIAL_TABLE (materials that differ only by constants draw together).
    /// 8: and so do its depth program's. 9: the product records a distortion surface.
    public int Version => 9;

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        ShaderAsset shader = (ShaderAsset)asset;
        string file = shader.FileName.Value;
        string taken = EngineShaderFile(shader.Name);
        if (taken.Length != 0)
        {
            string name = shader.Name;
            GlobalLogger.Log(LogLevel.Error,
                $"Shaders: {file}: the name '{name}' is the engine's shader ({taken}): one name keys a shader in the shader system and a shipped build's pack, so rename it - cook failed");
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        Result<string> text = AssetSource.ReadText(context, file);
        if (!text.IsOk)
        {
            return Result.Fail(text.Error);
        }

        // What the cook proves: the block expands, every flag tested is declared, and every variant
        // of both stages compiles. Each error is logged where it is, and fails it.
        ShaderCheckOptions options = new ShaderCheckOptions
        {
            VertexEntryPoint = shader.VertexEntryPoint,
            FragmentEntryPoint = shader.FragmentEntryPoint,
            ShaderLibrary = m_shaderLibrary,
            Depth = ShaderCheckDepth.EveryVariant,
        };
        ShaderCheck check = new ShaderCheck();
        check.Run(text.Value, file, options);
        foreach (ShaderDiagnostic error in check.Errors)
        {
            string formatted = error.Format();
            GlobalLogger.Log(LogLevel.Error, $"Shaders: {formatted} - cook failed");
        }

        if (!check.IsOk)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        // The main program, then the others (a surface shader's depth and pick).
        ShaderCheckProgram main = check.Programs[0];
        ShaderSource cooked = new ShaderSource
        {
            Name = shader.Name,
            VertexSource = main.Text,
            FragmentSource = main.Text,
            VertexEntryPoint = main.VertexEntryPoint,
            FragmentEntryPoint = main.FragmentEntryPoint,
            VertexVariantMask = (uint)main.VertexMask,
            FragmentVariantMask = (uint)main.FragmentMask,
        };
        for (int i = 1; i < check.Programs.Count; i++)
        {
            ShaderCheckProgram program = check.Programs[i];
            cooked.AddProgram(program.Suffix, program.Text, program.VertexEntryPoint,
                program.VertexMask, program.Text, program.FragmentEntryPoint,
                program.FragmentMask);
        }

        // It moves its vertices in every pass.
        cooked.DepthProgramsAlways = check.HasVertex;
        cooked.DistortionSurface = check.Surface == SurfaceModel.Distortion;
        cooked.SetProperties(check.Block);
        return context.Output.WriteObject(cooked);
    }

    /// The engine library's file for a shader of this name (`forward` is forward.ps.hlsl), or empty
    /// when the name is free. A project shader with an engine shader's name would replace it
    /// everywhere the name is looked up.
    private string EngineShaderFile(string name)
    {
        if ((m_shaderLibrary.Length == 0) || (name.Length == 0))
        {
            return string.Empty;
        }

        string[] suffixes = [".vs.hlsl", ".ps.hlsl", ".cs.hlsl"];
        foreach (string suffix in suffixes)
        {
            string file = name + suffix;
            if (FileSystem.FileExists(Path.Join(m_shaderLibrary, file)))
            {
                return file;
            }
        }

        return string.Empty;
    }
}
