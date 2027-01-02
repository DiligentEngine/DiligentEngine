namespace Diligent.Shaders;

using global::System;
using global::System.Collections.Generic;
using global::System.Globalization;
using global::System.Text;
using Diligent.Core;

/// A material parameter's type as a properties block declares it.
public enum ShaderPropertyType : byte
{
    Float,
    Float2,
    Float3,
    Float4,
    Int,

    /// An authored sRGB rgba; the shader reads it linear (a float4).
    Color,

    /// An authored sRGB rgb, linear intensity in w (a float4).
    ColorHdr,

    /// A Texture2D.
    Texture,
    TextureCube,
    Sampler,
}

/// One declaration of a properties block, laid out.
public sealed class ShaderProperty
{
    public string Name { get; set; } = string.Empty;

    public ShaderPropertyType Type { get; set; } = ShaderPropertyType.Float;

    /// The default (an int's in X).
    public Float4 Value { get; set; }

    public bool HasRange { get; set; }

    public float RangeMin { get; set; }

    public float RangeMax { get; set; }

    /// Where it is declared, 1 based.
    public uint Line { get; set; }

    /// A uniform's byte offset in the cbuffer.
    public uint Offset { get; set; }

    /// A uniform's byte size; nought for a texture or sampler.
    public uint Size { get; set; }

    /// A texture's tN or a sampler's sN.
    public uint Binding { get; set; }

    public void CopyTo(ShaderProperty other)
    {
        ArgumentNullException.ThrowIfNull(other);
        other.Name = Name;
        other.Type = Type;
        other.Value = Value;
        other.HasRange = HasRange;
        other.RangeMin = RangeMin;
        other.RangeMax = RangeMax;
        other.Line = Line;
        other.Offset = Offset;
        other.Size = Size;
        other.Binding = Binding;
    }
}

/// A malformed line of a properties block.
public sealed class ShaderPropertyError
{
    /// 1 based.
    public uint Line { get; set; }

    public string Message { get; set; } = string.Empty;
}

/// What ShaderProperties.Parse found. Present false: the source declares no block, which is a
/// valid shader with no material parameters.
public sealed class ShaderPropertiesBlock
{
    public bool Present { get; set; }

    /// The offset of the "properties" line's start.
    public int Begin { get; set; }

    /// The offset just past the closing brace's line.
    public int End { get; set; }

    /// The "properties" line, 1 based.
    public uint FirstLine { get; set; }

    /// The closing brace's line.
    public uint LastLine { get; set; }

    /// In declaration order.
    public List<ShaderProperty> Properties { get; } = [];

    public List<ShaderPropertyError> Errors { get; } = [];

    /// The cbuffer's size, nought when there are no uniforms.
    public uint UniformSize { get; set; }

    public bool IsOk => Errors.Count == 0;

    public ShaderProperty? Find(ReadOnlySpan<char> name)
    {
        foreach (ShaderProperty property in Properties)
        {
            if (name.SequenceEqual(property.Name))
            {
                return property;
            }
        }

        return null;
    }
}

/// The "properties { ... }" block a custom shader declares its material parameters in, and
/// the HLSL generated from it. The block is the ONE declaration of a shader's material
/// layout: the engine replaces it with the set-2 declarations (the Material cbuffer, the
/// textures and the samplers), so the layout a material is cooked with and the one the shader
/// reads cannot disagree.
///
///     properties
///     {
///         Color   BaseColor = (1, 1, 1, 1);
///         float   Bands     = 3   [1, 8];
///         Texture AlbedoMap;
///         Sampler MainSampler;
///     }
///
/// One declaration per line: a type, a name, an optional default and, for a float or an int,
/// an optional [min, max] range (the editor's slider). The cbuffer follows HLSL's packing
/// rules, through PackCbufferMember, which MaterialBuilder uses too.
///
/// Every offset here is a CHARACTER offset where the Beef's was a byte offset. HLSL is ASCII
/// in practice and the two agree there; what matters either way is that Begin, End and the
/// substring that splices them are all in the same units, which they are.
public static class ShaderProperties
{
    /// Where every effect's cbuffer binds: binding 1 of the material's set (the material's
    /// own buffer is b0, its textures and samplers sit at their shifts).
    public const string EffectRegister = "register(b1, space2)";

    public const uint NoEffectGate = uint.MaxValue;

    private static readonly TypeRow[] Types =
    [
        new TypeRow("float", ShaderPropertyType.Float, 1, "float"),
        new TypeRow("float2", ShaderPropertyType.Float2, 2, "float2"),
        new TypeRow("float3", ShaderPropertyType.Float3, 3, "float3"),
        new TypeRow("float4", ShaderPropertyType.Float4, 4, "float4"),
        new TypeRow("int", ShaderPropertyType.Int, 1, "int"),
        new TypeRow("Color", ShaderPropertyType.Color, 4, "float4"),
        new TypeRow("ColorHdr", ShaderPropertyType.ColorHdr, 4, "float4"),
        new TypeRow("Texture", ShaderPropertyType.Texture, 0, "Texture2D"),
        new TypeRow("TextureCube", ShaderPropertyType.TextureCube, 0, "TextureCube"),
        new TypeRow("Sampler", ShaderPropertyType.Sampler, 0, "SamplerState"),
    ];

    private static readonly Grammar PropertiesGrammar = new Grammar("properties", true, false);

    private static readonly Grammar EffectGrammar = new Grammar("effect", false, true);

    /// HLSL's cbuffer packing, the one rule every material block is laid out by: a member is
    /// aligned to its own size and never crosses a 16 byte row (a float3 then a float share a
    /// row; a float2 at 12 moves to 16). Returns the member's offset and advances cursor past
    /// it.
    public static uint PackCbufferMember(ref uint cursor, uint size)
    {
        uint offset = cursor;
        if ((size > 0) && ((offset / 16) != ((offset + size - 1) / 16)))
        {
            offset = (offset + 15) & ~15u;
        }

        cursor = offset + size;
        return offset;
    }

    /// A cbuffer's size: its members' extent rounded up to a whole row.
    public static uint CbufferSize(uint cursor) => (cursor + 15) & ~15u;

    /// The HLSL type a property declares.
    public static string HlslType(ShaderPropertyType type) => RowOf(type).Hlsl;

    /// Finds and parses the source's properties block into outBlock. Errors carry their line;
    /// the block's place (Begin, End, FirstLine, LastLine) is what Expand replaces.
    public static void Parse(string source, ShaderPropertiesBlock outBlock)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(outBlock);

        uint line = 0;
        int start = FindBlockStart(source, PropertiesGrammar.Keyword, 0, ref line);
        if (start >= source.Length)
        {
            // No block: a shader without material parameters.
            return;
        }

        BlockParse parse = new BlockParse();
        ParseBlockAt(source, start, line, PropertiesGrammar, outBlock, parse);
    }

    /// The set-2 declarations a block stands for: the Material cbuffer (members in order,
    /// which HLSL packs exactly as PackCbufferMember did), then each texture and sampler at
    /// its slot.
    public static void GenerateMaterialDeclarations(ShaderPropertiesBlock block,
        StringBuilder outHlsl)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(outHlsl);

        AppendMaterialConstants(outHlsl, block.Properties);
        foreach (ShaderProperty property in block.Properties)
        {
            if (property.Size != 0)
            {
                continue;
            }

            string register = (property.Type == ShaderPropertyType.Sampler) ? "s" : "t";
            outHlsl.Append(CultureInfo.InvariantCulture,
                $"{RowOf(property.Type).Hlsl} {property.Name} : register({register}{property.Binding}, space2);\n");
        }
    }

    /// The source as the compiler sees it: the properties block replaced by its declarations,
    /// then #line so every line after it keeps the number (and file name) its author sees. A
    /// source with no block is returned as it is. The parse lands in outBlock, for its table
    /// and its errors.
    public static void Expand(string source, string fileName, StringBuilder outSource,
        ShaderPropertiesBlock outBlock)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(outSource);

        Parse(source, outBlock);
        if (!outBlock.Present)
        {
            outSource.Append(source);
            return;
        }

        outSource.Append(source, 0, outBlock.Begin);
        GenerateMaterialDeclarations(outBlock, outSource);
        AppendLineDirective(outSource, outBlock.LastLine + 1, fileName);
        outSource.Append(source, outBlock.End, source.Length - outBlock.End);
    }

    /// Whether the source declares an effect block at all: the cheap test the compiler makes
    /// on every include before it parses one.
    public static bool HasEffect(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        uint line = 0;
        return FindBlockStart(source, EffectGrammar.Keyword, 0, ref line) < source.Length;
    }

    /// Finds and parses the first effect block at or after offset from (a line start) into
    /// outBlock. Errors carry their line, the header's first; a block with errors still
    /// reports its place.
    public static void ParseEffect(string source, int from, ShaderEffectBlock outBlock)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(outBlock);

        uint line = 0;
        int start = FindBlockStart(source, EffectGrammar.Keyword, from, ref line);
        if (start >= source.Length)
        {
            return;
        }

        ShaderPropertiesBlock body = new ShaderPropertiesBlock();
        BlockParse parse = new BlockParse();
        ParseBlockAt(source, start, line, EffectGrammar, body, parse);

        outBlock.Present = true;
        outBlock.Begin = body.Begin;
        outBlock.End = body.End;
        outBlock.FirstLine = body.FirstLine;
        outBlock.LastLine = body.LastLine;
        ParseEffectHeader(parse.Header, body.FirstLine, outBlock.Effect, outBlock.Errors);
        foreach (ShaderPropertyError error in body.Errors)
        {
            outBlock.Errors.Add(error);
        }

        // Moved.
        body.Errors.Clear();

        // One switch per effect: the renderer turns the variant on while it is above zero, so
        // none leaves the effect unreachable and two leave it ambiguous. (A block without its
        // braces has said what is wrong with it already.)
        if (parse.Closed && (parse.GateMarks == 0))
        {
            AddError(outBlock.Errors, outBlock.FirstLine,
                "an effect needs one float property marked (gate): the value that turns it on");
        }
        else if (parse.Gates.Count > 1)
        {
            ShaderProperty second = body.Properties[parse.Gates[1]];
            AddError(outBlock.Errors, second.Line, string.Create(CultureInfo.InvariantCulture,
                $"an effect has one (gate); '{body.Properties[parse.Gates[0]].Name}' is it already"));
        }

        if (parse.Gates.Count != 0)
        {
            outBlock.Effect.GateIndex = (uint)parse.Gates[0];
        }

        foreach (ShaderProperty property in body.Properties)
        {
            outBlock.Effect.Properties.Add(property);
        }

        // Moved.
        body.Properties.Clear();
        outBlock.Effect.UniformSize = body.UniformSize;
    }

    /// Every effect block in a source, in order, appended to outBlocks.
    public static void ParseEffects(string source, List<ShaderEffectBlock> outBlocks)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(outBlocks);

        int from = 0;
        while (from < source.Length)
        {
            ShaderEffectBlock block = new ShaderEffectBlock();
            ParseEffect(source, from, block);
            if (!block.Present)
            {
                break;
            }

            from = (block.End > block.Begin) ? block.End : source.Length;
            outBlocks.Add(block);
        }
    }

    /// The declaration an effect stands for: a struct of its parameters (NameEffect) and a
    /// ConstantBuffer of it named for the effect, at the effect binding, so the effect's code
    /// reads Wind.Strength, as a material and a script address the value. Not a plain cbuffer:
    /// its members would be global names, and a shader that declares the effect's variant
    /// would then refuse a property of its own named Speed or Height. A ConstantBuffer of T
    /// packs its struct by the cbuffer rules, so the offsets are PackCbufferMember's. Nothing
    /// for an effect with no uniforms.
    ///
    /// Under MATERIAL_TABLE it is a global of the struct instead, which LoadNameEffect(row) fills
    /// from the rows that end where the material's own constants begin (`row`, the one its draw
    /// carries): found without knowing how many rows those take. Without the variant the call is
    /// nothing, so a vertex stage writes the one line either way.
    public static void GenerateEffectDeclaration(ShaderEffect effect, StringBuilder outHlsl)
    {
        ArgumentNullException.ThrowIfNull(effect);
        ArgumentNullException.ThrowIfNull(outHlsl);

        bool any = false;
        foreach (ShaderProperty property in effect.Properties)
        {
            any = any || (property.Size != 0);
        }

        if (!any)
        {
            return;
        }

        string structName = EffectStructName(effect.Name);
        outHlsl.Append(CultureInfo.InvariantCulture, $"struct {structName} {{\n");
        AppendUniformMembers(outHlsl, effect.Properties);
        outHlsl.Append("};\n");
        outHlsl.Append(CultureInfo.InvariantCulture,
            $"#ifdef MATERIAL_TABLE\n#include \"material_table.hlsli\"\nstatic {structName} {effect.Name};\n");
        outHlsl.Append(CultureInfo.InvariantCulture,
            $"void Load{structName}(uint _materialRow) {{\n");
        AppendRowLoads(outHlsl, effect.Properties, effect.Name + ".",
            -(int)((effect.UniformSize + 15) / 16));
        outHlsl.Append("}\n#else\n");
        outHlsl.Append(CultureInfo.InvariantCulture,
            $"ConstantBuffer<{structName}> {effect.Name} : {EffectRegister};\n");
        outHlsl.Append(CultureInfo.InvariantCulture,
            $"#define Load{structName}(row)\n#endif\n");
    }

    /// The struct an effect's parameters are declared in: NameEffect.
    public static string EffectStructName(string effectName) =>
        string.Create(CultureInfo.InvariantCulture, $"{effectName}Effect");

    /// The source as the compiler sees it: each effect block replaced by its declaration,
    /// then #line so every later line keeps its number and file name. A block with errors
    /// becomes an #error per error at the error's line instead, so a compile that reaches it
    /// fails naming the file and line even where the caller (an include handler) cannot
    /// report otherwise. A source without a block is returned as it is. The parses land in
    /// outBlocks, for their tables.
    public static void ExpandEffects(string source, string fileName, StringBuilder outSource,
        List<ShaderEffectBlock> outBlocks)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(outSource);
        ArgumentNullException.ThrowIfNull(outBlocks);

        int first = outBlocks.Count;
        ParseEffects(source, outBlocks);
        if (outBlocks.Count == first)
        {
            outSource.Append(source);
            return;
        }

        int cursor = 0;
        for (int i = first; i < outBlocks.Count; i++)
        {
            ShaderEffectBlock block = outBlocks[i];
            outSource.Append(source, cursor, block.Begin - cursor);
            if (block.IsOk)
            {
                GenerateEffectDeclaration(block.Effect, outSource);
            }
            else
            {
                foreach (ShaderPropertyError error in block.Errors)
                {
                    AppendLineDirective(outSource, error.Line, fileName);
                    outSource.Append(CultureInfo.InvariantCulture,
                        $"#error effect: {error.Message}\n");
                }
            }

            AppendLineDirective(outSource, block.LastLine + 1, fileName);
            cursor = block.End;
        }

        outSource.Append(source, cursor, source.Length - cursor);
    }

    /// Parses the block whose first line starts at start (line line): the opening brace, the
    /// declarations a line at a time to the closing brace, then the layout. Fills the block's
    /// place, table and errors; the header and the gates go to parse.
    private static void ParseBlockAt(string source, int start, uint firstLine, Grammar grammar,
        ShaderPropertiesBlock outBlock, BlockParse parse)
    {
        uint line = firstLine;
        outBlock.Present = true;
        outBlock.Begin = start;
        outBlock.FirstLine = line;

        int keywordEnd = start;
        while ((keywordEnd < source.Length) && IsSpace(source[keywordEnd]))
        {
            keywordEnd++;
        }

        keywordEnd += grammar.Keyword.Length;

        // The opening brace: after the keyword on its line, or alone on a following line.
        int at = keywordEnd;
        int headerEnd = source.Length;
        while ((at < source.Length) && (source[at] != '{'))
        {
            if (source[at] == '\n')
            {
                headerEnd = Diligent.Core.Math.Min(headerEnd, at);
                line++;
            }

            at++;
        }

        headerEnd = Diligent.Core.Math.Min(headerEnd, at);
        parse.Header = source[keywordEnd..headerEnd];
        if (at >= source.Length)
        {
            AddError(outBlock, outBlock.FirstLine, string.Create(CultureInfo.InvariantCulture,
                $"{grammar.Keyword} needs a {{ ... }} block"));
            outBlock.End = source.Length;
            outBlock.LastLine = line;
            return;
        }

        // Past the brace.
        at++;

        // Declarations, a line at a time, to the closing brace.
        bool closed = false;
        while (at < source.Length)
        {
            int lineEnd = at;
            while ((lineEnd < source.Length) && (source[lineEnd] != '\n'))
            {
                lineEnd++;
            }

            ReadOnlySpan<char> text = source.AsSpan(at, lineEnd - at);

            // A trailing "//" comment is not part of the declaration.
            int comment = text.IndexOf("//", StringComparison.Ordinal);
            if (comment >= 0)
            {
                text = text[..comment];
            }

            text = text.Trim();
            if (!text.IsEmpty && (text[0] == '}'))
            {
                closed = true;
                outBlock.LastLine = line;
                outBlock.End = (lineEnd < source.Length) ? lineEnd + 1 : lineEnd;
                if (text.Length > 1)
                {
                    AddError(outBlock, line, "nothing may follow the block's }");
                }

                break;
            }

            if (!text.IsEmpty)
            {
                ParseDeclaration(outBlock, text, line, grammar, parse);
            }

            if (lineEnd >= source.Length)
            {
                break;
            }

            at = lineEnd + 1;
            line++;
        }

        if (!closed)
        {
            AddError(outBlock, outBlock.FirstLine, string.Create(CultureInfo.InvariantCulture,
                $"the {grammar.Keyword} block has no closing }}"));
            outBlock.End = source.Length;
            outBlock.LastLine = line;
            return;
        }

        parse.Closed = true;

        // Lay out: uniforms by HLSL's packing, textures t0.. and samplers s0.. in declaration
        // order (what the material system assigns a material with this property list).
        uint cursor = 0;
        uint textures = 0;
        uint samplers = 0;
        bool anyUniform = false;
        foreach (ShaderProperty property in outBlock.Properties)
        {
            switch (property.Type)
            {
                case ShaderPropertyType.Texture:
                case ShaderPropertyType.TextureCube:
                    property.Binding = textures++;
                    break;

                case ShaderPropertyType.Sampler:
                    property.Binding = samplers++;
                    break;

                default:
                    property.Size = RowOf(property.Type).Components * 4;
                    property.Offset = PackCbufferMember(ref cursor, property.Size);
                    anyUniform = true;
                    break;
            }
        }

        outBlock.UniformSize = anyUniform ? CbufferSize(cursor) : 0;
    }

    /// An effect's header, "Name : FLAG", from the text after the keyword on its line.
    private static void ParseEffectHeader(string header, uint line, ShaderEffect effect,
        List<ShaderPropertyError> errors)
    {
        ReadOnlySpan<char> text = header;
        int comment = text.IndexOf("//", StringComparison.Ordinal);
        if (comment >= 0)
        {
            text = text[..comment];
        }

        LineReader reader = new LineReader(text);
        ReadOnlySpan<char> name = reader.Identifier();
        if (name.IsEmpty)
        {
            AddError(errors, line, "an effect needs a name: effect <Name> : <FLAG>");
            return;
        }

        effect.Name = new string(name);
        if (!reader.Take(':'))
        {
            AddError(errors, line,
                "an effect names its variant flag after a colon: effect <Name> : <FLAG>");
            return;
        }

        ReadOnlySpan<char> flagWord = reader.Identifier();
        bool found = false;
        foreach (ShaderFlagName entry in ShaderFlagNames.Table)
        {
            if (flagWord.SequenceEqual(entry.Define))
            {
                effect.Flag = entry.Flag;
                found = true;
                break;
            }
        }

        if (!found)
        {
            StringBuilder message = new StringBuilder();
            message.Append(CultureInfo.InvariantCulture, $"unknown variant flag '{flagWord}' (");
            bool first = true;
            foreach (ShaderFlagName entry in ShaderFlagNames.Table)
            {
                if (!first)
                {
                    message.Append(", ");
                }

                message.Append(entry.Define);
                first = false;
            }

            message.Append(')');
            AddError(errors, line, message.ToString());
            return;
        }

        reader.SkipSpace();
        if (!reader.AtEnd)
        {
            AddError(errors, line, "nothing may follow an effect's flag but its {");
        }
    }

    /// A cbuffer of a block's uniforms in declaration order, which HLSL packs exactly as
    /// PackCbufferMember did. Nothing when the block has none.
    private static void AppendCbuffer(StringBuilder outHlsl, string name, string registerText,
        List<ShaderProperty> properties)
    {
        bool any = false;
        foreach (ShaderProperty property in properties)
        {
            any = any || (property.Size != 0);
        }

        if (!any)
        {
            return;
        }

        outHlsl.Append(CultureInfo.InvariantCulture, $"cbuffer {name} : {registerText} {{\n");
        AppendUniformMembers(outHlsl, properties);
        outHlsl.Append("};\n");
    }

    /// A block's uniforms as members, in declaration order, one per line with its offset.
    private static void AppendUniformMembers(StringBuilder outHlsl,
        List<ShaderProperty> properties)
    {
        foreach (ShaderProperty property in properties)
        {
            if (property.Size == 0)
            {
                continue;
            }

            outHlsl.Append(CultureInfo.InvariantCulture,
                $"    {RowOf(property.Type).Hlsl} {property.Name}; // offset {property.Offset}\n");
        }
    }

    /// The same constants read from the material table (MATERIAL_TABLE, material_table.hlsli): a
    /// global of each property's name and type, and LOAD_MATERIAL(row), which fills them from the
    /// rows the block's buffer would hold. Without the variant, or constants, LOAD_MATERIAL is
    /// nothing and drops its argument, so a stage writes the one line either way.
    private static void AppendMaterialConstants(StringBuilder outHlsl,
        List<ShaderProperty> properties)
    {
        StringBuilder globals = new StringBuilder();
        foreach (ShaderProperty property in properties)
        {
            if (property.Size != 0)
            {
                globals.Append(CultureInfo.InvariantCulture,
                    $"static {RowOf(property.Type).Hlsl} {property.Name};\n");
            }
        }

        if (globals.Length == 0)
        {
            outHlsl.Append("#define LOAD_MATERIAL(row)\n");
            return;
        }

        outHlsl.Append("#ifdef MATERIAL_TABLE\n#include \"material_table.hlsli\"\n");
        outHlsl.Append(globals);
        outHlsl.Append("void LoadMaterialConstants(uint _materialRow) {\n");
        AppendRowLoads(outHlsl, properties, string.Empty, 0);
        outHlsl.Append(
            "}\n#define LOAD_MATERIAL(row) LoadMaterialConstants(row)\n#else\n");
        AppendCbuffer(outHlsl, "Material", "register(b0, space2)", properties);
        outHlsl.Append("#define LOAD_MATERIAL(row)\n#endif\n");
    }

    /// Fills each uniform, named `prefix` and its name, from the material table's rows, the first of
    /// them at `_materialRow` and then `first` (which may come before it).
    private static void AppendRowLoads(StringBuilder outHlsl, List<ShaderProperty> properties,
        string prefix, int first)
    {
        foreach (ShaderProperty property in properties)
        {
            if (property.Size == 0)
            {
                continue;
            }

            int row = first + (int)(property.Offset / 16);
            string lanes = "xyzw".Substring((int)(property.Offset % 16) / 4,
                (int)RowOf(property.Type).Components);
            string value = string.Create(CultureInfo.InvariantCulture,
                $"MaterialRows[_materialRow {(row < 0 ? '-' : '+')} {int.Abs(row)}u].{lanes}");
            if (property.Type == ShaderPropertyType.Int)
            {
                value = $"asint({value})";
            }

            outHlsl.Append(CultureInfo.InvariantCulture,
                $"    {prefix}{property.Name} = {value};\n");
        }
    }

    /// "#line" so the lines after a replaced block keep the number (and file name) their
    /// author sees.
    private static void AppendLineDirective(StringBuilder outSource, uint line, string fileName)
    {
        outSource.Append(CultureInfo.InvariantCulture, $"#line {line}");
        if (!string.IsNullOrEmpty(fileName))
        {
            outSource.Append(CultureInfo.InvariantCulture, $" \"{fileName}\"");
        }

        outSource.Append('\n');
    }

    private static TypeRow RowOf(ShaderPropertyType type)
    {
        foreach (TypeRow row in Types)
        {
            if (row.Type == type)
            {
                return row;
            }
        }

        return Types[0];
    }

    private static bool IsSpace(char c) => (c == ' ') || (c == '\t') || (c == '\r');

    private static bool IsIdentifierStart(char c) => char.IsLetter(c) || (c == '_');

    private static bool IsIdentifier(char c) => char.IsLetterOrDigit(c) || (c == '_');

    private static void AddError(ShaderPropertiesBlock block, uint line, string message) =>
        AddError(block.Errors, line, message);

    private static void AddError(List<ShaderPropertyError> errors, uint line, string message)
    {
        ShaderPropertyError error = new ShaderPropertyError();
        error.Line = line;
        error.Message = message;
        errors.Add(error);
    }

    /// A block's first line: a line whose first token is the keyword, at or after offset from
    /// (a line start). Its start offset, or the source's length when there is none.
    private static int FindBlockStart(string source, string keyword, int from, ref uint outLine)
    {
        int lineStart = 0;
        uint line = 1;
        while (lineStart < source.Length)
        {
            int lineEnd = lineStart;
            while ((lineEnd < source.Length) && (source[lineEnd] != '\n'))
            {
                lineEnd++;
            }

            if (lineStart < from)
            {
                lineStart = lineEnd + 1;
                line++;
                continue;
            }

            int k = lineStart;
            while ((k < lineEnd) && IsSpace(source[k]))
            {
                k++;
            }

            int after = k + keyword.Length;
            if ((after <= lineEnd)
                && source.AsSpan(k, keyword.Length).SequenceEqual(keyword)
                && ((after == lineEnd) || !IsIdentifier(source[after])))
            {
                outLine = line;
                return lineStart;
            }

            lineStart = lineEnd + 1;
            line++;
        }

        return source.Length;
    }

    /// One declaration line, already stripped of a trailing "//" comment.
    private static void ParseDeclaration(ShaderPropertiesBlock block, ReadOnlySpan<char> text,
        uint line, Grammar grammar, BlockParse parse)
    {
        LineReader reader = new LineReader(text);
        ReadOnlySpan<char> typeWord = reader.Identifier();
        TypeRow row = default;
        bool known = false;
        foreach (TypeRow candidate in Types)
        {
            if (typeWord.SequenceEqual(candidate.Keyword))
            {
                row = candidate;
                known = true;
                break;
            }
        }

        if (!known)
        {
            AddError(block, line, string.Create(CultureInfo.InvariantCulture,
                $"unknown property type '{typeWord}' (float, float2, float3, float4, int, Color, ColorHdr, Texture, TextureCube, Sampler)"));
            return;
        }

        if (!grammar.Resources && (row.Components == 0))
        {
            AddError(block, line, string.Create(CultureInfo.InvariantCulture,
                $"'{typeWord}' is not a uniform: an effect takes uniforms only (float, float2, float3, float4, int, Color, ColorHdr)"));
            return;
        }

        ReadOnlySpan<char> name = reader.Identifier();
        if (name.IsEmpty)
        {
            AddError(block, line, "a property needs a name after its type");
            return;
        }

        if (block.Find(name) != null)
        {
            AddError(block, line, string.Create(CultureInfo.InvariantCulture,
                $"'{name}' is declared twice"));
            return;
        }

        ShaderProperty property = new ShaderProperty();
        property.Name = new string(name);
        property.Type = row.Type;
        property.Line = line;

        // Defaults when none is written: white for a colour, black at intensity 1 for an HDR
        // colour (no glow), zero otherwise.
        if (property.Type == ShaderPropertyType.Color)
        {
            property.Value = new Float4(1, 1, 1, 1);
        }
        else if (property.Type == ShaderPropertyType.ColorHdr)
        {
            property.Value = new Float4(0, 0, 0, 1);
        }

        bool gate = false;
        if (!ParseRest(block, ref reader, row, property, line, grammar, parse, ref gate))
        {
            return;
        }

        if (gate)
        {
            parse.Gates.Add(block.Properties.Count);
        }

        block.Properties.Add(property);
    }

    /// The default, the range and the terminating ";": false, with the error added, when the
    /// line is malformed.
    private static bool ParseRest(ShaderPropertiesBlock block, ref LineReader reader,
        TypeRow row, ShaderProperty property, uint line, Grammar grammar, BlockParse parse,
        ref bool gate)
    {
        if (reader.Take('='))
        {
            if (row.Components == 0)
            {
                AddError(block, line, "a texture or sampler takes no default");
                return false;
            }

            Span<float> values = stackalloc float[4];
            int count = 0;
            if (reader.Take('('))
            {
                do
                {
                    if ((count == 4) || !reader.Number(out values[count]))
                    {
                        AddError(block, line, "a default is a number or (a, b, ...)");
                        return false;
                    }

                    count++;
                }
                while (reader.Take(','));

                if (!reader.Take(')'))
                {
                    AddError(block, line, "a default's ( has no )");
                    return false;
                }
            }
            else if (reader.Number(out values[0]))
            {
                count = 1;
            }
            else
            {
                AddError(block, line, "a default is a number or (a, b, ...)");
                return false;
            }

            // A colour may leave its alpha out (opaque).
            bool colour = (property.Type == ShaderPropertyType.Color)
                || (property.Type == ShaderPropertyType.ColorHdr);
            bool colourWithoutAlpha = colour && (count == 3);
            if ((count != (int)row.Components) && !colourWithoutAlpha)
            {
                string plural = (row.Components == 1) ? "value" : "values";
                AddError(block, line, string.Create(CultureInfo.InvariantCulture,
                    $"'{property.Name}' is a {row.Keyword}: its default needs {row.Components} {plural}"));
                return false;
            }

            property.Value = new Float4(values[0], values[1], values[2],
                colourWithoutAlpha ? 1.0f : values[3]);
        }

        if (reader.Take('['))
        {
            if ((property.Type != ShaderPropertyType.Float)
                && (property.Type != ShaderPropertyType.Int))
            {
                AddError(block, line, "a [min, max] range is for a float or an int");
                return false;
            }

            if (!reader.Number(out float rangeMin) || !reader.Take(',')
                || !reader.Number(out float rangeMax) || !reader.Take(']'))
            {
                AddError(block, line, "a range is [min, max]");
                return false;
            }

            property.RangeMin = rangeMin;
            property.RangeMax = rangeMax;
            if (property.RangeMin > property.RangeMax)
            {
                AddError(block, line, "a range's min is above its max");
                return false;
            }

            property.HasRange = true;
        }

        // An effect's switch: "(gate)" after the default and range. Only an effect's grammar
        // reads it; in a properties block the "(" stays the missing ";" error it always was.
        if (grammar.Gates && reader.Take('('))
        {
            // A mistyped marker is one error, not also a missing gate.
            parse.GateMarks++;
            if (!reader.Identifier().SequenceEqual("gate") || !reader.Take(')'))
            {
                AddError(block, line, "the only marker is (gate)");
                return false;
            }

            if (property.Type != ShaderPropertyType.Float)
            {
                AddError(block, line,
                    "the (gate) is a float: the effect is on while it is above zero");
                return false;
            }

            gate = true;
        }

        if (!reader.Take(';'))
        {
            AddError(block, line, "a declaration ends with ;");
            return false;
        }

        reader.SkipSpace();
        if (!reader.AtEnd)
        {
            AddError(block, line, "one declaration per line");
            return false;
        }

        return true;
    }

    private readonly struct TypeRow
    {
        public TypeRow(string keyword, ShaderPropertyType type, uint components, string hlsl)
        {
            Keyword = keyword;
            Type = type;
            Components = components;
            Hlsl = hlsl;
        }

        public string Keyword { get; }

        public ShaderPropertyType Type { get; }

        /// Nought for a resource, which takes no default.
        public uint Components { get; }

        public string Hlsl { get; }
    }

    /// What a kind of block allows. "properties" and "effect" share one parser; they differ in
    /// their keyword, whether textures and samplers may be declared (an effect's values live
    /// in a cbuffer of their own, so it takes uniforms only), and the "(gate)" marker.
    private readonly struct Grammar
    {
        public Grammar(string keyword, bool resources, bool gates)
        {
            Keyword = keyword;
            Resources = resources;
            Gates = gates;
        }

        public string Keyword { get; }

        public bool Resources { get; }

        public bool Gates { get; }
    }

    /// What the shared parse leaves for the block's own rules: the text between the keyword
    /// and the opening brace on the keyword's line (an effect's name and flag), and the
    /// properties marked (gate).
    private sealed class BlockParse
    {
        public string Header { get; set; } = string.Empty;

        /// Indices into the block's properties, valid gates only.
        public List<int> Gates { get; } = [];

        /// Every marker written, valid or not.
        public uint GateMarks { get; set; }

        /// The block reached its closing brace.
        public bool Closed { get; set; }
    }

    /// A cursor over one declaration line.
    ///
    /// A ref struct, which is what a span cursor must be: the Beef's held a StringView, and a
    /// C# struct holding a ReadOnlySpan cannot be a field or boxed. Nothing here does either.
    private ref struct LineReader
    {
        public LineReader(ReadOnlySpan<char> text)
        {
            Text = text;
            At = 0;
        }

        public ReadOnlySpan<char> Text { get; }

        public int At { get; set; }

        public bool AtEnd => At >= Text.Length;

        public char Peek => AtEnd ? '\0' : Text[At];

        public void SkipSpace()
        {
            while (!AtEnd && IsSpace(Text[At]))
            {
                At++;
            }
        }

        public bool Take(char c)
        {
            SkipSpace();
            if (Peek == c)
            {
                At++;
                return true;
            }

            return false;
        }

        public ReadOnlySpan<char> Identifier()
        {
            SkipSpace();
            int start = At;
            if (!AtEnd && IsIdentifierStart(Peek))
            {
                while (!AtEnd && IsIdentifier(Peek))
                {
                    At++;
                }
            }

            return Text[start..At];
        }

        /// A decimal number: a sign, digits, an optional fraction and exponent.
        ///
        /// Parsed with the INVARIANT culture, which the Beef's float.Parse was by nature: a
        /// machine whose locale writes a comma for the decimal point would otherwise read a
        /// shader's defaults differently from the machine that cooked it.
        public bool Number(out float value)
        {
            value = 0.0f;
            SkipSpace();
            int start = At;
            if ((Peek == '-') || (Peek == '+'))
            {
                At++;
            }

            bool digits = false;
            while (!AtEnd && (char.IsAsciiDigit(Peek) || (Peek == '.')))
            {
                digits = digits || (Peek != '.');
                At++;
            }

            if (digits && ((Peek == 'e') || (Peek == 'E')))
            {
                At++;
                if ((Peek == '-') || (Peek == '+'))
                {
                    At++;
                }

                while (!AtEnd && char.IsAsciiDigit(Peek))
                {
                    At++;
                }
            }

            if (!digits)
            {
                At = start;
                return false;
            }

            if (float.TryParse(Text[start..At], NumberStyles.Float,
                CultureInfo.InvariantCulture, out float parsed))
            {
                value = parsed;
                return true;
            }

            At = start;
            return false;
        }
    }
}
