using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Resource;

namespace Diligent.Behavior;

/// One tunable a behaviour exposes: the name an authored override and a replicated value name it
/// by, what kind it holds, whether it travels with a networked entity, and how to read and write
/// it.
public sealed class BehaviorPropertyBinding
{
    private readonly Func<BehaviorValue>? m_read;
    private readonly Action<BehaviorValue>? m_write;

    /// The behaviour whose field this is; null for one declared in code.
    private readonly Behavior? m_owner;

    /// BORROWED: what the field's asset is bound through, once it has been.
    private ResourceManager? m_resources;

    /// Keeps the asset loaded while the behaviour lives.
    private ResourceHold? m_hold;

    public BehaviorPropertyBinding(string name, BehaviorValueKind kind,
        Func<BehaviorValue> read, Action<BehaviorValue> write, bool replicated)
    {
        Name = name;
        Hash = BehaviorPropertyNames.HashOf(name);
        Kind = kind;
        m_read = read;
        m_write = write;
        Replicated = replicated;
    }

    internal BehaviorPropertyBinding(BehaviorField field, Behavior owner)
    {
        Name = field.Name;
        Hash = field.Hash;
        Kind = field.Kind;
        Replicated = field.Replicated;
        Field = field;
        m_owner = owner;
    }

    public string Name { get; }

    public BehaviorValueKind Kind { get; }

    /// Travels with a networked entity: the host writes the live value and a peer writes it back
    /// in (BehaviorReplication).
    public bool Replicated { get; }

    /// The [BehaviorProperty] field it is; null for one declared in code.
    public BehaviorField? Field { get; }

    /// The name's hash, which an override is keyed by so a rename is detectable rather than
    /// silently orphaning the value.
    public ulong Hash { get; }

    public BehaviorValue Read() => (Field != null) ? Field.Read(m_owner!) : m_read!();

    public void Write(BehaviorValue value)
    {
        if (Field == null)
        {
            m_write!(value);
            return;
        }

        Field.Write(m_owner!, value);
        BindAsset(m_resources);
    }

    /// Binds the asset a Ref&lt;T&gt; field refers to through `resources`, now and whenever another
    /// is written; nothing for any other property.
    internal void BindAsset(ResourceManager? resources)
    {
        m_resources = resources;
        if ((Field == null) || (resources == null) || (Kind != BehaviorValueKind.Asset))
        {
            return;
        }

        ResourceHold.Replace(ref m_hold, Field.Bind(m_owner!, resources));
    }
}

/// The tunables one behaviour exposes: its [BehaviorProperty] fields, a base class's first, then
/// what it declares in code, in that order.
///
/// NEITHER IS REFLECTED, for the same reason the messages are not: the player cannot read a field
/// by name. The fields' accessors are generated, and one declared in code hands over a getter and
/// a setter, so the inspector, the authored overrides and the replication have the same list
/// without any of them reflecting.
public sealed class BehaviorProperties
{
    private readonly List<BehaviorPropertyBinding> m_bindings = [];

    public BehaviorProperties()
    {
    }

    /// The fields `owner`'s class marks.
    internal BehaviorProperties(Behavior owner)
    {
        List<BehaviorField> fields = [];
        BehaviorFields.Collect(owner.GetType(), fields);
        foreach (BehaviorField field in fields)
        {
            Set(new BehaviorPropertyBinding(field, owner));
        }
    }

    public IReadOnlyList<BehaviorPropertyBinding> Bindings => m_bindings;

    public int Count => m_bindings.Count;

    /// Exposes `name`, replacing a binding of the same name.
    public void Bind(string name, BehaviorValueKind kind, Func<BehaviorValue> read,
        Action<BehaviorValue> write, bool replicated = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(write);

        Set(new BehaviorPropertyBinding(name, kind, read, write, replicated));
    }

    /// Binds the assets its Ref&lt;T&gt; fields refer to, as a component's are: after the author's
    /// values are in, and before the behaviour starts.
    internal void BindAssets(ResourceManager? resources)
    {
        foreach (BehaviorPropertyBinding binding in m_bindings)
        {
            binding.BindAsset(resources);
        }
    }

    private void Set(BehaviorPropertyBinding binding)
    {
        for (int i = 0; i < m_bindings.Count; i++)
        {
            if (string.Equals(m_bindings[i].Name, binding.Name, StringComparison.Ordinal))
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
