using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.Input;

/// A whole game's bindings: the sets, their actions, and the bindings under them.
///
/// Pure DATA. Evaluating it is the runtime's job, which is what lets an editor, a cooker and a
/// game all hold the same thing and mean the same by it.
public sealed class InputMap : ISerializable
{
    public List<ActionSet> Sets { get; } = [];

    /// Self describing, so a map nests wherever a serializable does: the cooked resource wrapping
    /// one does not have to know its layout, and neither does anything else.
    public void Serialize(ISerializer ar) => InputMapSerialization.SerializeInputMap(ar, this);

    /// The set with this name, or null.
    public ActionSet? FindSet(string name)
    {
        foreach (ActionSet set in Sets)
        {
            if (string.Equals(set.Name, name, StringComparison.Ordinal))
            {
                return set;
            }
        }

        return null;
    }

    /// Deep copies into target, which is how a pristine asset stays pristine: the overrides are
    /// applied to a copy, never to the thing that was loaded.
    public void CopyTo(InputMap target)
    {
        ArgumentNullException.ThrowIfNull(target);

        target.Sets.Clear();
        foreach (ActionSet set in Sets)
        {
            ActionSet copy = new ActionSet();
            copy.Name = set.Name;
            copy.Priority = set.Priority;

            foreach (InputAction action in set.Actions)
            {
                InputAction actionCopy = new InputAction();
                actionCopy.Name = action.Name;
                actionCopy.Kind = action.Kind;
                actionCopy.Processors = action.Processors;
                actionCopy.Interaction = action.Interaction;
                actionCopy.Bindings.AddRange(action.Bindings);
                copy.Actions.Add(actionCopy);
            }

            target.Sets.Add(copy);
        }
    }
}
