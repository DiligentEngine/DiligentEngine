namespace Diligent.GUI;

public enum SortOrder
{
    None,
    Ascending,
    Descending,
}

/// Where in a row a drop lands: before it, onto it (a tree's child), or after it.
public enum DropPlace : byte
{
    Before,
    On,
    After,
}

/// A drop on a view, as its model hears it: what is dropped, where (a row and a place; an
/// invalid row is the end of the top level), with which effect, and, from a view, the ids of
/// the rows dragged and their model. It borrows all of them from the one asking.
public partial struct ModelDrop
{
}

// What a model tells a view. Each range defaults to a reset, so a client follows only the
// ranges it can.
public interface IModelClient
{
}

public abstract partial class IModel
{
}

/// Ids for a flat model's rows: one per row, handed out in turn, moving with its row. Finding
/// an id's row is a lookup (an accessibility node asks it for every item it describes), its
/// index made again on the first ask after the rows change.
public partial class RowIds
{
}
