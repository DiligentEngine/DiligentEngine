namespace Diligent.Shaders;

/// One flag and the #define it emits.
public readonly struct ShaderFlagName
{
    public ShaderFlagName(ShaderFlags flag, string define)
    {
        Flag = flag;
        Define = define;
    }

    public ShaderFlags Flag { get; }

    public string Define { get; }
}
