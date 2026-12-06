using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.Input;

/// The user's rebinds, as an overlay.
///
/// NOT part of the asset. It is a section of the user's own settings, applied over a COPY of the
/// asset at load and after each rebind, so resetting to default is simply removing an override and
/// the asset itself never changes. That is what makes "restore defaults" exact rather than an
/// attempt to remember what the defaults were.
public sealed class InputBindingOverrides : ISerializable
{
    public List<InputBindingOverride> Overrides { get; } = [];

    /// Makes the section loadable by its type name (a save file holds it). Safe to call again.
    public static void Register(SerializableRegistry? registry = null)
    {
        SerializableRegistry target = registry ?? GlobalSerializableRegistry.Current;
        target.Register(TypeId.Of("Diligent.Input.InputBindingOverrides"),
            () => new InputBindingOverrides());
    }

    /// Sets, or replaces, the bindings for one action.
    public void Set(string setName, string actionName, ReadOnlySpan<Binding> bindings)
    {
        foreach (InputBindingOverride existing in Overrides)
        {
            if (string.Equals(existing.SetName, setName, StringComparison.Ordinal)
                && string.Equals(existing.ActionName, actionName, StringComparison.Ordinal))
            {
                existing.Bindings.Clear();
                existing.Bindings.AddRange(bindings);
                return;
            }
        }

        InputBindingOverride fresh = new InputBindingOverride();
        fresh.SetName = setName;
        fresh.ActionName = actionName;
        fresh.Bindings.AddRange(bindings);
        Overrides.Add(fresh);
    }

    /// Drops one action's override, which puts it back to what the asset says.
    public void Clear(string setName, string actionName)
    {
        for (int i = 0; i < Overrides.Count; i++)
        {
            if (string.Equals(Overrides[i].SetName, setName, StringComparison.Ordinal)
                && string.Equals(Overrides[i].ActionName, actionName, StringComparison.Ordinal))
            {
                Overrides.RemoveAt(i);
                return;
            }
        }
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        bool writing = ar.Mode == SerializeMode.Write;

        uint count = writing ? (uint)Overrides.Count : 0;
        ar.Key("overrides");
        ar.BeginArray(ref count);

        if (!writing)
        {
            Overrides.Clear();
            for (uint i = 0; i < count; i++)
            {
                Overrides.Add(new InputBindingOverride());
            }
        }

        for (uint i = 0; i < count; i++)
        {
            InputBindingOverride entry = Overrides[(int)i];

            string setName = entry.SetName;
            Serializing.Serialize(ar, "set", ref setName);
            entry.SetName = setName;

            string actionName = entry.ActionName;
            Serializing.Serialize(ar, "action", ref actionName);
            entry.ActionName = actionName;

            uint bindingCount = writing ? (uint)entry.Bindings.Count : 0;
            ar.Key("bindings");
            ar.BeginArray(ref bindingCount);

            if (!writing)
            {
                entry.Bindings.Clear();
                for (uint b = 0; b < bindingCount; b++)
                {
                    entry.Bindings.Add(new Binding());
                }
            }

            for (uint b = 0; b < bindingCount; b++)
            {
                Binding binding = entry.Bindings[(int)b];
                InputMapSerialization.SerializeBinding(ar, ref binding);
                entry.Bindings[(int)b] = binding;
            }

            ar.EndArray();
        }

        ar.EndArray();
    }

    /// Applies the overlay onto map, which must be a COPY: the caller keeps the asset pristine,
    /// and an override naming a set or action that no longer exists is ignored rather than
    /// resurrecting it, since a map edit is allowed to invalidate a rebind.
    public void ApplyTo(InputMap map)
    {
        ArgumentNullException.ThrowIfNull(map);

        foreach (InputBindingOverride entry in Overrides)
        {
            ActionSet? set = map.FindSet(entry.SetName);
            if (set == null)
            {
                continue;
            }

            foreach (InputAction action in set.Actions)
            {
                if (!string.Equals(action.Name, entry.ActionName, StringComparison.Ordinal))
                {
                    continue;
                }

                action.Bindings.Clear();
                action.Bindings.AddRange(entry.Bindings);
                break;
            }
        }
    }
}
