namespace Diligent.RHI;

public struct AccelStructDesc
{
    public AccelStructType Type = AccelStructType.BottomLevel;
    public AccelStructBuildFlags Flags = AccelStructBuildFlags.PreferFastTrace;
    public string? Label = null;

    public AccelStructDesc()
    {
    }
}
