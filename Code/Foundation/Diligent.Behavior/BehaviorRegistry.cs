using System;
using System.Collections.Generic;

namespace Diligent.Behavior;

/// Every behaviour class a host can make, by the name an asset calls it ("Holdout.Turret").
///
/// WHY A REGISTRY AND NOT `Activator.CreateInstance`. The player is NativeAOT: a type the trimmer
/// kept only because a string named it does not exist, and asking for one by name either fails or
/// answers with whatever survived. So a game SAYS what it offers, in one generated or hand written
/// call, and the engine makes an object by invoking a factory it was handed. That is the same
/// reasoning that made the type catalog opt-in rather than reflected, and the same shape as
/// `PluginRegistry`'s compiled-in parts.
///
/// WHERE EACH HOST GETS ITS ENTRIES. The player links the game's assembly and calls its
/// registration at startup. The editor, on CoreCLR, loads the game's assembly into a collectible
/// context and calls the same registration; `Forget` takes that set back out again when the context
/// goes, so a rebuild does not leave the old classes constructible. NOTHING HERE LOADS AN ASSEMBLY:
/// that call is `[RequiresUnreferencedCode]` and throws under NativeAOT, so it cannot live in an
/// assembly the player links, which this one is.
public sealed class BehaviorRegistry
{
    private readonly Dictionary<string, Entry> m_classes =
        new Dictionary<string, Entry>(StringComparer.Ordinal);

    private readonly List<string> m_names = [];

    private ulong m_nextSource = 1;

    /// The process's registry, which a host and its game share. A test makes its own instead.
    public static BehaviorRegistry Shared { get; } = new BehaviorRegistry();

    /// The name a class is registered and referred to by: its full type name, a nested class's
    /// outer and inner names joined by a dot ("Holdout.Turret", "Holdout.Base.Gate"). The full
    /// name, because two classes may share a short one in different namespaces.
    public static string NameOf(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return (type.FullName ?? type.Name).Replace('+', '.');
    }

    /// The class names on offer, in the order they were registered.
    public IReadOnlyList<string> Names => m_names;

    public int Count => m_names.Count;

    /// Moves each time what is registered changes (a class added, replaced or taken out), so what
    /// was learned from the registry (a class's description) can tell it is stale.
    public ulong Generation { get; private set; }

    /// A token for one set of registrations, so `Forget` can take exactly that set out again.
    public ulong BeginSource() => m_nextSource++;

    /// Offers `name`, made by `create`. A second registration of the same name replaces the first,
    /// which is what a rebuilt game assembly does.
    public void Register(string name, Func<Behavior> create, ulong source = 0)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(create);

        if (!m_classes.ContainsKey(name))
        {
            m_names.Add(name);
        }

        m_classes[name] = new Entry(create, source);
        Generation++;
    }

    /// The usual shape: `Register&lt;Turret&gt;("Holdout.Turret")`, the generic argument being the
    /// only mention of the type, so the trimmer keeps it because the code names it.
    public void Register<T>(string name, ulong source = 0)
        where T : Behavior, new() => Register(name, static () => new T(), source);

    /// Takes every class registered under `source` back out: the editor unloading a game's
    /// assembly. A source of nought is the host's own and is never forgotten this way.
    public int Forget(ulong source)
    {
        if (source == 0)
        {
            return 0;
        }

        int forgotten = 0;
        for (int i = m_names.Count - 1; i >= 0; i--)
        {
            string name = m_names[i];
            if (m_classes.TryGetValue(name, out Entry entry) && (entry.Source == source))
            {
                _ = m_classes.Remove(name);
                m_names.RemoveAt(i);
                forgotten++;
            }
        }

        if (forgotten != 0)
        {
            Generation++;
        }

        return forgotten;
    }

    public bool Knows(string name) => m_classes.ContainsKey(name);

    /// A fresh object of the class `name`, or null when no such class is registered. The caller
    /// decides whether the kind it got is the kind its slot takes (BehaviorKinds.Of).
    public Behavior? Create(string name)
    {
        if (!m_classes.TryGetValue(name, out Entry entry))
        {
            return null;
        }

        return entry.Create();
    }

    /// The kind the class `name` is, by making one and asking it: None for a name nobody
    /// registered. An editor listing the classes a slot may take uses this, which is why it is
    /// here and not inferred from an asset.
    public BehaviorKind KindOf(string name) => BehaviorKinds.Of(Create(name));

    public void Clear()
    {
        m_classes.Clear();
        m_names.Clear();
        Generation++;
    }

    private readonly struct Entry
    {
        public Entry(Func<Behavior> create, ulong source)
        {
            Create = create;
            Source = source;
        }

        public Func<Behavior> Create { get; }

        public ulong Source { get; }
    }
}
