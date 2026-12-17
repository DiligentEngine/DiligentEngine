using System;

namespace Diligent.Behavior;

/// Exposes a behaviour's field as a property: one an author sets in the inspector, an override
/// replaces and, when <see cref="Replicated"/>, a networked entity carries.
///
///     [BehaviorProperty, Range(0, 30)] private float m_maxSpeed = 11.0f;
///
/// The value the field is initialised with is the property's default. The field may be private; it
/// may not be static or readonly. What reads and writes it is generated (BehaviorPropertyGenerator),
/// so nothing is declared in code and a NativeAOT player needs no reflection.
///
/// The marks a component's field takes say how it shows: Range, Description, DisplayName,
/// VisibleWhen, ReadOnly, Hidden, AsColor. A property computed from something else than one field is
/// declared in code instead (BehaviorProperties.Bind).
///
/// A field is a bool, an int, a long, a float, a string, an enum, a Float3, a Float4, a Color, an
/// EntityHandle, a Ref&lt;T&gt;, or a Guid whose [References] says what it is the id of.
[AttributeUsage(AttributeTargets.Field, Inherited = false, AllowMultiple = false)]
public sealed class BehaviorPropertyAttribute : Attribute
{
    /// Named after its field, without a leading `m_` or `_` and starting in lower case:
    /// `m_maxSpeed` is "maxSpeed".
    public BehaviorPropertyAttribute()
    {
        Name = string.Empty;
    }

    /// Named `name`, whatever its field is called: what keeps a saved value after a rename.
    public BehaviorPropertyAttribute(string name)
    {
        Name = name;
    }

    /// The property's name; empty for the field's.
    public string Name { get; }

    /// Kept the same on every peer of a networked game (BehaviorReplication).
    public bool Replicated { get; set; }
}
