namespace Diligent.RHI;

/// A block of GPU queries of one kind, indexed by slot.
public interface IQuerySet
{
    QueryType Type { get; }

    uint Count { get; }
}
