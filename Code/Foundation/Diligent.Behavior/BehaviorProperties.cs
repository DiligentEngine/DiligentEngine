using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Behavior;

/// One tunable a behaviour exposes: the name an authored override and a replicated value name it
/// by, what kind it holds, whether it travels with a networked entity, and how to read and write
/// it.
public sealed class BehaviorPropertyBinding
{
    public BehaviorPropertyBinding(string name, BehaviorValueKind kind,
        Func<BehaviorValue> read, Action<BehaviorValue> write, bool replicated)
    {
        Name = name;
        Kind = kind;
        Read = read;
        Write = write;
        Replicated = replicated;
    }

    public string Name { get; }

    public BehaviorValueKind Kind { get; }

    /// Travels with a networked entity: the host writes the live value and a peer writes it back
    /// in (BehaviorReplication).
    public bool Replicated { get; }

    public Func<BehaviorValue> Read { get; }

    public Action<BehaviorValue> Write { get; }

    /// The name's hash, which an override is keyed by so a rename is detectable rather than
    /// silently orphaning the value.
    public ulong Hash => BehaviorPropertyNames.HashOf(Name);
}

/// The tunables one behaviour exposes, in the order it declared them.
///
/// DECLARED, not reflected, for the same reason the messages are: the player cannot read a field by
/// name. The Beef harvested `[BehaviorProperty]` fields at cook time and wrote values through the
/// script runtime's property path; here a behaviour hands over a getter and a setter, which is one
/// line per tunable and gives the inspector, the authored overrides and the replication the same
/// list without any of them reflecting.
public sealed class BehaviorProperties
{
    private readonly List<BehaviorPropertyBinding> m_bindings = [];

    public IReadOnlyList<BehaviorPropertyBinding> Bindings => m_bindings;

    public int Count => m_bindings.Count;

    /// Exposes `name`, replacing a binding of the same name.
    public void Bind(string name, BehaviorValueKind kind, Func<BehaviorValue> read,
        Action<BehaviorValue> write, bool replicated = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(write);

        BehaviorPropertyBinding binding =
            new BehaviorPropertyBinding(name, kind, read, write, replicated);
        for (int i = 0; i < m_bindings.Count; i++)
        {
            if (string.Equals(m_bindings[i].Name, name, StringComparison.Ordinal))
            {
                m_bindings[i] = binding;
                return;
            }
        }

        m_bindings.Add(binding);
    }

    /// A float tunable, which is most of them.
    public void Bind(string name, Func<float> read, Action<float> write, bool replicated = false) =>
        Bind(name, BehaviorValueKind.Float, () => BehaviorValue.FromFloat(read()),
            value => write(value.AsFloat()), replicated);

    public void Bind(string name, Func<bool> read, Action<bool> write, bool replicated = false) =>
        Bind(name, BehaviorValueKind.Bool, () => BehaviorValue.FromBool(read()),
            value => write(value.AsBool()), replicated);

    public void Bind(string name, Func<int> read, Action<int> write, bool replicated = false) =>
        Bind(name, BehaviorValueKind.Int, () => BehaviorValue.FromInt(read()),
            value => write((int)value.AsInt()), replicated);

    public void Bind(string name, Func<string> read, Action<string> write,
        bool replicated = false) =>
        Bind(name, BehaviorValueKind.Text, () => BehaviorValue.FromText(read()),
            value => write(value.AsText()), replicated);

    public BehaviorPropertyBinding? Find(string name)
    {
        foreach (BehaviorPropertyBinding binding in m_bindings)
        {
            if (string.Equals(binding.Name, name, StringComparison.Ordinal))
            {
                return binding;
            }
        }

        return null;
    }

    public BehaviorPropertyBinding? FindByHash(ulong hash)
    {
        foreach (BehaviorPropertyBinding binding in m_bindings)
        {
            if (binding.Hash == hash)
            {
                return binding;
            }
        }

        return null;
    }

    public bool TryRead(string name, out BehaviorValue value)
    {
        BehaviorPropertyBinding? binding = Find(name);
        value = (binding != null) ? binding.Read() : BehaviorValue.None;
        return binding != null;
    }

    public bool TryWrite(string name, BehaviorValue value)
    {
        BehaviorPropertyBinding? binding = Find(name);
        binding?.Write(value);
        return binding != null;
    }

    public void Clear() => m_bindings.Clear();
}

/// How a property's name becomes the hash an override and a replicated entry are keyed by.
public static class BehaviorPropertyNames
{
    /// `Hashing.HashText`, which is what the Beef's `ScriptPropertyNames.HashOf` was. Kept rather
    /// than rolled again here because the hash is ON THE WIRE and in saved scenes: a different
    /// function would orphan every authored override and misroute every replicated value.
    public static ulong HashOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Hashing.HashText(name);
    }
}
