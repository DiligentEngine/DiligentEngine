using System;
using System.Collections.Generic;
using Diligent.Core.Reflection;

namespace Diligent.Resource;

/// What a host offers the factories that need more than themselves (a graphics device, a shader
/// system), asked for by type: a factory's description names the service it needs, and the host
/// answers for that type or does not. No enum of capabilities: the factory that needs a service
/// names it.
public interface IResourceServices
{
    /// The service instance for a type, or null when this host has none.
    object? Service(Type type);
}

/// A host with nothing to offer (headless tools): every gated factory is skipped.
public sealed class NoResourceServices : IResourceServices
{
    public object? Service(Type type) => null;
}

/// A host's services, by type: Add(typeof(T), instance) for each service it has, answered to any
/// factory that asks for T. The one implementation every host needs.
public sealed class ResourceServiceTable : IResourceServices
{
    private readonly List<(Type Type, object Instance)> m_services = [];

    /// A null instance is not offered.
    public void Add(Type type, object? instance)
    {
        if (instance is not null)
        {
            m_services.Add((type, instance));
        }
    }

    public object? Service(Type type)
    {
        foreach ((Type Type, object Instance) entry in m_services)
        {
            if (entry.Type == type)
            {
                return entry.Instance;
            }
        }

        return null;
    }
}

/// What a factory IS before one exists: readable without constructing anything (the scene format
/// reference joins on Product and Cooked). Service names the type the factory needs beyond itself
/// (null for most); Create returns null when the host lacks that service.
public sealed class ResourceFactoryDesc
{
    /// Beef made this a STRUCT with a function pointer, and the set kept raw pointers into the
    /// declaring module's static array so it could tell two descriptions apart. A C# class is
    /// already an identity the set can hold, so this is a class and Skipped holds the
    /// descriptions themselves.
    public ResourceFactoryDesc([NeedsAccessors] Type product, [NeedsAccessors] Type cooked,
        Type? service,
        Func<IResourceServices, IResourceFactory?> create, bool authoredRecord = false)
    {
        Product = product;
        Cooked = cooked;
        Service = service;
        Create = create;
        AuthoredRecord = authoredRecord;
    }

    /// The runtime type the factory builds, as the manager keys it.
    public Type Product { get; }

    /// The serialised cooked form it reads (IResourceFactory.CookedType).
    public Type Cooked { get; }

    /// The further cooked forms the factory reads beside Cooked (a render texture's record beside
    /// a texture's): each is another asset type the product is made from. Empty for most.
    public IReadOnlyList<Type> AlsoCooked { get; init; } = [];

    /// The service it needs, or null.
    public Type? Service { get; }

    /// Makes the factory; null when the service it needs is absent.
    public Func<IResourceServices, IResourceFactory?> Create { get; }

    /// Whether Cooked is an authored record nothing cooks (a prefab's document), the factory
    /// reading it as stored (IResourceFactory.ReadsAuthoredRecord): its records are the assets a
    /// reference to the product names, where a cooked form's are the assets that build it.
    public bool AuthoredRecord { get; }

    /// A description for a factory constructed with nothing.
    public static ResourceFactoryDesc ByDefault<TProduct, TCooked, TFactory>()
        where TFactory : IResourceFactory, new() =>
        new ResourceFactoryDesc(typeof(TProduct), typeof(TCooked), null,
            _ => new TFactory());

    /// Cooked, then every AlsoCooked form.
    public void ForEachCooked(Action<Type> visit)
    {
        ArgumentNullException.ThrowIfNull(visit);

        visit(Cooked);
        foreach (Type type in AlsoCooked)
        {
            visit(type);
        }
    }
}

/// One resource library's declaration: an id, its type registration (idempotent; null when the
/// library has none) and its factory descriptions. Each Foundation *.Resource library exposes one
/// as its registrar's Module.
public sealed class ResourceModule
{
    private readonly Action? m_registerTypes;
    private readonly ResourceFactoryDesc[] m_factories;

    public ResourceModule(string id, Action? registerTypes, ResourceFactoryDesc[]? factories)
    {
        Id = id;
        m_registerTypes = registerTypes;
        m_factories = factories ?? [];
    }

    public string Id { get; }

    public IReadOnlyList<ResourceFactoryDesc> Factories => m_factories;

    public void RegisterTypes() => m_registerTypes?.Invoke();
}

/// The factories a composition created, held here. Create is idempotent by product type: a second
/// call with richer services fills what the first skipped and creates nothing twice.
///
/// Beef DELETED the factories it had made (Clear, Remove, its destructor), because it owned them.
/// A factory may own something a host tears down in order (a device's objects), so this is
/// IDisposable and disposes the ones that are.
public sealed class ResourceFactorySet : IDisposable
{
    private readonly List<ResourceFactoryDesc> m_skipped = [];
    private readonly List<IResourceFactory> m_factories = [];

    public int Count => m_factories.Count;

    public IReadOnlyList<IResourceFactory> Factories => m_factories;

    /// The descriptions the Create calls so far could not honour; each one's Service says why.
    public IReadOnlyList<ResourceFactoryDesc> Skipped => m_skipped;

    /// Creates every description of the modules whose product is not yet in the set and whose
    /// service (if any) the services answer; the rest are recorded under Skipped.
    public void Create(IReadOnlyList<ResourceModule> modules, IResourceServices services)
    {
        ArgumentNullException.ThrowIfNull(modules);
        ArgumentNullException.ThrowIfNull(services);

        foreach (ResourceModule module in modules)
        {
            foreach (ResourceFactoryDesc desc in module.Factories)
            {
                if (desc.Product is null || Has(desc.Product))
                {
                    Forget(desc);
                    continue;
                }

                IResourceFactory? factory = desc.Create?.Invoke(services);
                if (factory is null)
                {
                    Remember(desc);
                    continue;
                }

                Forget(desc);
                m_factories.Add(factory);
            }
        }
    }

    /// Registers every created factory into a manager, which borrows them as AddFactory does.
    public void Register(ResourceManager manager)
    {
        ArgumentNullException.ThrowIfNull(manager);

        foreach (IResourceFactory factory in m_factories)
        {
            manager.AddFactory(factory);
        }
    }

    /// Takes every created factory back out of a manager, for a manager that outlives the set.
    public void Unregister(ResourceManager manager)
    {
        ArgumentNullException.ThrowIfNull(manager);

        foreach (IResourceFactory factory in m_factories)
        {
            manager.RemoveFactory(factory);
        }
    }

    /// Releases the factories a module describes and forgets the ones it skipped, the inverse of
    /// Create for one module: its plugin is going, and the set keeps nothing of it. A manager they
    /// were registered into takes them out first (ResourceManager.RemoveFactory).
    public void Remove(ResourceModule module)
    {
        ArgumentNullException.ThrowIfNull(module);

        foreach (ResourceFactoryDesc desc in module.Factories)
        {
            Forget(desc);

            if (desc.Product is null)
            {
                continue;
            }

            ulong productTypeId = ResourceManager.ProductTypeIdOf(desc.Product);
            for (int i = 0; i < m_factories.Count; i++)
            {
                if (m_factories[i].ProductTypeId == productTypeId)
                {
                    (m_factories[i] as IDisposable)?.Dispose();
                    m_factories.RemoveAt(i);
                    break;
                }
            }
        }
    }

    public bool Has(Type product) => Has(ResourceManager.ProductTypeIdOf(product));

    public bool Has(ulong productTypeId)
    {
        foreach (IResourceFactory factory in m_factories)
        {
            if (factory.ProductTypeId == productTypeId)
            {
                return true;
            }
        }

        return false;
    }

    /// Releases every factory: a host does this while the device its factories used is alive.
    public void Clear()
    {
        foreach (IResourceFactory factory in m_factories)
        {
            (factory as IDisposable)?.Dispose();
        }

        m_factories.Clear();
        m_skipped.Clear();
    }

    public void Dispose() => Clear();

    private void Remember(ResourceFactoryDesc desc)
    {
        if (!m_skipped.Contains(desc))
        {
            m_skipped.Add(desc);
        }
    }

    private void Forget(ResourceFactoryDesc desc) => m_skipped.Remove(desc);
}
