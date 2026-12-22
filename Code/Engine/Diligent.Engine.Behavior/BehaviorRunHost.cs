using System;
using System.Collections.Generic;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Core.Logging;
using Diligent.Run;
using Diligent.Runtime;

namespace Diligent.Engine.Behavior;

/// A run's behaviours: the classes it makes objects of, and the services those objects find (the
/// host's own, then its run's, then the application's).
///
/// Plain class, no runtime dependencies, so a headless test drives it directly.
///
/// THE BEEF'S HOST OWNED A SCRIPT RUNTIME, and its native half was the second of two ways to make
/// an object. There is one way here, so what is left is the registry lookup, the service chain and
/// the per run random numbers. The teardown that mattered, "every play starts from a fresh
/// runtime", still matters: a host forgets its objects and reseeds its numbers, so a second play in
/// the same tab does not continue the first one's sequence.
public sealed class BehaviorRunHost : IBehaviorServices
{
    /// BORROWED: the services the owner installed on this host, by exact type, which its
    /// behaviours find first.
    private readonly List<KeyValuePair<Type, object>> m_services = [];

    /// Where its classes come from. The process's registry by default, which is what a host and
    /// its game share; a test hands over its own.
    private BehaviorRegistry m_classes = BehaviorRegistry.Shared;

    /// What each of its classes is: kind and properties, described from the class itself.
    private BehaviorClassCatalog m_catalog = BehaviorClassCatalog.Shared;

    /// Why the last class failed to be made, or the last object faulted; taken and forgotten.
    private string m_lastError = string.Empty;

    private Diligent.Core.Random m_random = new Diligent.Core.Random();

    /// BORROWED: the run this host belongs to, whose services its behaviours find after the
    /// host's own; null outside every run (the subsystem's default host).
    public IRun? OwningRun { get; set; }

    /// BORROWED: the application's subsystems, whose services its behaviours find last; set by the
    /// BehaviorSubsystem that wires the host, and cleared as it shuts down.
    public SubsystemManager? Subsystems { get; set; }

    /// This run's random numbers, seedable by the owner: a fresh sequence per play. The Beef
    /// wrapped these in a `RandomFacade` so a script could reach them under a short name; the
    /// generator is reached directly here.
    ///
    /// BY REFERENCE, because the generator is a struct: handed back by value, every caller would
    /// advance a copy and read the same number for ever.
    public ref Diligent.Core.Random Random => ref m_random;

    /// Restarts this host's sequence from `seed`, which a replay or a test pins.
    public void SeedRandom(ulong seed) => m_random = new Diligent.Core.Random(seed);

    /// A run behaviour running on this host pins it: no teardown while it lives. Set by the
    /// application run that launched it.
    public bool HasRunBehaviorHold { get; set; }

    /// Asks the host's owner whether the host can go now (nothing pins it), and tears it down when
    /// so. Installed by the BehaviorSubsystem; null for a host nobody watches.
    public Action<BehaviorRunHost>? TeardownCheck { get; set; }

    public BehaviorRegistry Classes => m_classes;

    /// The registry this host makes its classes from. A test, and the editor loading a game's
    /// assembly into a context of its own, points the host at theirs.
    public void SetClasses(BehaviorRegistry classes)
    {
        ArgumentNullException.ThrowIfNull(classes);
        m_classes = classes;
        m_catalog = new BehaviorClassCatalog(classes);
    }

    /// The class registered as `name`, described; null when this host's registry has none. The
    /// same description until the registry changes, so one bound before a rebuild is told apart
    /// by reference.
    public BehaviorClass? FindClass(string name) => m_catalog.Find(name);

    /// Installs a service on this host, reached by a behaviour as the service of its type before
    /// its run's and the application's. BORROWED.
    public void SetService<T>(T service)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(service);

        for (int i = 0; i < m_services.Count; i++)
        {
            if (m_services[i].Key == typeof(T))
            {
                m_services[i] = new KeyValuePair<Type, object>(typeof(T), service);
                return;
            }
        }

        m_services.Add(new KeyValuePair<Type, object>(typeof(T), service));
    }

    /// The service of exactly `type` this host's behaviours reach: the host's own (SetService),
    /// then its run's (OwningRun), then the application's (Subsystems); null when none has one.
    /// Asked as each call is made, so a run's service that goes with the run is not found after it.
    public object? FindService(Type type)
    {
        foreach (KeyValuePair<Type, object> entry in m_services)
        {
            if (entry.Key == type)
            {
                return entry.Value;
            }
        }

        object? found = OwningRun?.FindService(type);
        return found ?? Subsystems?.FindService(type);
    }

    /// Why the last instantiation failed, then forgets it.
    public string TakeLastError()
    {
        string error = m_lastError;
        m_lastError = string.Empty;
        return error;
    }

    /// An object of `behaviorClass` for a slot that takes `kind` (a scene's Level slot a
    /// SceneBehavior, an entity's an EntityBehavior, the run's a RunBehavior). Null on failure,
    /// logged, and for a class of another kind.
    ///
    /// THE OBJECT'S OWN BASE DECIDES THE KIND, not the asset's record: a class whose base changed
    /// since the asset was cooked is refused rather than put where it no longer belongs.
    public Diligent.Behavior.Behavior? Instantiate(BehaviorClass behaviorClass, BehaviorKind kind)
    {
        ArgumentNullException.ThrowIfNull(behaviorClass);

        Diligent.Behavior.Behavior? made = m_classes.Create(behaviorClass.ClassName);
        if (made == null)
        {
            m_lastError =
                $"no behavior class '{behaviorClass.ClassName}' is registered in this build";
            GlobalLogger.Log(LogLevel.Error, $"Behavior: {m_lastError}");
            return null;
        }

        BehaviorKind actual = BehaviorKinds.Of(made);
        if (actual != kind)
        {
            m_lastError = (actual == BehaviorKind.None)
                ? $"'{behaviorClass.ClassName}' derives from no behavior base"
                : $"'{behaviorClass.ClassName}' derives from {BehaviorKinds.TypeName(actual)}";
            GlobalLogger.Log(LogLevel.Error,
                $"Behavior: {m_lastError}: it is set where a class deriving from {BehaviorKinds.TypeName(kind)} goes");
            return null;
        }

        return made;
    }

    /// Runs the owner's teardown check: what an application run calls when its run behaviour ends.
    public void CheckTeardown() => TeardownCheck?.Invoke(this);

    /// The run's end. The next run starts from the default seed, as a fresh run does: a second
    /// play in the same tab must not continue the first one's sequence.
    public void Teardown()
    {
        m_random = new Diligent.Core.Random();
        HasRunBehaviorHold = false;
        m_lastError = string.Empty;
    }
}
