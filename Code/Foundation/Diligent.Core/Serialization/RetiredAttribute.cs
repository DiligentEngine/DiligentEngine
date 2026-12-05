using System;

namespace Diligent.Core.Serialization;

/// A field the layout no longer has, which data stored before version <see cref="Until"/> still
/// carries: [Serializable]'s body reads it from such data alone (its legacy reader,
/// minReadVersion) and never writes it, so the value an older file held reaches the code that
/// carries it forward while every file saved since, and every copy made through the serializer,
/// holds none.
///
/// <see cref="Key"/> names what the older data stored it under, when that is not the field's own
/// wire key (a field renamed for what it holds now). It stands where the field stood in the older
/// layout, so a positional payload reads it in order.
[AttributeUsage(AttributeTargets.Field, AllowMultiple = false, Inherited = false)]
public sealed class RetiredAttribute : Attribute
{
    public RetiredAttribute(uint until, string? key = null)
    {
        Until = until;
        Key = key;
    }

    /// The data version that dropped the field.
    public uint Until { get; }

    /// The key older data stored it under; null for the field's own.
    public string? Key { get; }
}
