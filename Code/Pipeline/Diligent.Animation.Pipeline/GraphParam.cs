namespace Diligent.Animation.Pipeline;

/// One graph parameter in the edit model: its name, type and authored default.
public sealed class GraphParam
{
    public string Name = string.Empty;

    /// AnimationParameterType: 0 float, 1 int, 2 bool, 3 trigger.
    public byte Type;

    public float FloatValue;

    public int IntValue;

    public bool BoolValue;
}
