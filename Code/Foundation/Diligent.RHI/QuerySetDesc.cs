namespace Diligent.RHI;

public struct QuerySetDesc
{
    public QueryType Type = QueryType.Timestamp;
    public uint Count = 0;
    public string? Label = null;

    public QuerySetDesc()
    {
    }
}
