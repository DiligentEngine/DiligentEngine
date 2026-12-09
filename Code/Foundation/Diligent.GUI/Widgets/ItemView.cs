namespace Diligent.GUI;

public enum SelectionMode
{
    Single,
    Multi,
}

/// How an item view lays its items out: rows down (List), or cells across then down (Grid).
public enum ItemLayout : byte
{
    List,
    Grid,
}

/// Row heights in a sum tree (a Fenwick tree): the offset of a row and the row at an offset
/// in O(log n), a height changed in O(log n); inserts and removals rebuild it, O(n).
public partial class RowHeights
{
}

/// A native row factory: a row's content made once per pooled row of a type, and filled for
/// each item it shows. A class: it owns its callbacks.
public partial class RowFactory
{
}

/// One realised row: the view's container round a factory's content. It shows `:selected`
/// and draws the view's ::selection part under its content while selected.
public partial class ItemRow
{
}

// A row made from a markup template: the template's tree, and the attributes it fills from
// the item it shows.
public partial class TemplateRowContent
{
}

public abstract partial class ItemView
{
    private partial class Pool
    {
    }

    private partial class RowTemplate
    {
    }
}
