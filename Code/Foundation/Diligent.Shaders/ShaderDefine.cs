namespace Diligent.Shaders;

/// One preprocessor definition handed to the compile.
///
/// Strings rather than the Beef's views: a define lives only as long as the compile it
/// configures, and a C# string is already a reference to text the caller owns, so there is
/// nothing a view would save.
public readonly struct ShaderDefine
{
    public ShaderDefine(string name, string value)
    {
        Name = name;
        Value = value;
    }

    public string Name { get; }

    public string Value { get; }
}
