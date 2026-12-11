namespace Diligent.Engine.Render;

/// One offerable scene pass multisampling level: the count, and what to call it.
public readonly struct MsaaLevel
{
    public MsaaLevel(uint samples, string label)
    {
        Samples = samples;
        Label = label;
    }

    public uint Samples { get; }

    /// A string where the Beef held a StringView into the literal: both are the literal itself.
    public string Label { get; }
}
