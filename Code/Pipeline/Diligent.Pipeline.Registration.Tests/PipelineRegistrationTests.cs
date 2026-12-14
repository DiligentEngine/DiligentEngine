using System;
using System.Collections.Generic;
using System.Reflection;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.IO.Path;

namespace Diligent.Pipeline.Registration.Tests;

/// The composition root is complete and consistent: the tripwire counts, the whole type set
/// registering on a real process, every builder's product a registered serializable, and every type
/// a project holds naming itself.
///
/// The Beef's suite also asserted that the script surface stood up behind the language cooks; the
/// host language IS the script language here, so there is no surface and those assertions are gone
/// with it.
[Collection("PipelineRegistration")]
public sealed class PipelineRegistrationTests
{
    [Fact]
    public void RegisterAllBuildersPopulatesExactlyTheBuilderCount()
    {
        BuilderRegistry registry = new BuilderRegistry();
        Assert.Equal(0, registry.Count);
        PipelineRegistration.RegisterAllBuilders(registry, DataRoot.FindDataRoot());
        Assert.True(registry.Count == PipelineRegistration.BuilderCount,
            $"{registry.Count} builders");
        // The collision cook asks the project's physics backend: the engine's own is there.
        Assert.NotNull(Diligent.Physics.PhysicsBackends.Find(Diligent.Physics.JoltPhysics.BackendId));

        // Each handles its own asset type: no two builders claim one.
        List<Type> seen = [];
        registry.ForEach(builder =>
        {
            Assert.True(!seen.Contains(builder.AssetType),
                $"{builder.AssetType} shares an asset type");
            seen.Add(builder.AssetType);
        });
    }

    [Fact]
    public void RegisterAllImportersPopulatesExactlyTheImporterCount()
    {
        ImporterRegistry registry = new ImporterRegistry();
        Assert.Equal(0, registry.Count);
        PipelineRegistration.RegisterAllImporters(registry);
        Assert.True(registry.Count == PipelineRegistration.ImporterCount,
            $"{registry.Count} importers");
    }

    [Fact]
    public void RegisterPipelineTypesRunsTheWholeSet()
    {
        // Smoke: every registrar the headless cook needs fires on a real process, none faults, and
        // calling it again is harmless.
        PipelineRegistration.RegisterPipelineTypes();
        PipelineRegistration.RegisterPipelineTypes();

        // Routing still works after registration.
        BuilderRegistry registry = new BuilderRegistry();
        PipelineRegistration.RegisterAllBuilders(registry, DataRoot.FindDataRoot());
        Assert.Equal(PipelineRegistration.BuilderCount, registry.Count);
    }

    [Fact]
    public void EveryBuildersProductTypeIsARegisteredSerializable()
    {
        // The cook driver stamps the builder's product type into the envelope and the factory
        // reconstructs it by type name, so the product MUST be a registered serializable: the
        // cooked, serialized form, not a runtime type. Audits every builder, the next one included.
        PipelineRegistration.RegisterPipelineTypes();
        BuilderRegistry registry = new BuilderRegistry();
        PipelineRegistration.RegisterAllBuilders(registry, DataRoot.FindDataRoot());
        registry.ForEach(builder =>
        {
            Type product = builder.ProductType;
            Assert.True(product != null, $"{builder.AssetType} names no product");
            string name = product.FullName ?? string.Empty;
            Assert.True(GlobalSerializableRegistry.Current.IsRegistered(TypeId.Of(name)),
                $"{builder.AssetType}: product {name} is not a registered serializable");
        });
    }

    /// Every builder's asset type is a registered serializable too: a source asset is read back by
    /// its type name, so one whose pipeline's registry was never run writes (its creator works) and
    /// then never reads.
    [Fact]
    public void EveryBuildersAssetTypeIsARegisteredSerializable()
    {
        PipelineRegistration.RegisterPipelineTypes();
        BuilderRegistry registry = new BuilderRegistry();
        PipelineRegistration.RegisterAllBuilders(registry, DataRoot.FindDataRoot());
        registry.ForEach(builder =>
        {
            string name = builder.AssetType.FullName ?? string.Empty;
            Assert.True(GlobalSerializableRegistry.Current.IsRegistered(TypeId.Of(name)),
                $"asset {name} is not a registered serializable");
        });
    }

    /// Every type a project holds declares its display name ([DisplayName]): without one the editor
    /// names its kind with a blank (a page's bar, the picker). What a project holds is what a
    /// builder cooks or a creator makes (the scene and prefab documents derive no Asset). Thirteen
    /// went without; the next one cannot.
    [Fact]
    public void EveryTypeAProjectHoldsDeclaresItsDisplayName()
    {
        PipelineRegistration.RegisterPipelineTypes();
        BuilderRegistry registry = new BuilderRegistry();
        PipelineRegistration.RegisterAllBuilders(registry, DataRoot.FindDataRoot());
        registry.ForEach(builder => AssertNamed(builder.AssetType));
        AssetCreatorRegistry creators = new AssetCreatorRegistry();
        PipelineRegistration.RegisterAllCreators(creators);
        foreach (AssetCreator creator in creators)
        {
            Type? made = null;
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                made = assembly.GetType(creator.TypeName, false);
                if (made != null)
                {
                    break;
                }
            }

            Assert.True(made != null, $"creator {creator.Label}: no type {creator.TypeName}");
            AssertNamed(made);
        }
    }

    /// Every creator the engine ships registers, and each makes an instance of its own type in a
    /// plain source database, with no editor: the headless host's creation and the editor's are the
    /// same code.
    [Fact]
    public void EveryCreatorRegistersAndCreatesItsTypeWithNoEditor()
    {
        PipelineRegistration.RegisterPipelineTypes();
        AssetCreatorRegistry creators = new AssetCreatorRegistry();
        PipelineRegistration.RegisterAllCreators(creators);
        Assert.True(creators.Count == PipelineRegistration.CreatorCount,
            $"{creators.Count} creators");

        string root = Join(CurrentDirectory, "scratch_registration_creators");
        _ = RemoveDirectoryRecursive(root);
        try
        {
            string content = Join(root, "Content");
            string sources = Join(root, "Sources");
            _ = CreateDirectory(root);
            _ = CreateDirectory(content);
            _ = CreateDirectory(sources);
            NativeFileSystem contentFs = new NativeFileSystem(content);
            SerializerFactory factory = (stream, mode) =>
                new BinarySerializerContext(stream, mode);
            ContentDatabase db = new ContentDatabase(contentFs, factory, "xasset");

            foreach (AssetCreator creator in creators)
            {
                Instance? instance = creator.Create(null, db.RootGroup, sources);
                Assert.True(instance != null, $"'{creator.Label}' created nothing");
                Assert.True(
                    string.Equals(instance.TypeName, creator.TypeName,
                        StringComparison.Ordinal),
                    $"'{creator.Label}' made a {instance.TypeName}");
            }

            // A picked group wins over a creator's default folder.
            Group? picked = db.RootGroup.CreateGroup("Picked");
            Instance? material = creators.FindByLabel("PBR Material")!
                .Create(picked, db.RootGroup, sources);
            Assert.NotNull(material);
            Assert.Equal(picked, material.OwningGroup);

            // A file backed creator refuses without a sources folder rather than write nowhere.
            Assert.Null(creators.FindByLabel("GUI Document")!
                .Create(null, db.RootGroup, string.Empty));

            // A type with several creators has no single one; a type with one does.
            Assert.Null(creators.FindByType(
                typeof(Materials.Pipeline.MaterialAsset).FullName ?? string.Empty));
            Assert.NotNull(creators.FindByType(
                typeof(Input.Pipeline.InputMapAsset).FullName ?? string.Empty));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    private static void AssertNamed(Type type)
    {
        DisplayNameAttribute? named = type.GetCustomAttribute<DisplayNameAttribute>();
        Assert.True((named != null) && !string.IsNullOrEmpty(named.Name),
            $"type {type.FullName} declares no display name");
    }
}
