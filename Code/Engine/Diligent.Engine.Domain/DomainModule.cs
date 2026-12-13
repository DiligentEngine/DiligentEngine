using System;
using System.Collections.Generic;
using Diligent.Core.Reflection;
using Diligent.Resource;
using Diligent.Scenes;

namespace Diligent.Engine.Domain;

/// One engine domain's declaration, with every facet it contributes: its scene content (the
/// managers and settings bearing systems a scene gets), the resource libraries it brings (their
/// types and factory descriptions), and the reflect catalogs that describe its types. Declared
/// once, in the domain's own library, as that library's own Domain.Module; the composition root
/// lists the domains and answers for a facet, and never collects anything itself.
///
/// THE REFLECTION FACET IS A PORT DIVERGENCE, and the Beef's reason for not having one does not
/// survive the move. There reflection was the RUNTIME's: a type carried [Reflect], the compiler
/// put it in a process wide table, and anything could ask. Here a catalog is GENERATED per
/// project and someone has to call its RegisterAll, because the player is NativeAOT and a
/// trimmer answers Assembly.GetTypes with the survivors rather than with what was written (see
/// ReflectCatalogGenerator). So "who composes the catalogs" is a real question in C# where it
/// was no question at all in Beef, and the answer is the same as for every other facet: the
/// domain declares its own, and the root composes them.
///
/// WHY HERE AND NOT IN EACH HOST. A host would have to name every module's catalog, and a
/// PLUGIN's catalogs it cannot name at all, since a plugin arrives after the host was built. A
/// plugin declares a domain already; declaring its catalog on that domain means its types are
/// described from the moment it loads and in every host, which is what the MCP reflection tools
/// and the inspector both want.
public sealed class DomainModule
{
    private readonly SceneModule? m_scene;
    private readonly ResourceModule[] m_resources;
    private readonly Action<TypeCatalog>? m_registerReflection;

    /// A domain with scene content.
    ///
    /// The Beef kept the scene facet as a BY VALUE struct and handed out a pointer into itself,
    /// which was safe only because a domain module lives for the process. A C# SceneModule is a
    /// reference, so the facet is simply the module or null.
    ///
    /// `registerReflection` adds this domain's reflected types to a catalog, which is one or
    /// more generated RegisterAll calls: its own project's and those of the libraries it owns
    /// that have no domain of their own. Null for a domain with no reflected types.
    public DomainModule(string id, Action<Scene>? installScene,
        ResourceModule[]? resources = null, Action<TypeCatalog>? registerReflection = null)
    {
        Id = id;
        m_scene = (installScene != null) ? new SceneModule(id, installScene, null) : null;
        m_resources = resources ?? [];
        m_registerReflection = registerReflection;
    }

    public string Id { get; }

    public bool HasScene => m_scene != null;

    /// The scene facet, for the root's SceneComposition; null for a domain with no scene content.
    public SceneModule? Scene => m_scene;

    public IReadOnlyList<ResourceModule> Resources => m_resources;

    /// True for a domain that describes types, which is what the root's count is taken over.
    public bool HasReflection => m_registerReflection != null;

    /// Adds this domain's reflected types to the catalog. Idempotent, a catalog keeping the
    /// description it holds for a name it has, so a host that composes twice changes nothing.
    public void RegisterReflection(TypeCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        m_registerReflection?.Invoke(catalog);
    }
}
