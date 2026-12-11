namespace Diligent.Animation.Pipeline;

/// One transition condition in the edit model.
public sealed class GraphCondition
{
    public int ParamIndex = -1;

    /// ComparisonOp value.
    public byte Op;

    public float Threshold;
}
