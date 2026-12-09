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
