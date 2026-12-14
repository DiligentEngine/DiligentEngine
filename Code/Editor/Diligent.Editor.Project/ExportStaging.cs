using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Engine.Project;
using Diligent.Runtime;
using Diligent.Shaders;
using Diligent.Shaders.Resource;
using Diligent.VFS;
using Diligent.VFS.Pak;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project;

/// The export driver's helpers: the cooked tree packed with the reachable filter, a scene staged as
/// a binary product, the shader pack cooked into the dist's Data, and the small name helpers.
public static class ExportStaging
{
    public const string SceneStream = "scene";

    /// Whether a packed file's owner is in the reachable set: the instance whose envelope
    /// ("&lt;path&gt;.rasset") or sidecar ("&lt;path&gt;.&lt;stream&gt;.bin" or ".data") the file is. Exact, so
    /// "Rock" never claims the files of a "Rock.2" beside it.
    public static bool FileOwnerReachable(string file, HashSet<string> reachablePaths)
    {
        ArgumentNullException.ThrowIfNull(reachablePaths);
        ReadOnlySpan<char> owner = Sidecars.OwnerPathOf(file, ProjectLayout.CookedAssetExtension);
        return !owner.IsEmpty && reachablePaths.Contains(owner.ToString());
    }

    /// Every file under `folder` of the mount into the pak; `reachablePaths` null packs all.
    /// `excludedPaths`: instances whose files are left out, a stripped copy being staged instead or
    /// the source gone.
    public static bool PackTree(NativeFileSystem mount, string folder, PakBuilder pak,
        ref int fileCount, HashSet<string>? reachablePaths, HashSet<string>? excludedPaths = null)
    {
        ArgumentNullException.ThrowIfNull(mount);
        ArgumentNullException.ThrowIfNull(pak);
        List<DirEntry> entries = [];
        if (mount.Enumerate(folder, entries).IsError)
        {
            return folder.Length == 0;
        }

        foreach (DirEntry entry in entries)
        {
            string path = (folder.Length == 0) ? entry.Name : $"{folder}/{entry.Name}";
            if (entry.IsDirectory)
            {
                if (!PackTree(mount, path, pak, ref fileCount, reachablePaths, excludedPaths))
                {
                    return false;
                }

                continue;
            }

            if ((reachablePaths != null) && !FileOwnerReachable(path, reachablePaths))
            {
                continue;
            }

            // Replaced by a staged copy.
            if ((excludedPaths != null) && FileOwnerReachable(path, excludedPaths))
            {
                continue;
            }

            IStream? stream = mount.Open(path, FileMode.Read);
            if (stream == null)
            {
                return false;
            }

            byte[] bytes = new byte[(int)stream.Size()];
            bool read = (bytes.Length == 0) || (stream.Read(bytes) == bytes.Length);
            (stream as IDisposable)?.Dispose();
            if (!read)
            {
                return false;
            }

            pak.Add(path, bytes);
            fileCount++;
        }

        return true;
    }

    /// A custom shader's cooked product, staged without its HLSL under the SAME id and path: the
    /// dist's pack carries the shader as bytecode; the entries, lattices and property table stay,
    /// so materials and the runtime still resolve it.
    public static bool StageStrippedShader(Instance product, ContentDatabase staging)
    {
        ArgumentNullException.ThrowIfNull(product);
        if (product.ReadObject() is not ShaderSource shader)
        {
            return false;
        }

        Group? group = StagingGroup(product, staging);
        if (group == null)
        {
            return false;
        }

        // Every program's HLSL.
        shader.StripSources();
        Instance? staged = group.CreateInstanceWithId(product.Id, product.Name, product.TypeName);
        return (staged != null) && staged.WriteObject(shader).IsOk;
    }

    /// The scene's document and stream into the staging database at the same group path, the stream
    /// pre-transcoded when `sceneStreams` has it, else verbatim.
    public static bool StageScene(Instance scene, ContentDatabase staging,
        Dictionary<Guid, List<byte>>? sceneStreams)
    {
        ArgumentNullException.ThrowIfNull(scene);
        Group? group = StagingGroup(scene, staging);
        if (group == null)
        {
            return false;
        }

        ISerializable? document = scene.ReadObject();
        if (document == null)
        {
            return false;
        }

        Instance? staged = group.CreateInstanceWithId(scene.Id, scene.Name, scene.TypeName);
        if ((staged == null) || staged.WriteObject(document).IsError)
        {
            return false;
        }

        if ((sceneStreams != null) && sceneStreams.TryGetValue(scene.Id, out List<byte>? pre))
        {
            return staged.WriteData(SceneStream, pre.ToArray()).IsOk;
        }

        IStream? stream = scene.ReadData(SceneStream);
        if (stream == null)
        {
            return true;
        }

        byte[] bytes = new byte[(int)stream.Size()];
        bool read = (bytes.Length == 0) || (stream.Read(bytes) == bytes.Length);
        (stream as IDisposable)?.Dispose();
        return read && staged.WriteData(SceneStream, bytes).IsOk;
    }

    public static bool IsSceneLike(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        return (instance.TypeName == McpDocumentNames.SceneDocumentName)
            || (instance.TypeName == McpDocumentNames.PrefabDocumentName);
    }

    public static void CollectScenes(Group group, List<Instance> outScenes)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(outScenes);
        foreach (Instance instance in group.Instances)
        {
            if (IsSceneLike(instance))
            {
                outScenes.Add(instance);
            }
        }

        foreach (Group child in group.Groups)
        {
            CollectScenes(child, outScenes);
        }
    }

    public static void CollectAllInstances(Group group, List<Instance> outInstances)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(outInstances);
        outInstances.AddRange(group.Instances);
        foreach (Group child in group.Groups)
        {
            CollectAllInstances(child, outInstances);
        }
    }

    /// Letters, digits, '-', '_' and '.' pass; anything else is '-'; empty is "export".
    public static string SanitizeName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        StringBuilder text = new StringBuilder(name.Length);
        foreach (char c in name)
        {
            _ = text.Append((char.IsLetterOrDigit(c) || (c == '-') || (c == '_') || (c == '.'))
                ? c
                : '-');
        }

        return (text.Length == 0) ? "export" : text.ToString();
    }

    /// The preset's player name or the template's binary, with .exe on a Windows target and .html
    /// on the web.
    public static string PlayerOutputName(string platform, string playerName, string templateBinary)
    {
        ArgumentNullException.ThrowIfNull(platform);
        ArgumentNullException.ThrowIfNull(templateBinary);
        string name = string.IsNullOrEmpty(playerName) ? templateBinary : playerName;
        if (platform.StartsWith("Win", StringComparison.Ordinal)
            && !name.EndsWith(".exe", StringComparison.Ordinal))
        {
            name += ".exe";
        }

        // The web player is its page: renamed, it stays a page, or the browser downloads it.
        if (templateBinary.EndsWith(".html", StringComparison.Ordinal)
            && !name.EndsWith(".html", StringComparison.Ordinal))
        {
            name += ".html";
        }

        return name;
    }

    /// The DXC runtime is omitted from a dist: it renders from the cooked shader pack.
    public static bool IsDxcRuntimeLib(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.Contains("dxcompiler", StringComparison.Ordinal)
            || name.Contains("dxil", StringComparison.Ordinal);
    }

    public static bool IsWebPlatform(string platform)
    {
        ArgumentNullException.ThrowIfNull(platform);
        return platform.StartsWith("Web", StringComparison.Ordinal)
            || platform.StartsWith("Wasm", StringComparison.Ordinal);
    }

    /// WGSL for the web, SPIR-V and DXIL for Windows, SPIR-V elsewhere.
    public static void FormatsForPlatform(string platform, List<CookedShaderFormat> outFormats)
    {
        ArgumentNullException.ThrowIfNull(outFormats);
        if (IsWebPlatform(platform))
        {
            outFormats.Add(CookedShaderFormat.Wgsl);
        }
        else if (platform.StartsWith("Win", StringComparison.Ordinal))
        {
            outFormats.Add(CookedShaderFormat.SpirV);
            outFormats.Add(CookedShaderFormat.Dxil);
        }
        else
        {
            outFormats.Add(CookedShaderFormat.SpirV);
        }
    }

    /// The shader folders (&lt;plugin data&gt;/Engine/Shaders) of the plugins `project` enables on
    /// `platform`, which the export's shader pack cooks with the engine's, appended to
    /// `outFolders`: a project package's in its folder, an official plugin's in its package in
    /// this tool's checkout, else in the copy an editor distribution keeps under the data root. A
    /// plugin whose manifest is found and does not enable it there is left out.
    public static void PluginShaderFolders(EditorProject project, string dataRoot, string platform,
        List<string> outFolders)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(outFolders);

        List<LinkedPluginFolder> listed = [];
        PluginPackages.OwnPackageFolders(listed);
        foreach (EnabledPlugin entry in project.Settings.Plugins)
        {
            string data = (entry.Path.Length == 0)
                ? PluginPackages.FindPluginDataFolder(dataRoot, entry.Id, listed)
                : IoPath.Join(project.Directory, entry.Path, "Data");
            string shaderFolder = IoPath.Join(data, ShaderSystemHost.ShaderFolder);
            if ((data.Length == 0) || !FileSystem.DirectoryExists(shaderFolder))
            {
                continue;
            }

            PluginManifest manifest = new PluginManifest();
            string package = IoPath.GetDirectoryName(data) ?? string.Empty;
            if (PluginManifest.Load(package, manifest).IsOk
                && (entry.EnablementOn(manifest, platform) != PluginEnablement.Enabled))
            {
                continue;
            }

            outFolders.Add(shaderFolder);
        }
    }

    /// Cooks the engine shader corpus under the data root, with the plugins' shader folders
    /// `pluginShaderFolders` (PluginShaderFolders), and the project's custom shaders the
    /// dist ships (`projectShaders`, their cooked ShaderSource products in `cooked`), into
    /// &lt;dist&gt;/Data/Engine/Shaders/shaders.dpak, and writes the data root marker beside it, so the
    /// shipped player finds its data the way every executable does and renders with no compiler.
    public static Result StageShaderPack(string outputDirectory, string dataRoot, string platform,
        ContentDatabase? cooked, ReadOnlySpan<Guid> projectShaders,
        IReadOnlyList<string> pluginShaderFolders, out int variants)
    {
        variants = 0;
        string shaderDirectory = DataRoot.DataPath(dataRoot, ShaderSystemHost.ShaderFolder);
        if (!FileSystem.DirectoryExists(shaderDirectory))
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Export: cannot cook shaders: no '{ShaderSystemHost.ShaderFolder}' under the data root '{dataRoot}'");
            return Result.Fail(ErrorCode.NotFound);
        }

        using ShaderCompiler compiler = new ShaderCompiler();
        if (compiler.Initialize().IsError)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Export: cannot cook shaders: the DXC compiler is unavailable");
            return Result.Fail(ErrorCode.Internal);
        }

        List<CookedShaderFormat> formats = [];
        FormatsForPlatform(platform, formats);
        ShaderCookOptions options = new ShaderCookOptions
        {
            ShaderDirectory = shaderDirectory,
            PluginShaderDirectories = [.. pluginShaderFolders],
            ScratchDirectory = outputDirectory,
            Formats = formats.ToArray(),
        };
        CookedShaderPack pack = new CookedShaderPack();
        ShaderCookReport report = new ShaderCookReport();
        ShaderPackCooker.CookEngineShaders(compiler, options, pack, report);

        // The project's shaders: each stage under its entry point and lattice, every variant, with
        // the engine library on the include path (what their cook compiled against).
        if (!projectShaders.IsEmpty)
        {
            string[] includePaths = [shaderDirectory];
            WgslTranslator translator = ShaderPackCooker.CreateTranslator(compiler, outputDirectory,
                options.ValidateWgsl);
            foreach (Guid id in projectShaders)
            {
                Instance? product = cooked?.GetInstance(id);
                if (product?.ReadObject() is not ShaderSource source)
                {
                    report.AddError("a custom shader", "its cooked product is missing");
                    continue;
                }

                // Each program's stages under their entry points and lattices (a surface shader's
                // depth and pick beside its main one).
                string sourceName = $"{source.Name}.hlsl";
                List<ShaderProgram> programs = [];
                source.GetPrograms(programs);
                foreach (ShaderProgram program in programs)
                {
                    _ = ShaderPackCooker.CookShaderStage(compiler, translator, program.Name,
                        ShaderStage.Vertex, program.VertexSource, program.VertexEntryPoint,
                        program.VertexVariantMask, sourceName, options, includePaths, pack, report);
                    _ = ShaderPackCooker.CookShaderStage(compiler, translator, program.Name,
                        ShaderStage.Fragment, program.FragmentSource, program.FragmentEntryPoint,
                        program.FragmentVariantMask, sourceName, options, includePaths, pack,
                        report);
                }
            }

            report.Success = report.Errors.Count == 0;
        }

        foreach (string error in report.Errors)
        {
            GlobalLogger.Log(LogLevel.Error, $"Export: shader cook: {error}");
        }

        if (!report.Success)
        {
            return Result.Fail(ErrorCode.Internal);
        }

        string distData = IoPath.Join(outputDirectory, "Data");
        string packPath = IoPath.Join(distData, ShaderSystemHost.ShaderPackPath);
        string packParent = IoPath.GetDirectoryName(packPath) ?? distData;
        if (!FileSystem.CreateDirectory(packParent))
        {
            GlobalLogger.Log(LogLevel.Error, $"Export: could not create '{packParent}'");
            return Result.Fail(ErrorCode.Internal);
        }

        Core.IO.FileStream output = new Core.IO.FileStream(packPath, FileMode.Write);
        bool written = output.IsValid && pack.Write(output).IsOk;
        output.Dispose();
        if (!written)
        {
            GlobalLogger.Log(LogLevel.Error, $"Export: could not write '{packPath}'");
            return Result.Fail(ErrorCode.Internal);
        }

        const string Marker =
            "# Data root marker (Diligent.VFS FindDataRoot). Staged by the export.\nversion: 1\n";
        if (FileSystem.WriteFile(IoPath.Join(distData, DataRoot.DataRootMarker),
            Encoding.UTF8.GetBytes(Marker)).IsError)
        {
            GlobalLogger.Log(LogLevel.Error, $"Export: could not write the data root marker");
            return Result.Fail(ErrorCode.Internal);
        }

        variants = pack.Count;
        return Result.Ok;
    }

    /// The staging database's group for an instance's group path, created as needed.
    private static Group? StagingGroup(Instance instance, ContentDatabase staging)
    {
        ArgumentNullException.ThrowIfNull(staging);
        Group? group = staging.RootGroup;
        foreach (string part in (instance.OwningGroup?.GetPath() ?? string.Empty).Split('/'))
        {
            if (part.Length == 0)
            {
                continue;
            }

            group = group?.CreateGroup(part);
            if (group == null)
            {
                return null;
            }
        }

        return group;
    }
}
