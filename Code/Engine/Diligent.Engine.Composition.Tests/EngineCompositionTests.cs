using System.Collections.Generic;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Engine.Domain;
using Diligent.Resource;
using Xunit;

namespace Diligent.Engine.Composition.Tests;

/// The composition root's tripwires: one list of domains answering every facet. A domain, a
/// resource module or a factory added or lost changes a count here DELIBERATELY.
[Collection("EngineComposition")]
public sealed class EngineCompositionTests
{
    private static int s_pluginTypesRegistered;

    [Fact]
    public void OneListOfDomainsAnswersTheSceneAndResourceFacets()
    {
        // Ten domains: eight with scene content (the GUI's the last), and input and the
        // heightfield with none. Particles, terrain, navigation, physics and audio are plugins',
        // added while they are enabled.
        List<DomainModule> modules = EngineComposition.Modules;
        Assert.True(modules.Count == 10, $"{modules.Count} domains");
        int withScene = 0;
        foreach (DomainModule domain in modules)
        {
            if (domain.HasScene)
            {
                withScene++;
            }
        }

        Assert.Equal(8, withScene);

        // Each domain id once; input is listed though it has no scene content.
        bool sawInput = false;
        for (int i = 0; i < modules.Count; i++)
        {
            for (int j = i + 1; j < modules.Count; j++)
            {
                Assert.True(modules[i].Id != modules[j].Id, $"{modules[i].Id} twice");
            }

            if (modules[i].Id == "input")
            {
                sawInput = true;
                Assert.False(modules[i].HasScene);
            }
        }

        Assert.True(sawInput);

        // Nineteen resource modules, each id once: the GUI's documents and sheets among them, its
        // vector images and fonts, the sequences, the heightfield, and the sequence track kinds of
        // the render and the animation. The particle effect's, the terrain's, the navigation
        // zone's, physics' and audio's (its clips, cues and bus layouts and its sound track) are
        // their plugins'. The Beef had nineteen as well: behavior's stands where the script
        // project assembly's stood.
        List<ResourceModule> resources = [];
        EngineComposition.ResourceModules(resources);
        Assert.True(resources.Count == 19,
            $"{resources.Count} resource modules: {string.Join(", ", resources.ConvertAll(m => m.Id))}");
        for (int i = 0; i < resources.Count; i++)
        {
            for (int j = i + 1; j < resources.Count; j++)
            {
                Assert.True(resources[i].Id != resources[j].Id, $"{resources[i].Id} twice");
            }
        }

        // Twenty three factory descriptions (the Beef's twenty four less the script project
        // assembly's; the collision shape's and the physical material's are physics' plugin's, the
        // clip's, cue's and bus layout's audio's):
        // the scene's prefabs, the quality levels and the sequences among them, the
        // GUI's documents and sheets the last two, each naming its product and cooked form; after
        // the resource facet runs, every cooked form is a registered serializable.
        List<ResourceFactoryDesc> descriptions = [];
        EngineComposition.FactoryDescriptions(descriptions);
        Assert.True(descriptions.Count == 23,
            $"{descriptions.Count} descriptions: {string.Join(", ", descriptions.ConvertAll(d => d.Cooked.Name))}");
        EngineComposition.RegisterResourceTypes();
        foreach (ResourceFactoryDesc desc in descriptions)
        {
            Assert.True((desc.Product != null) && (desc.Cooked != null) && (desc.Create != null));
            string name = desc.Cooked.FullName!;
            Assert.True(GlobalSerializableRegistry.Current.IsRegistered(TypeId.Of(name)),
                $"{name} is not registered");
        }
    }

    /// A plugin's domain joins after the engine's, registers its resource types at once, and
    /// leaves on removal; one with scene content is refused (its managers reach scenes through
    /// SceneModuleContributions instead).
    [Fact]
    public void APluginsDomainJoinsAfterTheEnginesRegistersAtOnceAndLeavesOnRemoval()
    {
        int modules = EngineComposition.Modules.Count;
        List<ResourceModule> resources = [];
        EngineComposition.ResourceModules(resources);
        int resourceCount = resources.Count;
        s_pluginTypesRegistered = 0;

        ResourceModule pluginResources =
            new ResourceModule("plugin_probe", RegisterPluginTypes, null);
        DomainModule domain = new DomainModule("plugin_probe", null, [pluginResources]);
        ulong token = EngineComposition.AddPluginDomain(domain);
        Assert.NotEqual(0u, token);
        Assert.Equal(modules + 1, EngineComposition.Modules.Count);
        Assert.True(ReferenceEquals(EngineComposition.Modules[modules], domain),
            "after the engine's own");
        List<ResourceModule> joined = [];
        EngineComposition.ResourceModules(joined);
        Assert.Equal(resourceCount + 1, joined.Count);
        Assert.True(s_pluginTypesRegistered == 1, "registered at once");

        // A later startup registration reaches it too.
        EngineComposition.RegisterResourceTypes();
        Assert.Equal(2, s_pluginTypesRegistered);

        // A second one, removed first: each token takes its own out.
        DomainModule second = new DomainModule("plugin_second", null);
        ulong secondToken = EngineComposition.AddPluginDomain(second);
        Assert.True((secondToken != 0) && (secondToken != token));
        EngineComposition.RemovePluginDomain(token);
        Assert.Equal(modules + 1, EngineComposition.Modules.Count);
        Assert.Same(second, EngineComposition.Modules[modules]);
        EngineComposition.RemovePluginDomain(secondToken);

        // Twice: nothing.
        EngineComposition.RemovePluginDomain(secondToken);
        Assert.Equal(modules, EngineComposition.Modules.Count);
        List<ResourceModule> left = [];
        EngineComposition.ResourceModules(left);
        Assert.Equal(resourceCount, left.Count);

        DomainModule withScene = new DomainModule("plugin_scene", InstallPluginScene);
        Assert.Equal(0u, EngineComposition.AddPluginDomain(withScene));
        Assert.Equal(modules, EngineComposition.Modules.Count);
    }

    /// THE REFLECT CATALOGS ARE A FACET, and this is the case that would have caught their
    /// absence: nothing in the tree composed them, so a live editor or MCP host answered type_list
    /// with an empty array while every [Reflect] in the engine sat there described by nobody.
    ///
    /// Into a catalog OF ITS OWN rather than the process wide one, which is what the argument is
    /// for: the assertions are then about what the composition registers and not about whatever
    /// else the process has done.
    [Fact]
    public void TheDomainsComposeTheirReflectCatalogs()
    {
        TypeCatalog catalog = new TypeCatalog();
        EngineComposition.RegisterReflectionCatalogs(catalog);

        // Seven of the ten domains describe types; net, spline and the heightfield have none to
        // describe (physics' and audio's types are their plugins').
        int withReflection = 0;
        foreach (DomainModule domain in EngineComposition.Modules)
        {
            if (domain.HasReflection)
            {
                withReflection++;
            }
        }

        Assert.Equal(7, withReflection);

        // One type from each of them, because a facet that composes eight of nine libraries
        // looks exactly like one that composes all nine until something names them. The prefabs
        // domain's two come from Foundation, which is the case a per module list gets wrong.
        Assert.NotNull(catalog.Find("Diligent.Scenes.EntityRef"));
        Assert.NotNull(catalog.Find("Diligent.Scenes.Resource.SceneRef"));
        Assert.NotNull(catalog.Find("Diligent.Engine.Behavior.SceneBehaviorSettings"));
        Assert.NotNull(catalog.Find("Diligent.Engine.Render.CameraComponent"));
        Assert.NotNull(catalog.Find("Diligent.Engine.Animation.AnimationGraphComponent"));
        Assert.NotNull(catalog.Find("Diligent.Engine.GUI.GuiCanvasComponent"));

        // The sequence domain answers for THREE projects, since only one of them has a domain.
        Assert.NotNull(catalog.Find("Diligent.Sequencing.EventSequenceTrack"));
        Assert.NotNull(catalog.Find("Diligent.Sequencing.Resource.NestedSequenceTrack"));

        // And the input domain for the shell's codes, which an input map stores as numbers.
        Assert.NotNull(catalog.Find("Diligent.Shell.KeyCode"));
        Assert.NotNull(catalog.Find("Diligent.Input.BindingSource"));

        // Composing twice changes nothing: a name the catalog holds keeps the description it
        // holds, so the order a host does its startup in cannot matter.
        int once = catalog.Count;
        EngineComposition.RegisterReflectionCatalogs(catalog);
        Assert.Equal(once, catalog.Count);
    }

    /// A PLUGIN's types are described from the moment its domain joins and not before. A host
    /// cannot name a plugin's catalog, having been built before the plugin existed, which is the
    /// whole reason the facet rides on the domain.
    ///
    /// TAKING THEM BACK IS THE LOADER'S, not this root's: a part registers its catalog inside
    /// its own Load, and PluginLoader observes the catalog across that window exactly as it
    /// observes the serializable registry. So removing the DOMAIN leaves the descriptions, which
    /// is correct while the plugin is still loaded, and the loader's own case pins the reversal.
    [Fact]
    public void APluginDomainBringsItsDescriptions()
    {
        TypeDescriptor described = new TypeDescriptor("ProbeEffect", "Plugin.Probe", null, [], [],
            []);
        Assert.Null(GlobalTypeCatalog.Current.Find("Plugin.Probe.ProbeEffect"));

        DomainModule domain = new DomainModule("plugin_reflect", null, null,
            catalog => catalog.Add(described));
        ulong token = EngineComposition.AddPluginDomain(domain);
        Assert.NotEqual(0u, token);
        Assert.Same(described, GlobalTypeCatalog.Current.Find("Plugin.Probe.ProbeEffect"));

        EngineComposition.RemovePluginDomain(token);
        Assert.Same(described, GlobalTypeCatalog.Current.Find("Plugin.Probe.ProbeEffect"));

        // This suite's own, taken out so it does not leak into the process wide catalog the
        // other cases read.
        Assert.True(GlobalTypeCatalog.Current.Remove("Plugin.Probe.ProbeEffect"));
    }

    [Fact]
    public void AHeadlessHostCreatesEveryFactoryButTheTwoThatNeedAService()
    {
        using ResourceFactorySet set = new ResourceFactorySet();
        NoResourceServices none = new NoResourceServices();
        EngineComposition.CreateFactories(set, none);

        // Twenty three described (the collision shape's and the physical material's, and the
        // clip's, cue's and bus layout's, are their plugins'), the two needing a service skipped.
        Assert.True(set.Count == 21, $"{set.Count} factories");

        // The two skipped name what they wanted: the graphics device and the shader system.
        Assert.Equal(2, set.Skipped.Count);
        bool device = false;
        bool shaders = false;
        foreach (ResourceFactoryDesc desc in set.Skipped)
        {
            string name = desc.Service!.FullName!;
            device |= name == "Diligent.RHI.IDevice";
            shaders |= name == "Diligent.Shaders.ShaderSystem";
        }

        Assert.True(device && shaders);

        // Every created factory agrees with its description: the product it is keyed on and the
        // cooked form it reads.
        List<ResourceFactoryDesc> descriptions = [];
        EngineComposition.FactoryDescriptions(descriptions);
        foreach (IResourceFactory factory in set.Factories)
        {
            ResourceFactoryDesc? described = null;
            foreach (ResourceFactoryDesc desc in descriptions)
            {
                if (ResourceManager.ProductTypeIdOf(desc.Product) == factory.ProductTypeId)
                {
                    described = desc;
                }
            }

            string name = factory.CookedType.FullName!;
            Assert.True(described != null, $"the factory reading {name} has no description");
            Assert.True(described.Cooked == factory.CookedType,
                $"{name} is not its description's cooked form");
        }

        // A second call adds nothing.
        EngineComposition.CreateFactories(set, none);
        Assert.True((set.Count == 21) && (set.Skipped.Count == 2));
    }

    private static void RegisterPluginTypes() => s_pluginTypesRegistered++;

    private static void InstallPluginScene(Diligent.Scenes.Scene scene)
    {
    }
}
