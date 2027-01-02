namespace Diligent.Shaders;

using global::System;
using global::System.Collections.Generic;
using global::System.Globalization;
using global::System.Text;
using Diligent.Core;
using Diligent.Core.IO;

/// Precompiles a whole HLSL corpus into a CookedShaderPack.
///
/// The export step that removes the compiler from a shipped build. For each stage file it
/// parses the variant directive, drift lints, enumerates the power set of the declared mask,
/// and emits a blob for every variant and requested format.
///
/// Runs on a development or CI host only. A shipped build just reads the pack.
public static class ShaderPackCooker
{
    /// How deep an #include chain is followed when expanding for the lint.
    private const uint MaxIncludeDepth = 8;

    private const string EntryTag = "// entry:";

    private const string ModelTag = "// model:";

    /// Fills pack from every stage file under the shader directory and each plugin shader
    /// folder.
    ///
    /// On any error the pack is left PARTIALLY filled and success is false. That is
    /// deliberate: the caller can inspect what did cook, and a shipped build must refuse a
    /// pack that did not cook clean.
    public static void CookEngineShaders(ShaderCompiler compiler, ShaderCookOptions options,
        CookedShaderPack pack, ShaderCookReport report)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(report);

        // The effects' tables, from the includes that declare them.
        CookShaderEffects(options.ShaderDirectory, pack, report);

        WgslTranslator translator = new WgslTranslator(compiler, options.ScratchDirectory);
        translator.SetValidateWithTint(options.ValidateWgsl);
        ConfigureTools(translator);

        // The engine's folder, then each plugin's, its own folder first on the include path:
        // every variant gathered, then all of them cooked together.
        List<VariantCook> cooks = [];
        if (!GatherShaderFolder(options.ShaderDirectory, options, cooks, pack, report))
        {
            report.AddError(options.ShaderDirectory, "could not list the shader directory");
            return;
        }

        foreach (string folder in options.PluginShaderDirectories ?? [])
        {
            if (!GatherShaderFolder(folder, options, cooks, pack, report))
            {
                report.AddError(folder, "could not list the plugin shader directory");
            }
        }

        _ = CookVariants(compiler, translator, options, cooks, pack, report);
        report.Success = report.Errors.Count == 0;
    }

    /// Adds every stage file in `folder` to `cooks`, with `folder` and then the engine's shader
    /// folder on the include path. False when the folder cannot be listed.
    private static bool GatherShaderFolder(string folder, ShaderCookOptions options,
        List<VariantCook> cooks, CookedShaderPack pack, ShaderCookReport report)
    {
        List<string> files = [];
        if (!FileSystem.ListDirectory(folder, (name, isDirectory) =>
        {
            if (!isDirectory)
            {
                files.Add(new string(name));
            }
        }))
        {
            return false;
        }

        // The directory yields filesystem order, so it is SORTED here: the pack's entry
        // order, and therefore its bytes, must be reproducible across hosts and runs.
        files.Sort(StringComparer.Ordinal);

        string[] includePaths = (folder == options.ShaderDirectory)
            ? [folder]
            : [folder, options.ShaderDirectory];

        foreach (string fileName in files)
        {
            if (!ParseStageFile(fileName, out ShaderStage stage, out string stem))
            {
                // An .hlsli include, or something that is not a shader.
                continue;
            }

            if (!ReadStageSource(folder, fileName, out string source))
            {
                report.AddError(fileName, "could not read the source");
                continue;
            }

            // The directive comes from the STAGE FILE, but the lint runs over the include
            // expanded text: the flag conditionals live in the shared .hlsli bodies, and a
            // stage file is often just the directive plus one include.
            VariantDirective directive = ShaderVariants.ParseVariantDirective(source);
            if (!LintIsClean(includePaths, source, directive.Mask, fileName, report))
            {
                continue;
            }

            report.FilesCooked++;

            // The corpus: a file per stage, each with its "main".
            GatherShaderStage(stem, stage, source, ShaderCorpus.EntryPoint, directive.Mask,
                fileName, options, includePaths, cooks, pack);
        }

        return true;
    }

    /// Every .hlsli under shaderDirectory and its subfolders, as an include names it
    /// ("wind.hlsli", "surface/forward.hlsli"), each folder's files then its folders, each
    /// sorted. Depth limited like the include expansion.
    public static void CollectShaderLibraryFiles(string shaderDirectory, string relative,
        uint depth, List<string> outFiles)
    {
        ArgumentNullException.ThrowIfNull(outFiles);

        string folder = (relative.Length == 0)
            ? shaderDirectory
            : string.Create(CultureInfo.InvariantCulture, $"{shaderDirectory}/{relative}");

        List<string> files = [];
        List<string> folders = [];
        FileSystem.ListDirectory(folder, (name, isDirectory) =>
        {
            if (isDirectory)
            {
                folders.Add(new string(name));
            }
            else if (name.EndsWith(".hlsli", StringComparison.Ordinal))
            {
                files.Add(new string(name));
            }
        });

        files.Sort(StringComparer.Ordinal);
        folders.Sort(StringComparer.Ordinal);
        foreach (string file in files)
        {
            outFiles.Add(Relative(relative, file));
        }

        if (depth >= MaxIncludeDepth)
        {
            return;
        }

        foreach (string sub in folders)
        {
            CollectShaderLibraryFiles(shaderDirectory, Relative(relative, sub), depth + 1,
                outFiles);
        }
    }

    /// Every effect block the library's includes declare, into outLibrary: what the cook
    /// records in the pack, and where a tool with no shader system (the headless MCP host's
    /// material_set_shader) reads the effects' tables from. A malformed block, or two effects
    /// sharing a name or a flag, is left out with an error naming the file and line in
    /// outErrors. False when any is.
    public static bool CollectShaderLibraryEffects(string shaderDirectory,
        ShaderEffectLibrary outLibrary, List<string> outErrors)
    {
        ArgumentNullException.ThrowIfNull(outLibrary);
        ArgumentNullException.ThrowIfNull(outErrors);

        List<string> files = [];
        CollectShaderLibraryFiles(shaderDirectory, string.Empty, 0, files);
        bool ok = true;
        foreach (string file in files)
        {
            if (!ReadStageSource(shaderDirectory, file, out string text))
            {
                outErrors.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{file}: could not read the source"));
                ok = false;
                continue;
            }

            if (!ShaderProperties.HasEffect(text))
            {
                continue;
            }

            List<ShaderEffectBlock> blocks = [];
            ShaderProperties.ParseEffects(text, blocks);
            foreach (ShaderEffectBlock block in blocks)
            {
                if (!block.IsOk)
                {
                    foreach (ShaderPropertyError error in block.Errors)
                    {
                        outErrors.Add(string.Create(CultureInfo.InvariantCulture,
                            $"{file}:{error.Line}: {error.Message}"));
                    }

                    ok = false;
                    continue;
                }

                if (!outLibrary.Add(block.Effect, out string clash))
                {
                    outErrors.Add(string.Create(CultureInfo.InvariantCulture,
                        $"{file}:{block.FirstLine}: {clash}"));
                    ok = false;
                }
            }
        }

        return ok;
    }

    /// Records every effect block the corpus's includes declare into the pack, so a game
    /// reads the effects' tables without the sources. A malformed block, or two effects
    /// sharing a name or a flag, is a cook error naming the file and line. False when any is.
    public static bool CookShaderEffects(string shaderDirectory, CookedShaderPack pack,
        ShaderCookReport report)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(report);

        ShaderEffectLibrary library = new ShaderEffectLibrary();
        bool ok = CollectShaderLibraryEffects(shaderDirectory, library, report.Errors);
        foreach (ShaderEffect effect in library.All)
        {
            // The library refused a second name or flag already, as the pack would.
            if (!pack.AddEffect(effect, out string error))
            {
                report.AddError(effect.Name, error);
                ok = false;
            }
        }

        return ok;
    }

    /// Cooks one shader stage into the pack: records its lattice and entry point, then emits
    /// every declared variant in every requested format. What the corpus cook does per stage
    /// file, and what an export does per stage of a project's shader (its expanded source,
    /// VSMain and PSMain). sourceName names the source in errors. False, the errors in the
    /// report, when any variant fails.
    public static bool CookShaderStage(ShaderCompiler compiler, WgslTranslator translator,
        string name, ShaderStage stage, string source, string entryPoint, ShaderFlags mask,
        string sourceName, ShaderCookOptions options, string[]? includePaths,
        CookedShaderPack pack, ShaderCookReport report)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(report);

        List<VariantCook> cooks = [];
        GatherShaderStage(name, stage, source, entryPoint, mask, sourceName, options,
            includePaths, cooks, pack);
        return CookVariants(compiler, translator, options, cooks, pack, report);
    }

    /// Records a stage in the pack and adds a cook for each of its variants in each format.
    private static void GatherShaderStage(string name, ShaderStage stage, string source,
        string entryPoint, ShaderFlags mask, string sourceName, ShaderCookOptions options,
        string[]? includePaths, List<VariantCook> cooks, CookedShaderPack pack)
    {
        // Recorded so a shipped runtime canonicalizes onto the cooked lattice, which is what
        // makes development and a shipped build behave the same, and its modules run the
        // stage's function.
        pack.AddDeclaredMask(name, stage, mask);
        pack.AddEntryPoint(name, stage, entryPoint);

        List<ShaderFlags> variants = [];
        ShaderVariants.EnumerateVariants(mask, variants);
        foreach (ShaderFlags flags in variants)
        {
            foreach (CookedShaderFormat format in options.Formats ?? [])
            {
                cooks.Add(new VariantCook
                {
                    Name = name,
                    Stage = stage,
                    Source = source,
                    EntryPoint = entryPoint,
                    Flags = flags,
                    Format = format,
                    SourceName = sourceName,
                    IncludePaths = includePaths,
                });
            }
        }
    }

    /// Cooks the gathered variants across threads, then puts them in the pack in the order they
    /// were gathered, so its bytes are the same however many threads cooked them.
    ///
    /// A DXC compiler serves one thread at a time, so each thread has its own, with a translator
    /// over it; this one uses those given. False when any variant failed, each with its error in
    /// the report.
    private static bool CookVariants(ShaderCompiler compiler, WgslTranslator translator,
        ShaderCookOptions options, List<VariantCook> cooks, CookedShaderPack pack,
        ShaderCookReport report)
    {
        int workers = (cooks.Count > 1) ? options.Workers : 0;
        using (JobSystem jobs = new JobSystem(workers))
        {
            ShaderCompiler?[] compilers = new ShaderCompiler?[jobs.SlotCount];
            WgslTranslator?[] translators = new WgslTranslator?[jobs.SlotCount];
            compilers[jobs.CurrentSlot] = compiler;
            translators[jobs.CurrentSlot] = translator;
            jobs.ParallelFor(cooks.Count, i =>
            {
                int slot = jobs.CurrentSlot;
                try
                {
                    ShaderCompiler own = compilers[slot] ??= new ShaderCompiler();
                    if (own.Initialize().IsError)
                    {
                        cooks[i].Error = "the DXC compiler is unavailable";
                        return;
                    }

                    CookOne(own, translators[slot] ??= translator.Over(own), options, cooks[i]);
                }
                catch (Exception e)
                {
                    // Out of a worker's job it would end the process, the editor as much as a tool.
                    cooks[i].Error = e.ToString();
                }
            }, 1);

            foreach (ShaderCompiler? own in compilers)
            {
                if (own != compiler)
                {
                    own?.Dispose();
                }
            }
        }

        bool ok = true;
        foreach (VariantCook cook in cooks)
        {
            if (cook.Blob == null)
            {
                report.AddError(cook.SourceName, cook.Error);
                ok = false;
                continue;
            }

            pack.Add(cook.Name, cook.Stage, cook.Flags, cook.Format, cook.Blob);
            report.VariantsCooked++;
        }

        return ok;
    }

    /// A WGSL translator for a cook: its intermediates under scratchDirectory, tint per
    /// validate, and the vendored binaries beside the executable. The caller owns it.
    public static WgslTranslator CreateTranslator(ShaderCompiler compiler,
        string scratchDirectory, bool validate)
    {
        WgslTranslator translator = new WgslTranslator(compiler, scratchDirectory);
        translator.SetValidateWithTint(validate);
        ConfigureTools(translator);
        return translator;
    }

    /// The stage an "// entry:" line names: "vertex", "fragment", "compute", "mesh", "task",
    /// "raygen", "closesthit", "anyhit", "miss", "intersection" or "callable". False for any
    /// other.
    public static bool ParseShaderStageName(ReadOnlySpan<char> name, out ShaderStage outStage)
    {
        switch (name)
        {
            case "vertex": outStage = ShaderStage.Vertex; return true;
            case "fragment": outStage = ShaderStage.Fragment; return true;
            case "compute": outStage = ShaderStage.Compute; return true;
            case "mesh": outStage = ShaderStage.Mesh; return true;
            case "task": outStage = ShaderStage.Task; return true;
            case "raygen": outStage = ShaderStage.RayGen; return true;
            case "closesthit": outStage = ShaderStage.ClosestHit; return true;
            case "anyhit": outStage = ShaderStage.AnyHit; return true;
            case "miss": outStage = ShaderStage.Miss; return true;
            case "intersection": outStage = ShaderStage.Intersection; return true;
            case "callable": outStage = ShaderStage.Callable; return true;
            default: outStage = ShaderStage.Vertex; return false;
        }
    }

    /// The "// entry:" and "// model:" lines of source into outDirectives. False, with
    /// outError, for a line it cannot read (an unknown stage). A source with no entry line
    /// names none, and its Entries stay empty.
    ///
    /// It compiles with CompileOptions.Direct, as it does when it is compiled as it runs, so a
    /// cooked module is the one compiled.
    public static bool ParseEntryDirectives(string source, ShaderEntryDirectives outDirectives,
        out string outError)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(outDirectives);

        outError = string.Empty;
        ReadOnlySpan<char> text = source;
        foreach (Range range in text.Split('\n'))
        {
            ReadOnlySpan<char> line = text[range].Trim();
            if (line.StartsWith(EntryTag, StringComparison.Ordinal))
            {
                ReadOnlySpan<char> rest = line[EntryTag.Length..].Trim();
                int space = rest.IndexOf(' ');
                if (space < 0)
                {
                    space = rest.Length;
                }

                if (!ParseShaderStageName(rest[..space], out ShaderStage stage))
                {
                    outError = string.Create(CultureInfo.InvariantCulture,
                        $"unknown stage in '{line}'");
                    return false;
                }

                ShaderEntryDirective directive = new ShaderEntryDirective();
                directive.Stage = stage;
                directive.Entry = new string(rest[space..].Trim());
                outDirectives.Entries.Add(directive);
            }
            else if (line.StartsWith(ModelTag, StringComparison.Ordinal))
            {
                outDirectives.ShaderModel = new string(line[ModelTag.Length..].Trim());
            }
        }

        return true;
    }

    /// The pack's name for one entry: the file, relative to the folder cooked
    /// ("Sample001_Triangle/Shader.hlsl"), and the entry ("VSMain"), as
    /// "Sample001_Triangle/Shader.hlsl:VSMain".
    public static string EntryShaderName(string file, string entry) =>
        string.Create(CultureInfo.InvariantCulture, $"{file}:{entry}");

    /// Every .hlsl under shaderDirectory and its subfolders, relative to it
    /// ("Sample004_Compute/Compute.hlsl"), each folder's files then its folders, each sorted,
    /// so the pack's order, and its bytes, are the same on every host.
    public static void CollectEntryShaderFiles(string shaderDirectory, string relative,
        List<string> outFiles)
    {
        ArgumentNullException.ThrowIfNull(outFiles);

        string folder = (relative.Length == 0)
            ? shaderDirectory
            : string.Create(CultureInfo.InvariantCulture, $"{shaderDirectory}/{relative}");

        List<string> files = [];
        List<string> folders = [];
        FileSystem.ListDirectory(folder, (name, isDirectory) =>
        {
            if (isDirectory)
            {
                folders.Add(new string(name));
            }
            else if (name.EndsWith(".hlsl", StringComparison.Ordinal))
            {
                files.Add(new string(name));
            }
        });

        files.Sort(StringComparer.Ordinal);
        folders.Sort(StringComparer.Ordinal);
        foreach (string file in files)
        {
            outFiles.Add(Relative(relative, file));
        }

        foreach (string sub in folders)
        {
            CollectEntryShaderFiles(shaderDirectory, Relative(relative, sub), outFiles);
        }
    }

    /// Fills pack with every entry the .hlsl files under the folder name, each under its
    /// EntryShaderName, in every requested format. A file that names no entry is left out.
    ///
    /// As with the corpus cook, an error leaves the pack partly filled and Success false.
    public static void CookEntryShaders(ShaderCompiler compiler,
        ShaderEntryCookOptions options, CookedShaderPack pack, ShaderCookReport report)
    {
        ArgumentNullException.ThrowIfNull(compiler);
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(report);

        List<string> files = [];
        CollectEntryShaderFiles(options.ShaderDirectory, string.Empty, files);

        foreach (string file in files)
        {
            if (!ReadStageSource(options.ShaderDirectory, file, out string source))
            {
                report.AddError(file, "could not read the source");
                continue;
            }

            ShaderEntryDirectives directives = new ShaderEntryDirectives();
            if (!ParseEntryDirectives(source, directives, out string error))
            {
                report.AddError(file, error);
                continue;
            }

            if (directives.Entries.Count == 0)
            {
                continue;
            }

            report.FilesCooked++;
            foreach (ShaderEntryDirective directive in directives.Entries)
            {
                string name = EntryShaderName(file, directive.Entry);
                foreach (CookedShaderFormat format in options.Formats ?? [])
                {
                    if (format == CookedShaderFormat.Wgsl)
                    {
                        report.AddError(file, "WGSL is not cooked for entry shaders");
                        continue;
                    }

                    ShaderTarget target = (format == CookedShaderFormat.Dxil)
                        ? ShaderTarget.DXIL
                        : ShaderTarget.SPIRV;
                    CompileOptions compileOptions =
                        CompileOptions.Direct(target, directives.ShaderModel);
                    compileOptions.SourceName = file;

                    CompileResult compiled = compiler.Compile(Encoding.UTF8.GetBytes(source),
                        directive.Stage, directive.Entry, target, compileOptions);
                    if (!compiled.Success)
                    {
                        report.AddError(name, string.IsNullOrEmpty(compiled.Messages)
                            ? "the DXC compile failed"
                            : compiled.Messages);
                        continue;
                    }

                    pack.Add(name, directive.Stage, ShaderFlags.None, format,
                        compiled.Bytecode);
                    pack.AddEntryPoint(name, directive.Stage, directive.Entry);
                    report.VariantsCooked++;
                }
            }
        }

        report.Success = report.Errors.Count == 0;
    }

    /// "stem.vs.hlsl", ".ps.hlsl" or ".cs.hlsl" to a stage and a stem; false for anything
    /// else.
    ///
    /// Matches the file provider's naming, so a cooked name and a development name agree.
    public static bool ParseStageFile(string fileName, out ShaderStage outStage,
        out string outStem)
    {
        ArgumentNullException.ThrowIfNull(fileName);

        string suffix;
        if (fileName.EndsWith(".vs.hlsl", StringComparison.Ordinal))
        {
            outStage = ShaderStage.Vertex;
            suffix = ".vs.hlsl";
        }
        else if (fileName.EndsWith(".ps.hlsl", StringComparison.Ordinal))
        {
            outStage = ShaderStage.Fragment;
            suffix = ".ps.hlsl";
        }
        else if (fileName.EndsWith(".cs.hlsl", StringComparison.Ordinal))
        {
            outStage = ShaderStage.Compute;
            suffix = ".cs.hlsl";
        }
        else
        {
            outStage = ShaderStage.Vertex;
            outStem = string.Empty;
            return false;
        }

        outStem = fileName[..^suffix.Length];
        return outStem.Length != 0;
    }

    /// A path under relative, which may be empty for the root.
    private static string Relative(string relative, string name) => (relative.Length == 0)
        ? name
        : string.Create(CultureInfo.InvariantCulture, $"{relative}/{name}");

    /// Points the translator at the vendored binaries beside the executable.
    ///
    /// A host with no binary for its platform leaves the path empty, and the translator
    /// reports the tool missing rather than pretending to have translated.
    private static void ConfigureTools(WgslTranslator translator)
    {
        string root = FileSystem.ExecutableDirectory;
        if (root.Length == 0)
        {
            return;
        }

        string naga = Path.Join(root, ToolRelativePath("naga"));
        if (FileSystem.FileExists(naga))
        {
            translator.SetNagaPath(naga);
        }

        string tint = Path.Join(root, ToolRelativePath("tint"));
        if (FileSystem.FileExists(tint))
        {
            translator.SetTintPath(tint);
        }
    }

    private static string ToolRelativePath(string tool) => OperatingSystem.IsWindows()
        ? string.Create(CultureInfo.InvariantCulture, $"{tool}.exe")
        : tool;

    private static bool ReadStageSource(string shaderDirectory, string fileName,
        out string outSource)
    {
        outSource = string.Empty;
        string path = Path.Join(shaderDirectory, fileName);

        List<byte> bytes = [];
        if (!FileSystem.ReadFile(path, bytes).IsOk)
        {
            return false;
        }

        outSource = Encoding.UTF8.GetString(bytes.ToArray());
        return true;
    }

    /// Runs the drift lint over the include expanded source, reporting every undeclared flag.
    private static bool LintIsClean(string[] includeDirectories, string source,
        ShaderFlags declared, string fileName, ShaderCookReport report)
    {
        StringBuilder expanded = new StringBuilder();
        List<string> visited = [];
        AppendExpandedSource(includeDirectories, source, 0, visited, expanded);

        List<string> undeclared = [];
        ShaderVariants.FindUndeclaredFlagUses(expanded.ToString(), declared, undeclared);
        if (undeclared.Count == 0)
        {
            return true;
        }

        StringBuilder message = new StringBuilder("uses undeclared variant flag(s):");
        foreach (string flag in undeclared)
        {
            message.Append(' ');
            message.Append(flag);
        }

        message.Append(" (add them to the // variants: directive)");
        report.AddError(fileName, message.ToString());
        return false;
    }

    /// Inlines #include "file" against the include folders, the first that holds it, so the lint
    /// sees the .hlsli bodies.
    ///
    /// Linting only a stage file's own text would pass a cook that silently strips a used
    /// flag, because the conditionals usually live in the include. Quote includes only, since
    /// the corpus has no angle includes, depth limited and de-duplicated. An unreadable
    /// include is skipped rather than reported: DXC reports it properly during the real
    /// compile, and duplicating that here would report it once per variant.
    private static void AppendExpandedSource(string[] includeDirectories, string source,
        uint depth, List<string> visited, StringBuilder outExpanded)
    {
        int length = source.Length;
        int lineStart = 0;
        while (lineStart <= length)
        {
            int lineEnd = lineStart;
            while ((lineEnd < length) && (source[lineEnd] != '\n'))
            {
                lineEnd++;
            }

            ReadOnlySpan<char> line = source.AsSpan(lineStart, lineEnd - lineStart);
            if (!TryExpandInclude(includeDirectories, line, depth, visited, outExpanded))
            {
                outExpanded.Append(line);
                outExpanded.Append('\n');
            }

            if (lineEnd >= length)
            {
                break;
            }

            lineStart = lineEnd + 1;
        }
    }

    /// Whether the line was an include this consumed, expanded or already seen.
    private static bool TryExpandInclude(string[] includeDirectories, ReadOnlySpan<char> line,
        uint depth, List<string> visited, StringBuilder outExpanded)
    {
        if (depth >= MaxIncludeDepth)
        {
            return false;
        }

        int at = 0;
        while ((at < line.Length) && ((line[at] == ' ') || (line[at] == '\t')))
        {
            at++;
        }

        ReadOnlySpan<char> trimmed = line[at..];
        if (!trimmed.StartsWith("#include", StringComparison.Ordinal))
        {
            return false;
        }

        int firstQuote = trimmed.IndexOf('"');
        if (firstQuote < 0)
        {
            return false;
        }

        int closeQuote = trimmed[(firstQuote + 1)..].IndexOf('"');
        if (closeQuote < 0)
        {
            return false;
        }

        string includeName = new string(trimmed.Slice(firstQuote + 1, closeQuote));
        foreach (string seen in visited)
        {
            // Already inlined once: consume the line rather than re-scanning, so a diamond
            // include does not multiply the lint's work or report a flag twice.
            if (string.Equals(seen, includeName, StringComparison.Ordinal))
            {
                return true;
            }
        }

        visited.Add(includeName);

        List<byte> bytes = [];
        bool read = false;
        foreach (string directory in includeDirectories)
        {
            bytes.Clear();
            if (FileSystem.ReadFile(Path.Join(directory, includeName), bytes).IsOk)
            {
                read = true;
                break;
            }
        }

        if (!read)
        {
            return false;
        }

        AppendExpandedSource(includeDirectories, Encoding.UTF8.GetString(bytes.ToArray()),
            depth + 1, visited, outExpanded);
        return true;
    }

    /// Compiles or translates one variant: its blob, or why there is none.
    private static void CookOne(ShaderCompiler compiler, WgslTranslator translator,
        ShaderCookOptions options, VariantCook cook)
    {
        if (cook.Format == CookedShaderFormat.Wgsl)
        {
            WgslCookResult translated = new WgslCookResult();
            translator.Translate(cook.Source, cook.Stage, cook.EntryPoint, cook.Flags,
                cook.IncludePaths, translated);
            if (!translated.Success)
            {
                cook.Error = translated.Error;
                return;
            }

            cook.Blob = Encoding.UTF8.GetBytes(translated.Wgsl);
            return;
        }

        List<ShaderDefine> defines = [];
        ShaderFlagNames.AppendDefines(cook.Flags, defines);

        CompileOptions compileOptions = new CompileOptions();
        compileOptions.ShaderModel = "6_0";
        compileOptions.OptimizationLevel = 3;
        compileOptions.Defines = [.. defines];
        compileOptions.IncludePaths = cook.IncludePaths;
        compileOptions.PreserveInterface =
            ShaderVariants.ParsePreserveInterfaceDirective(cook.Source);
        compileOptions.SourceName = cook.SourceName;

        ShaderTarget target = ShaderTarget.SPIRV;
        if (cook.Format == CookedShaderFormat.SpirV)
        {
            compileOptions.SpirvTargetEnvironment = options.SpirvTargetEnvironment;
            compileOptions.BindingShifts = BindingShifts.Standard;
            compileOptions.BindingShiftSets = 4;
        }
        else
        {
            target = ShaderTarget.DXIL;
        }

        CompileResult compiled = compiler.Compile(Encoding.UTF8.GetBytes(cook.Source),
            cook.Stage, cook.EntryPoint, target, compileOptions);

        if (!compiled.Success)
        {
            cook.Error = string.IsNullOrEmpty(compiled.Messages)
                ? "the DXC compile failed"
                : compiled.Messages;
            return;
        }

        cook.Blob = compiled.Bytecode;
    }

    /// One variant of a stage in one format: what to cook, then its blob, or why there is none.
    private sealed class VariantCook
    {
        public required string Name { get; init; }

        public required ShaderStage Stage { get; init; }

        public required string Source { get; init; }

        public required string EntryPoint { get; init; }

        public required ShaderFlags Flags { get; init; }

        public required CookedShaderFormat Format { get; init; }

        public required string SourceName { get; init; }

        public required string[]? IncludePaths { get; init; }

        public byte[]? Blob { get; set; }

        public string Error { get; set; } = string.Empty;
    }
}
