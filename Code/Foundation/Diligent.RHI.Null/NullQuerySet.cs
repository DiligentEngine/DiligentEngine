using Diligent.RHI;

namespace Diligent.RHI.Null;

public sealed class NullQuerySet : IQuerySet
{
    public QuerySetDesc Desc { get; private set; }

    public QueryType Type => Desc.Type;

    public uint Count => Desc.Count;

    public void Initialize(QuerySetDesc desc) => Desc = desc;
}
