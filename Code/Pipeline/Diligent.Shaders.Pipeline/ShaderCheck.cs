namespace Diligent.Shaders.Pipeline;

using global::System;
using global::System.Collections.Generic;
using global::System.Globalization;
using global::System.Text;
using Diligent.Shaders.Resource;

/// What a check found. `Expanded`, the masks, `Block` and `Programs` are valid whenever the
/// properties block parsed (`Expanded` and the masks are the main program's); `Errors` empty means
/// the shader compiles at the depth asked.
public sealed class ShaderCheck
{
    /// A surface shader's lattices: the template's, the same for every surface shader. WIND in each
    /// vertex lattice: the engine's vertex stages sway by the material's Wind group, so every
    /// surface shader can sway, its shadow and pick with it. NO_MOTION and MATERIAL_TABLE in both
    /// forward stages, as the engine's own forward pair: a view nothing reads motion vectors in
    /// skips them, and materials that differ only by their constants draw together.
    public const ShaderFlags SurfaceForwardVertexMask =
        ShaderFlags.Skinned | ShaderFlags.Instanced | ShaderFlags.Wind | ShaderFlags.NoMotion
        | ShaderFlags.MaterialTable;

    public const ShaderFlags SurfaceForwardFragmentMask =
        ShaderFlags.AlphaTest | ShaderFlags.GBuffer | ShaderFlags.Dither | ShaderFlags.NoMotion
        | ShaderFlags.MaterialTable;

    /// A distortion surface's forward pixel stage: it draws in the distortion pass alone, which
    /// has no G-buffer, cuts nothing out and fades nothing, so those variants would never be asked
    /// for.
    public const ShaderFlags SurfaceDistortionFragmentMask =
        ShaderFlags.NoMotion | ShaderFlags.MaterialTable;

    public const ShaderFlags SurfaceDepthVertexMask =
        ShaderFlags.Skinned | ShaderFlags.Instanced | ShaderFlags.AlphaTest | ShaderFlags.Wind
        | ShaderFlags.MaterialTable;

    public const ShaderFlags SurfaceDepthFragmentMask =
        ShaderFlags.AlphaTest | ShaderFlags.MaterialTable;

    /// The pick's records hold the entity in the lanes the table's would take, so it binds each
    /// material's own constants.
    public const ShaderFlags SurfacePickVertexMask =
        ShaderFlags.Skinned | ShaderFlags.Instanced | ShaderFlags.AlphaTest | ShaderFlags.Wind;

    public const ShaderFlags SurfacePickFragmentMask = ShaderFlags.AlphaTest;

    private const string RedefinitionPrefix = "redefinition of '";

    public ShaderPropertiesBlock Block { get; } = new ShaderPropertiesBlock();

    public string Expanded { get; private set; } = string.Empty;

    public ShaderFlags VertexMask { get; private set; } = ShaderFlags.None;

    public ShaderFlags FragmentMask { get; private set; } = ShaderFlags.None;

    public SurfaceModel Surface { get; private set; } = SurfaceModel.None;

    /// A surface shader's Vertex(): its depth programs replace the built-ins.
    public bool HasVertex { get; private set; }

    public List<ShaderCheckProgram> Programs { get; } = [];

    public List<ShaderDiagnostic> Errors { get; } = [];

    public bool IsOk => Errors.Count == 0;

    /// The `// surface: lit` (or `unlit`, or `distortion`) line, where the file says it is a surface
    /// shader: its model and 1 based line. A `// surface:` line with another word puts it in `outBad`.
    public static SurfaceModel ParseSurfaceDirective(string text, out uint outLine,
        out string outBad)
    {
        ArgumentNullException.ThrowIfNull(text);

        const string Tag = "// surface:";
        outLine = 0;
        outBad = string.Empty;
        uint number = 0;
        foreach (ReadOnlySpan<char> rawLine in text.Split('\n'))
        {
            number++;
            ReadOnlySpan<char> line = rawLine.Trim();
            if (!line.StartsWith(Tag, StringComparison.Ordinal))
            {
                continue;
            }

            ReadOnlySpan<char> word = line[Tag.Length..].Trim();
            outLine = number;
            if (word.SequenceEqual("lit"))
            {
                return SurfaceModel.Lit;
            }

            if (word.SequenceEqual("unlit"))
            {
                return SurfaceModel.Unlit;
            }

            if (word.SequenceEqual("distortion"))
            {
                return SurfaceModel.Distortion;
            }

            outBad = word.ToString();
            return SurfaceModel.None;
        }

        return SurfaceModel.None;
    }

    /// Whether the text defines `void Vertex(` outside a comment (a commented-out example in a
    /// starter is not one).
    public static bool DefinesVertexFunction(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        int n = text.Length;
        int i = 0;
        while (i < n)
        {
            if ((text[i] == '/') && (i + 1 < n) && (text[i + 1] == '/'))
            {
                while ((i < n) && (text[i] != '\n'))
                {
                    i++;
                }

                continue;
            }

            if ((text[i] == '/') && (i + 1 < n) && (text[i + 1] == '*'))
            {
                i += 2;
                while ((i + 1 < n) && !((text[i] == '*') && (text[i + 1] == '/')))
                {
                    i++;
                }

                i += 2;
                continue;
            }

            if ((i + 4 < n) && (text.AsSpan(i, 4).SequenceEqual("void"))
                && ((i == 0) || !IsIdent(text[i - 1])) && !IsIdent(text[i + 4]))
            {
                int k = i + 4;
                while ((k < n) && char.IsWhiteSpace(text[k]))
                {
                    k++;
                }

                if ((k + 6 <= n) && text.AsSpan(k, 6).SequenceEqual("Vertex"))
                {
                    k += 6;
                    while ((k < n) && ((text[k] == ' ') || (text[k] == '\t')))
                    {
                        k++;
                    }

                    if ((k < n) && (text[k] == '('))
                    {
                        return true;
                    }
                }
            }

            i++;
        }

        return false;
    }

    /// One of a surface shader's programs: the engine's API, the author's (expanded) text with its
    /// own line numbers, the glue and the pass's template.
    public static string SurfaceProgramText(string expanded, string file, SurfaceModel model,
        bool hasVertex, bool hasAlphaCutoff, bool hasDistortionStrength, string passTemplate)
    {
        StringBuilder text = new StringBuilder();

        // A variant that does not read an input keeps it.
        _ = text.Append("// preserve-interface\n");
        _ = text.Append("#define SURFACE_PROGRAM 1\n");
        _ = text.Append(model switch
        {
            SurfaceModel.Lit => "#define SURFACE_LIT 1\n",
            SurfaceModel.Distortion => "#define SURFACE_DISTORTION 1\n",
            _ => "#define SURFACE_UNLIT 1\n",
        });
        if (hasVertex)
        {
            _ = text.Append("#define SURFACE_HAS_VERTEX 1\n");
        }

        if (hasAlphaCutoff)
        {
            _ = text.Append("#define SURFACE_HAS_ALPHA_CUTOFF 1\n");
        }

        if (hasDistortionStrength)
        {
            _ = text.Append("#define SURFACE_HAS_DISTORTION_STRENGTH 1\n");
        }

        _ = text.Append("#include \"surface/surface.hlsli\"\n");
        _ = text.Append(CultureInfo.InvariantCulture, $"#line 1 \"{file}\"\n");
        _ = text.Append(expanded);
        _ = text.Append(CultureInfo.InvariantCulture,
            $"\n#include \"surface/glue.hlsli\"\n#include \"surface/{passTemplate}\"\n");
        return text.ToString();
    }

    /// Reads the errors out of DXC's message text, one per `path:line:col: error: message` line (or
    /// `fatal error:`); notes, warnings, the source excerpts and the caret lines are skipped. The
    /// path is split off from its right, so a drive letter's colon stays in it. True when at least
    /// one error was found.
    public static bool ParseCompilerDiagnostics(string messages,
        List<ShaderDiagnostic> outErrors)
    {
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(outErrors);

        string[] markers = [": fatal error: ", ": error: "];
        bool found = false;
        foreach (string rawLine in messages.Split('\n'))
        {
            string line = rawLine.EndsWith('\r') ? rawLine[..^1] : rawLine;
            foreach (string marker in markers)
            {
                int at = line.IndexOf(marker, StringComparison.Ordinal);
                if (at < 0)
                {
                    continue;
                }

                // `path:line:col` before the marker.
                string location = line[..at];
                int columnColon = location.LastIndexOf(':');
                int lineColon = (columnColon > 0)
                    ? location[..columnColon].LastIndexOf(':')
                    : -1;
                if (lineColon < 0)
                {
                    break;
                }

                if (!uint.TryParse(location.AsSpan(lineColon + 1, columnColon - lineColon - 1),
                        CultureInfo.InvariantCulture, out uint lineNumber)
                    || !uint.TryParse(location.AsSpan(columnColon + 1),
                        CultureInfo.InvariantCulture, out uint columnNumber))
                {
                    break;
                }

                outErrors.Add(new ShaderDiagnostic
                {
                    File = location[..lineColon],
                    Line = lineNumber,
                    Column = columnNumber,
                    Message = line[(at + marker.Length)..],
                });
                found = true;
                break;
            }
        }

        return found;
    }

    /// Checks a shader's text as the cook would, saved as `file` (the name errors carry): the
    /// properties block expanded, both stages' variant lattices read, every flag the file tests
    /// declared, the variants compiled with DXC. The errors come back as data rather than logged:
    /// the cook logs them and fails, the editor's shader page puts them on the lines as you type,
    /// the MCP tools return them. One check, so the three never disagree about a shader.
    ///
    /// A low-level shader is one program, its stages' entries and lattices its own; a surface shader
    /// (a `// surface:` line) three, assembled around its Surface() and Vertex() from the engine's
    /// templates: the forward program, `.depth` and `.pick`.
    public void Run(string text, string file) => Run(text, file, new ShaderCheckOptions());

    /// <inheritdoc cref="Run(string, string)"/>
    public void Run(string text, string file, ShaderCheckOptions options)
    {
        ArgumentNullException.ThrowIfNull(text);

        // The properties block becomes the set-2 declarations; `#line` keeps the author's line
        // numbers for everything after it.
        StringBuilder expanded = new StringBuilder();
        ShaderProperties.Expand(text, file, expanded, Block);
        Expanded = expanded.ToString();
        foreach (ShaderPropertyError error in Block.Errors)
        {
            Fail(file, error.Line, error.Message);
        }

        if (!Block.IsOk)
        {
            return;
        }

        SurfaceModel directive = ParseSurfaceDirective(text, out uint directiveLine,
            out string badWord);
        if (badWord.Length != 0)
        {
            Fail(file, directiveLine, $"'{badWord}' is not a surface model (lit, unlit or distortion)");
            return;
        }

        Surface = directive;

        if (Surface == SurfaceModel.None)
        {
            // Each stage's lattice; a flag the file tests but no stage declares would never be
            // compiled (the corpus's drift lint, over both stages).
            VertexMask = ShaderVariants.ParseStageVariantDirective(text, ShaderStage.Vertex).Mask;
            FragmentMask =
                ShaderVariants.ParseStageVariantDirective(text, ShaderStage.Fragment).Mask;

            // NO_MOTION takes the motion values out of what the vertex stage passes on and the
            // pixel stage reads: in one stage alone, the two would not match.
            if (VertexMask.HasFlag(ShaderFlags.NoMotion)
                != FragmentMask.HasFlag(ShaderFlags.NoMotion))
            {
                Fail(file, 0,
                    "declares NO_MOTION in one stage's variants only: declare it in both or neither");
                return;
            }

            // MATERIAL_TABLE likewise: the vertex stage passes on the row the pixel stage reads. And
            // a pixel stage that never loads its constants would draw with zeros.
            bool table = FragmentMask.HasFlag(ShaderFlags.MaterialTable);
            if (VertexMask.HasFlag(ShaderFlags.MaterialTable) != table)
            {
                Fail(file, 0,
                    "declares MATERIAL_TABLE in one stage's variants only: declare it in both or neither");
                return;
            }

            if (table && (Block.UniformSize > 0)
                && !text.Contains("LOAD_MATERIAL(", StringComparison.Ordinal))
            {
                Fail(file, 0,
                    "declares MATERIAL_TABLE but never loads its properties: begin the pixel stage with LOAD_MATERIAL(input.materialRow);");
                return;
            }

            Programs.Add(new ShaderCheckProgram
            {
                Text = Expanded,
                VertexEntryPoint = options.VertexEntryPoint,
                FragmentEntryPoint = options.FragmentEntryPoint,
                VertexMask = VertexMask,
                FragmentMask = FragmentMask,
            });
        }
        else
        {
            // The variants are the template's; a variants line would say otherwise.
            if (ShaderVariants.ParseStageVariantDirective(text, ShaderStage.Vertex).Present
                || ShaderVariants.ParseStageVariantDirective(text, ShaderStage.Fragment).Present)
            {
                Fail(file, 0,
                    "a surface shader's variants are the engine's: remove its // variants lines");
                return;
            }

            HasVertex = DefinesVertexFunction(text);
            bool hasAlphaCutoff = false;
            bool hasDistortionStrength = false;
            foreach (ShaderProperty property in Block.Properties)
            {
                hasAlphaCutoff |= (property.Name == "AlphaCutoff")
                    && (property.Type == ShaderPropertyType.Float);
                hasDistortionStrength |= (property.Name == "DistortionStrength")
                    && (property.Type == ShaderPropertyType.Float);
            }

            // A distortion surface's forward program writes an offset, in a pass of its own.
            bool distortion = Surface == SurfaceModel.Distortion;
            string forwardTemplate = distortion ? "forward_distortion.hlsli" : "forward.hlsli";
            ShaderFlags forwardFragmentMask = distortion
                ? SurfaceDistortionFragmentMask
                : SurfaceForwardFragmentMask;
            (string Suffix, string Pass, ShaderFlags VertexMask, ShaderFlags FragmentMask)[] passes =
            [
                (string.Empty, forwardTemplate, SurfaceForwardVertexMask, forwardFragmentMask),
                (ShaderSource.DepthProgramSuffix, "depth.hlsli", SurfaceDepthVertexMask,
                    SurfaceDepthFragmentMask),
                (ShaderSource.PickProgramSuffix, "pick.hlsli", SurfacePickVertexMask,
                    SurfacePickFragmentMask),
            ];
            foreach ((string Suffix, string Pass, ShaderFlags VertexMask, ShaderFlags FragmentMask)
                pass in passes)
            {
                Programs.Add(new ShaderCheckProgram
                {
                    Suffix = pass.Suffix,
                    Text = SurfaceProgramText(Expanded, file, Surface, HasVertex, hasAlphaCutoff,
                        hasDistortionStrength, pass.Pass),
                    VertexEntryPoint = "VSMain",
                    FragmentEntryPoint = "PSMain",
                    VertexMask = pass.VertexMask,
                    FragmentMask = pass.FragmentMask,
                });
            }

            Expanded = Programs[0].Text;
            VertexMask = SurfaceForwardVertexMask;
            FragmentMask = forwardFragmentMask;
        }

        List<string> undeclared = [];
        ShaderVariants.FindUndeclaredFlagUses(text, VertexMask | FragmentMask, undeclared);
        foreach (string flag in undeclared)
        {
            if (Surface == SurfaceModel.None)
            {
                Fail(file, 0,
                    $"tests {flag} but no stage declares it (add it to a // variants(vertex): or // variants(fragment): line)");
            }
            else
            {
                Fail(file, 0, $"tests {flag}, which a surface shader does not compile");
            }
        }

        if (undeclared.Count != 0)
        {
            return;
        }

        ShaderCompiler? compiler = options.Compiler;
        ShaderCompiler? owned = null;
        try
        {
            if (compiler == null)
            {
                owned = new ShaderCompiler();
                if (!owned.Initialize().IsOk)
                {
                    Fail(file, 0, "the DXC compiler is unavailable");
                    return;
                }

                compiler = owned;
            }

            string[] includePaths = [options.ShaderLibrary];
            List<ShaderFlags> variants = [];
            List<ShaderDefine> defines = [];
            foreach (ShaderCheckProgram program in Programs)
            {
                if (!CompileProgram(program, file, options, compiler, includePaths, variants,
                        defines))
                {
                    // The next program would report the same error in the author's text.
                    break;
                }
            }
        }
        finally
        {
            owned?.Dispose();
        }

        ReportEngineNameClashes(file);
    }

    private static bool IsIdent(char c) => char.IsLetterOrDigit(c) || (c == '_');

    /// Compiles a program's stages at the depth asked; false at its first failure, recorded.
    private bool CompileProgram(ShaderCheckProgram program, string file,
        ShaderCheckOptions options, ShaderCompiler compiler, string[] includePaths,
        List<ShaderFlags> variants, List<ShaderDefine> defines)
    {
        bool preserveInterface = ShaderVariants.ParsePreserveInterfaceDirective(program.Text);
        (ShaderStage Stage, string EntryPoint, ShaderFlags Mask)[] stages =
        [
            (ShaderStage.Vertex, program.VertexEntryPoint, program.VertexMask),
            (ShaderStage.Fragment, program.FragmentEntryPoint, program.FragmentMask),
        ];
        foreach ((ShaderStage Stage, string EntryPoint, ShaderFlags Mask) stage in stages)
        {
            variants.Clear();
            if (options.Depth == ShaderCheckDepth.EveryVariant)
            {
                ShaderVariants.EnumerateVariants(stage.Mask, variants);
            }
            else
            {
                variants.Add(ShaderFlags.None);
            }

            foreach (ShaderFlags flags in variants)
            {
                defines.Clear();
                ShaderFlagNames.AppendDefines(flags, defines);
                CompileOptions compile = new CompileOptions
                {
                    Defines = [.. defines],
                    BindingShifts = BindingShifts.Standard,
                    BindingShiftSets = 4,
                    SourceName = file,

                    // As the runtime compiles it.
                    PreserveInterface = preserveInterface,
                };
                if (options.ShaderLibrary.Length != 0)
                {
                    compile.IncludePaths = includePaths;
                }

                CompileResult result = compiler.Compile(
                    System.Text.Encoding.UTF8.GetBytes(program.Text), stage.Stage,
                    stage.EntryPoint, ShaderTarget.SPIRV, compile);
                if (result.Success)
                {
                    continue;
                }

                int first = Errors.Count;
                string messages = result.Messages ?? string.Empty;
                if (!ParseCompilerDiagnostics(messages, Errors))
                {
                    Fail(file, 0, (messages.Length == 0) ? "the compile failed" : messages);
                }

                // The flags the failing compile had, when it had any: an error under a flag reads
                // differently from one in every variant. (Not the stage: DXC compiles the whole file
                // for each, so an error anywhere fails the first stage tried.)
                if (defines.Count != 0)
                {
                    StringBuilder context = new StringBuilder(" (under ");
                    for (int d = 0; d < defines.Count; d++)
                    {
                        if (d > 0)
                        {
                            _ = context.Append(' ');
                        }

                        _ = context.Append(defines[d].Name);
                    }

                    _ = context.Append(')');
                    string suffix = context.ToString();
                    for (int i = first; i < Errors.Count; i++)
                    {
                        Errors[i].Message += suffix;
                    }
                }

                // One stage's first failure says what is wrong; the rest repeat it.
                return false;
            }
        }

        return true;
    }

    /// A property named like one of the engine's own declarations (the vertex stage's `Tint`, say)
    /// is a redefinition DXC reports in the engine's file: reported at the property instead.
    private void ReportEngineNameClashes(string file)
    {
        foreach (ShaderDiagnostic diagnostic in Errors)
        {
            if ((diagnostic.File == file)
                || !diagnostic.Message.StartsWith(RedefinitionPrefix, StringComparison.Ordinal))
            {
                continue;
            }

            string rest = diagnostic.Message[RedefinitionPrefix.Length..];
            int quote = rest.IndexOf('\'');
            if (quote < 0)
            {
                continue;
            }

            string name = rest[..quote];
            foreach (ShaderProperty property in Block.Properties)
            {
                if (property.Name != name)
                {
                    continue;
                }

                string engineFile = diagnostic.File;
                uint engineLine = diagnostic.Line;
                diagnostic.Message = string.Create(CultureInfo.InvariantCulture,
                    $"property '{name}' takes a name the engine's shaders already use ({engineFile}:{engineLine}); rename it");
                diagnostic.File = file;
                diagnostic.Line = property.Line;
                diagnostic.Column = 0;
                break;
            }
        }
    }

    private void Fail(string file, uint line, string message) =>
        Errors.Add(new ShaderDiagnostic
        {
            File = file,
            Line = line,
            Message = message,
        });
}
