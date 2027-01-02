namespace Diligent.Shaders.Pipeline;

using global::System.Globalization;

/// One error in a shader: where (the file it is in, which may be an engine library file the shader
/// includes; 1 based line and column, nought when unknown) and what.
public sealed class ShaderDiagnostic
{
    public string File = string.Empty;

    public uint Line;

    public uint Column;

    public string Message = string.Empty;

    /// `file:line:column: message`, `file:line: message` or, for the whole file, `file: message`:
    /// the form the Console and the cook print and a terminal makes clickable.
    ///
    /// The Beef appended into a caller's String; here it RETURNS the text, as every other engine
    /// function that answers with text now does.
    public string Format()
    {
        if (Line == 0)
        {
            // About the whole file.
            return string.Create(CultureInfo.InvariantCulture, $"{File}: {Message}");
        }

        return (Column != 0)
            ? string.Create(CultureInfo.InvariantCulture, $"{File}:{Line}:{Column}: {Message}")
            : string.Create(CultureInfo.InvariantCulture, $"{File}:{Line}: {Message}");
    }
}

/// Which variants a check compiles. The cook proves every one; a live check as you type compiles
/// each stage's base variant, the one every draw starts from, and leaves the flags to the cook so
/// typing stays responsive.
public enum ShaderCheckDepth : byte
{
    BaseVariants,
    EveryVariant,
}

/// A surface shader's shading model (its `// surface:` line); None for a low-level shader.
public enum SurfaceModel : byte
{
    None,
    Lit,
    Unlit,

    /// Draws no colour: its Surface() says how far to move the picture behind it, for a material
    /// with the Distortion blend.
    Distortion,
}

public struct ShaderCheckOptions
{
    public string VertexEntryPoint;

    public string FragmentEntryPoint;

    /// The engine's Shaders/ folder, the include path; empty is none.
    public string ShaderLibrary;

    public ShaderCheckDepth Depth;

    /// A compiler to reuse (a page checking on every pause in typing); null: one is made for this
    /// check.
    public ShaderCompiler? Compiler;

    /// The Beef stated these in field initialisers, which a C# `default` would not run: the options
    /// are always asked for as `new ShaderCheckOptions()`.
    public ShaderCheckOptions()
    {
        VertexEntryPoint = "VSMain";
        FragmentEntryPoint = "PSMain";
        ShaderLibrary = string.Empty;
        Depth = ShaderCheckDepth.EveryVariant;
        Compiler = null;
    }
}

/// One program a shader compiles to: what the shader system registers under the shader's name plus
/// `Suffix` (empty for the main one).
public sealed class ShaderCheckProgram
{
    public string Suffix = string.Empty;

    public string Text = string.Empty;

    public string VertexEntryPoint = string.Empty;

    public string FragmentEntryPoint = string.Empty;

    public ShaderFlags VertexMask = ShaderFlags.None;

    public ShaderFlags FragmentMask = ShaderFlags.None;
}
