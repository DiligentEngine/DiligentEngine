using System;

namespace Diligent.GUI;

// ModelIndex + ModelRole: the address of a cell in a Model, and the aspect a view asks for.
// Modeled on eepp's Models::ModelIndex / ModelRole (role only): a row and a column, and for a
// tree model the node's opaque id (InternalId) that locates it under its parent.

/// Which aspect of a cell a view is requesting (display text, a sort key, an icon, ...).
public enum ModelRole
{
    Display,
    Sort,

    /// An image's source (a path), or nothing.
    Icon,

    Custom,

    /// A class on that image, which a sheet styles (a type's category tint).
    IconClass,

    /// Classes on the row's content, space separated, which a sheet styles (a state).
    RowClass,
}

public struct ModelIndex : IEquatable<ModelIndex>
{
    /// -1 = invalid.
    public int Row = -1;

    public int Column = 0;

    /// Opaque node identity a tree model uses to locate the node.
    public long InternalId = -1;

    public ModelIndex()
    {
    }

    public ModelIndex(int row, int column, long internalId)
    {
        Row = row;
        Column = column;
        InternalId = internalId;
    }

    public readonly bool IsValid => (Row >= 0) && (Column >= 0);

    /// The Beef's free MakeModelIndex, which gave the column and the internal id defaults the
    /// constructor does not. A static factory here, since C# has no free functions.
    public static ModelIndex Make(int row, int column = 0, long internalId = -1) =>
        new ModelIndex(row, column, internalId);

    public static bool operator ==(ModelIndex a, ModelIndex b) =>
        (a.Row == b.Row) && (a.Column == b.Column) && (a.InternalId == b.InternalId);

    public static bool operator !=(ModelIndex a, ModelIndex b) => !(a == b);

    public readonly bool Equals(ModelIndex other) => this == other;

    public override readonly bool Equals(object? obj) => (obj is ModelIndex other) && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(Row, Column, InternalId);
}
