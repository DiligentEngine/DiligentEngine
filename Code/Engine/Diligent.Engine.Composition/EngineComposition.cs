using System;
using System.Collections.Generic;
using Diligent.Core.Reflection;
using Diligent.Engine.Animation;
using Diligent.Engine.Audio;
using Diligent.Engine.Behavior;
using Diligent.Engine.Domain;
using Diligent.Engine.GUI;
using Diligent.Engine.Input;
using Diligent.Engine.Net;
using Diligent.Engine.Physics;
using Diligent.Engine.Render;
using Diligent.Engine.Sequencing;
using Diligent.Engine.Spline;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;

namespace Diligent.Engine.Composition;

/// THE engine composition root: the one list of domains in the tree, and every facet answered from
/// it. A domain is declared once, in its own library, with every facet it contributes
/// (DomainModule); the root never collects anything, it lists the domains and answers for a facet,
/// and a consumer asks for the facets it needs and only those:
///
/// - the scene content, EngineSceneComposition (the SceneComposition and AddAllSceneManagers);
/// - the resource modules, deduplicated, their factory descriptions, the type registration and the
///   factories a host's services allow (CreateFactories);
/// - the reflect catalogs, which describe the engine's authored types to the MCP reflection tools
///   and to anything else that asks what a type is made of (RegisterReflectionCatalogs).
///
/// THE RUNTIME SCRIPT SURFACE was the third facet and it is gone with the scripting: the Beef
/// generated `EngineScriptSurface` here, the comptime closure of this root, and a host that ran
/// game scripts populated from it. A native behaviour reaches the engine by calling it.
///
/// Where a facet needs something a domain cannot know (a graphics device), the domain's description
/// names the need and the consumer supplies it through IResourceServices.
///
/// Plugins add domains of their own (AddPluginDomain), after the engine's, so factory creation and
/// the resource facets include a plugin's.
public static class EngineComposition
{
    /// The prefabs module: Foundation's spawn system and the scene document types, which no engine
    /// library owns, so the root declares it.
    private static DomainModule? s_prefabs;

    /// The engine's domains, then the plugins'.
    private static List<DomainModule>? s_modules;

    /// The engine's own count, at the front of s_modules.
    private static int s_engineCount;

    /// The plugin domains, BORROWED (their plugins' own), and the tokens that remove them.
    private static List<DomainModule>? s_pluginModules;
    private static List<ulong>? s_pluginTokens;
    private static ulong s_nextToken = 1;

    /// What each plugin domain's catalog ADDED to the process wide one, by full name, so removing
    /// the domain removes exactly those descriptions and nothing a module or another plugin
    /// contributed. Parallel to s_pluginTokens.
    private static List<List<string>>? s_pluginReflected;

    /// Every domain: the engine's in scene construction order, then the ones plugins added. Built
    /// on first use.
    public static List<DomainModule> Modules
    {
        get
        {
            if (s_modules == null)
            {
                s_prefabs = new DomainModule("prefabs",
                    PrefabSpawnScene.AddPrefabSpawnSceneManagers, [SceneResources.Module],
                    RegisterPrefabReflection);
                s_modules =
                [
                    s_prefabs,
                    BehaviorDomain.Module,
                    RenderDomain.Module,
                    AnimationDomain.Module,
                    PhysicsDomain.Module,
                    AudioDomain.Module,
                    NetDomain.Module,
                    SplineDomain.Module,
                    SequenceDomain.Module,
                    InputDomain.Module,

                    // The engine's GUI on Diligent.GUI.
                    GuiDomain.Module,
                ];
                s_engineCount = s_modules.Count;
            }

            return s_modules;
        }
    }

    /// Adds a plugin's domain after the engine's, and registers its resource modules' types at
    /// once (which factories then include), since a host may have done its startup registration
    /// before the plugin loaded. A plugin's scene managers do not come this way (they reach live
    /// scenes through SceneModuleContributions), so a module with scene content is refused: 0.
    /// Otherwise the token RemovePluginDomain takes. `module` is BORROWED and outlives its removal.
    /// Call with nothing else reading the composition (a host enables its plugins before it runs
    /// anything).
    public static ulong AddPluginDomain(DomainModule? module)
    {
        if ((module == null) || module.HasScene)
        {
            return 0;
        }

        s_pluginModules ??= [];
        s_pluginTokens ??= [];
        ulong token = s_nextToken++;
        s_pluginModules.Add(module);
        s_pluginTokens.Add(token);
        Rebuild();
        foreach (ResourceModule resources in module.Resources)
        {
            resources.RegisterTypes();
        }

        // And its types are described from here on, for the same reason its resource types are
        // registered here: the host composed the catalogs before this plugin existed. The
        // PROCESS WIDE catalog, which is the one a host's tools read. What it adds is noted so
        // that removing the domain can take exactly that back out.
        s_pluginReflected ??= [];
        s_pluginReflected.Add(AddReflectionAndNote(module, GlobalTypeCatalog.Current));

        return token;
    }

    /// Registers a plugin domain's catalogs and returns the full names that were NEW.
    ///
    /// The delta is read off the catalog rather than asked of the registrar, because a generated
    /// RegisterAll does not report what it added and should not have to: it adds, and a name the
    /// catalog already holds keeps the description it holds. A type another module had already
    /// described is therefore NOT in this list, which is what makes removal safe.
    private static List<string> AddReflectionAndNote(DomainModule module, TypeCatalog catalog)
    {
        int before = catalog.Count;
        module.RegisterReflection(catalog);

        List<string> added = [];
        for (int i = before; i < catalog.Count; i++)
        {
            added.Add(catalog.Types[i].FullName);
        }

        return added;
    }

    /// Takes a plugin's domain back out. An unknown token does nothing.
    public static void RemovePluginDomain(ulong token)
    {
        if (s_pluginTokens == null)
        {
            return;
        }

        int index = s_pluginTokens.IndexOf(token);
        if (index < 0)
        {
            return;
        }

        s_pluginTokens.RemoveAt(index);
        s_pluginModules!.RemoveAt(index);
        Rebuild();

        // Its descriptions go with it: a tool answering type_info about a disabled plugin's types
        // would be describing a surface the host no longer has.
        if ((s_pluginReflected != null) && (index < s_pluginReflected.Count))
        {
            foreach (string fullName in s_pluginReflected[index])
            {
                _ = GlobalTypeCatalog.Current.Remove(fullName);
            }

            s_pluginReflected.RemoveAt(index);
        }
    }

    /// Every domain's reflect catalogs, into the catalog given or the process wide one.
    ///
    /// WHAT A HOST CALLS, and until something does, type_list and type_info answer EMPTY: the
    /// catalogs are generated per project and opt in, so a process that registers none has
    /// nothing to describe. The MCP tool surface (EngineTools.Register) calls this, which covers
    /// the editor and the headless host both.
    ///
    /// Idempotent, and live: a catalog keeps the description it holds for a name it has, and a
    /// plugin domain added later registers its own as it joins (AddPluginDomain), so the order a
    /// host does things in does not matter.
    public static void RegisterReflectionCatalogs(TypeCatalog? catalog = null)
    {
        TypeCatalog target = catalog ?? GlobalTypeCatalog.Current;
        foreach (DomainModule domain in Modules)
        {
            domain.RegisterReflection(target);
        }
    }

    /// The prefabs domain's catalogs: the scene types no engine library owns (Diligent.Scenes'
    /// EntityRef, which an inspector renders a picker for, and Scenes.Resource's SceneRef).
    private static void RegisterPrefabReflection(TypeCatalog catalog)
    {
        SceneReflection.RegisterAll(catalog);
        SceneResourceReflection.RegisterAll(catalog);
    }

    /// Every domain's resource modules, each id once, in domain order.
    public static void ResourceModules(List<ResourceModule> outModules)
    {
        ArgumentNullException.ThrowIfNull(outModules);

        foreach (DomainModule domain in Modules)
        {
            foreach (ResourceModule module in domain.Resources)
            {
                if (!outModules.Contains(module))
                {
                    outModules.Add(module);
                }
            }
        }
    }

    /// Every factory description of every resource module, flattened: readable without
    /// constructing anything.
    ///
    /// The Beef handed back POINTERS into the modules, which live for the process. A description is
    /// a struct here too, so the list carries copies; a caller that wants to know which module a
    /// description came from asks the module, as the Beef's pointer only let it compare addresses.
    public static void FactoryDescriptions(List<ResourceFactoryDesc> outDescriptions)
    {
        ArgumentNullException.ThrowIfNull(outDescriptions);

        List<ResourceModule> modules = [];
        ResourceModules(modules);
        foreach (ResourceModule module in modules)
        {
            foreach (ResourceFactoryDesc desc in module.Factories)
            {
                outDescriptions.Add(desc);
            }
        }
    }

    /// Registers every resource module's types into the global serializable registry.
    public static void RegisterResourceTypes()
    {
        List<ResourceModule> modules = [];
        ResourceModules(modules);
        foreach (ResourceModule module in modules)
        {
            module.RegisterTypes();
        }
    }

    /// Creates into `set` every factory the services allow; the rest are the set's Skipped.
    public static void CreateFactories(ResourceFactorySet set, IResourceServices services)
    {
        ArgumentNullException.ThrowIfNull(set);

        List<ResourceModule> modules = [];
        ResourceModules(modules);
        set.Create(modules, services);
    }

    /// The list again: the engine's domains, then the plugins' in the order they were added.
    private static void Rebuild()
    {
        List<DomainModule> modules = Modules;
        if (modules.Count > s_engineCount)
        {
            modules.RemoveRange(s_engineCount, modules.Count - s_engineCount);
        }

        if (s_pluginModules != null)
        {
            modules.AddRange(s_pluginModules);
        }
    }
}
