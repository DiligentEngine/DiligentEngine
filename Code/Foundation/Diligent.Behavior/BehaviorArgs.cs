using System;

namespace Diligent.Behavior;

/// What a message hands its handler: one value for most, and every value for the few that carry
/// more.
///
/// WHY THIS EXISTS, and it is a gap the port's own integration suite found. A domain's entity event
/// may carry SEVERAL values (physics posts a contact with the other entity, the point, the normal
/// and the speed), and the behaviour system delivered only the first, so a native behaviour could
/// know THAT it was hit and nothing about how hard or where. The Beef's script path passed every
/// argument, so dropping them was a loss against the engine being ported, not a simplification.
///
/// The single value handler stays the common form (`Action&lt;BehaviorValue&gt;`), since most
/// messages carry one; a handler that wants the rest takes this instead and reads them by index.
public readonly struct BehaviorArgs
{
    private readonly BehaviorValue[]? m_values;

    /// A message carrying one value, which is what a send carries.
    public BehaviorArgs(BehaviorValue value)
    {
        m_values = null;
        First = value;
    }

    /// A message carrying several. `values` is BORROWED for the dispatch and must not be kept: the
    /// system reuses its buffer between messages, as the Beef's argument span was reused.
    public BehaviorArgs(BehaviorValue[] values)
    {
        ArgumentNullException.ThrowIfNull(values);

        m_values = values;
        First = (values.Length != 0) ? values[0] : BehaviorValue.None;
    }

    /// The first value, or None: what a one value handler is given.
    public BehaviorValue First { get; }

    public int Count => (m_values != null) ? m_values.Length : (First.IsNone ? 0 : 1);

    /// The value at `index`, or None past the end, so a handler reading an argument a sender did
    /// not pass gets nothing rather than a fault.
    public BehaviorValue this[int index]
    {
        get
        {
            if (index < 0)
            {
                return BehaviorValue.None;
            }

            if (m_values != null)
            {
                return (index < m_values.Length) ? m_values[index] : BehaviorValue.None;
            }

            return (index == 0) ? First : BehaviorValue.None;
        }
    }
}
