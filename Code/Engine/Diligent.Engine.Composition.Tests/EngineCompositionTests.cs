using System.Collections.Generic;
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
        // Eleven domains: ten with scene content (the GUI's the last), and input with none.
        // Particles, terrain and navigation are plugins', added while they are enabled.
        List<DomainModule> modules = EngineComposition.Modules;
        Assert.True(modules.Count == 11, $"{modules.Count} domains");
        int withScene = 0;
        foreach (DomainModule domain in modules)
        {
            if (domain.HasScene)
            {
                withScene++;
            }
        }

        Assert.Equal(10, withScene);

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

        // Twenty one resource modules, each id once: the GUI's documents and sheets among them,
        // its vector images and fonts, the sequences, and the sequence track kinds of the render,
        // the animation and the audio. The particle effect's, the terrain's and the navigation
        // zone's are their plugins'. The Beef had TWENTY TWO: the script project assembly's module
        // goes with the scripting.
        List<ResourceModule> resources = [];
        EngineComposition.ResourceModules(resources);
        Assert.True(resources.Count == 22,
            $"{resources.Count} resource modules: {string.Join(", ", resources.ConvertAll(m => m.Id))}");
        for (int i = 0; i < resources.Count; i++)
        {
            for (int j = i + 1; j < resources.Count; j++)
            {
                Assert.True(resources[i].Id != resources[j].Id, $"{resources[i].Id} twice");
            }
        }

        // Twenty eight factory descriptions (the Beef's twenty nine less the script project
        // assembly's): the scene's prefabs, the quality levels and the sequences among them, the
        // GUI's documents and sheets the last two, each naming its product and cooked form; after
        // the resource facet runs, every cooked form is a registered serializable.
        List<ResourceFactoryDesc> descriptions = [];
        EngineComposition.FactoryDescriptions(descriptions);
        Assert.True(descriptions.Count == 28,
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

    [Fact]
    public void AHeadlessHostCreatesEveryFactoryButTheTwoThatNeedAService()
    {
        using ResourceFactorySet set = new ResourceFactorySet();
        NoResourceServices none = new NoResourceServices();
        EngineComposition.CreateFactories(set, none);

        // Twenty eight described, the two needing a service skipped.
        Assert.True(set.Count == 26, $"{set.Count} factories");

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
        Assert.True((set.Count == 26) && (set.Skipped.Count == 2));
    }

    private static void RegisterPluginTypes() => s_pluginTypesRegistered++;

    private static void InstallPluginScene(Diligent.Scenes.Scene scene)
    {
    }
}
