using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Engine.Composition;
using Diligent.Engine.Domain;
using Diligent.Engine.Physics;
using Diligent.Physics.Resource;
using Diligent.Resource;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Scenes.Resource;
using Diligent.VFS;
using Xunit;

using static Diligent.Core.IO.FileSystem;
using static Diligent.Xml.Serialization.XmlFormat;

using Math = Diligent.Core.Math;

namespace Diligent.Engine.DefaultApp.Tests;

/// A game run from its project folder gives its application one database for the resources: its
/// cooked products over its sources (LayeredContentDatabase). The manager the application makes
/// over it binds a prefab, which is never cooked, from the sources, and a product from the cooked
/// database; a source record of a type the cook builds never reaches its factory.
[Collection("DefaultApp")]
public sealed class ProjectFolderResourcesTests
{
    [Fact]
    public void TheManagerBindsAPrefabFromTheSourcesAndAProductFromTheCooked()
    {
        const string Root = "scratch_project_folder_resources";
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        ulong physics = 0;
        try
        {
            string contentDir = Core.IO.Path.Join(Root, "Content");
            string cookedDir = Core.IO.Path.Join(Root, "Cooked");
            _ = CreateDirectory(contentDir);
            _ = CreateDirectory(cookedDir);
            PhysicsResources.RegisterAll();

            // The physical material is the physics plugin's: its domain, as the plugin adds it.
            physics = EngineComposition.AddPluginDomain(PhysicsDomain.Module);
            Assert.NotEqual(0u, physics);

            // The player's two databases, as it opens a project folder.
            NativeFileSystem contentMount = new NativeFileSystem(contentDir);
            NativeFileSystem cookedMount = new NativeFileSystem(cookedDir);
            SerializerFactory xml = XmlSerializerFactory();
            SerializerFactory binary =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase sources = new ContentDatabase(contentMount, xml, "xasset");
            ContentDatabase cooked = new ContentDatabase(cookedMount, binary, "asset");

            // A prefab, authored and never cooked.
            Guid prefab;
            {
                using Diligent.Scenes.Scene template = new Diligent.Scenes.Scene("crate");
                _ = template.CreateEntity("Crate");
                Instance instance = sources.RootGroup.CreateInstance("crate",
                    "Diligent.Scenes.Resource.PrefabDocument")!;
                Assert.True(SceneStorage.SavePrefab(template, instance).IsOk);
                prefab = instance.Id;
            }

            // A cooked product, and a record of its cooked type that only the sources hold.
            Guid material;
            Guid sourceOnly;
            {
                PhysicalMaterialSource record = new PhysicalMaterialSource
                {
                    Friction = 0.25f,
                };
                Instance product = cooked.RootGroup.CreateInstance("ice",
                    "Diligent.Physics.Resource.PhysicalMaterialSource")!;
                Assert.True(product.WriteObject(record).IsOk);
                material = product.Id;
                Instance below = sources.RootGroup.CreateInstance("mud",
                    "Diligent.Physics.Resource.PhysicalMaterialSource")!;
                Assert.True(below.WriteObject(record).IsOk);
                sourceOnly = below.Id;
            }

            LayeredContentDatabase view = new LayeredContentDatabase(cooked, sources);
            using StubHost host = new StubHost();
            using DefaultApplication app = new DefaultApplication();
            app.Configure(host);
            host.Subsystems.Startup();
            app.SetContentDatabase(view);
            app.SetSceneDatabase(sources);
            app.OnStartup(host);

            ResourceManager? resources = app.Resources;
            Assert.True((resources != null)
                && ReferenceEquals(resources.Database as LayeredContentDatabase, view),
                "the manager reads the view");
            Assert.True(resources.HasFactory(
                ResourceManager.ProductTypeIdOf<PhysicalMaterial>()));

            Proxy<PrefabResource> loaded = resources.Bind<PrefabResource>(prefab);
            Assert.True(loaded.State == ResourceState.Ready, "the prefab from the sources");
            Assert.Equal("crate", loaded.Get!.Name);
            Assert.True(loaded.Get.Encoding == SceneStreamEncoding.Binary,
                "its text read into the binary wire with the app's managers");

            Proxy<PhysicalMaterial> ice = resources.Bind<PhysicalMaterial>(material);
            Assert.True(ice.State == ResourceState.Ready,
                "the product from the cooked database");
            Assert.True(Math.Abs(ice.Get!.Friction - 0.25f) < 1e-5f);

            Assert.True(resources.Bind<PhysicalMaterial>(sourceOnly).State
                == ResourceState.Failed,
                "a source record of a cooked type is not handed to its factory");

            host.Subsystems.Shutdown();
            app.OnShutdown(host);
            Assert.True(view.GetInstance(prefab) == null,
                "the manager gone, its predicate went with it");
            Assert.NotNull(view.GetInstance(material));
        }
        finally
        {
            if (physics != 0)
            {
                EngineComposition.RemovePluginDomain(physics);
            }

            _ = RemoveDirectoryRecursive(Root);
        }
    }
}

/// The probe plugin's Engine part: what it found when it loaded, and whether it was unloaded.
public sealed class AppProbePart : PluginPart
{
    public static ClientServices? Client { get; set; }

    public static EnginePluginServices? EngineServices { get; set; }

    public static int Loads { get; set; }

    public static int Unloads { get; set; }

    public override string PluginId => "app_probe";

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        Client = context.Find<ClientServices>();
        EngineServices = context.Find<EnginePluginServices>();
        Loads++;
    }

    public override void Unload(PluginContext context) => Unloads++;
}

/// The process's plugin host from the app: made only once the app is configured, it gives the
/// plugins this app's client services (its host and data mount) and the engine's service for
/// Engine parts. The app owns it: making another unloads the first one's plugins (the editor makes
/// one per open project), and the app's shutdown unloads them and destroys it.
[Collection("DefaultApp")]
public sealed class PluginHostWiringTests
{
    [Fact]
    public void CreatePluginHostOffersTheAppsServicesAnotherReplacesItTheAppsShutdownUnloadsThePlugins()
    {
        AppProbePart.Client = null;
        AppProbePart.EngineServices = null;
        AppProbePart.Loads = 0;
        AppProbePart.Unloads = 0;
        using StubHost host = new StubHost();
        using DefaultApplication app = new DefaultApplication();
        Assert.True(app.CreatePluginHost(HostRole.Player) == null,
            "not configured: nothing to offer");
        app.Configure(host);
        PluginHost? plugins = app.CreatePluginHost(HostRole.Player);
        Assert.NotNull(plugins);
        Assert.Same(plugins, app.Plugins);
        Assert.Equal(HostRole.Player, plugins.Role);

        string xml = ProbeManifest("app_probe");
        AppProbePart probe = new AppProbePart();
        Assert.True(plugins.AddLinked(xml, [probe]).IsOk);
        PluginLoadReport report = new PluginLoadReport();
        plugins.Load(["app_probe"], report);
        Assert.True(report.Loaded.Count == 1,
            (report.Refused.Count > 0) ? report.Refused[0].Reason : "");

        Assert.NotNull(AppProbePart.Client);
        Assert.Same(host, AppProbePart.Client.Host);
        Assert.Same(app.DataFileSystem, AppProbePart.Client.Data);
        Assert.NotNull(AppProbePart.EngineServices);
        Assert.Equal(0, AppProbePart.Unloads);

        // Another host replaces it, its plugins unloaded first.
        plugins = app.CreatePluginHost(HostRole.Editor);
        Assert.NotNull(plugins);
        Assert.Equal(1, AppProbePart.Unloads);
        Assert.Equal(HostRole.Editor, plugins.Role);
        Assert.True(plugins.AddLinked(xml, [probe]).IsOk);
        PluginLoadReport again = new PluginLoadReport();
        plugins.Load(["app_probe"], again);
        Assert.Single(again.Loaded);

        host.Subsystems.Startup();
        app.OnStartup(host);
        host.Subsystems.Shutdown();
        app.OnShutdown(host);
        Assert.Equal(2, AppProbePart.Unloads);
        Assert.Null(app.Plugins);

        // Nothing left: nothing happens.
        app.DestroyPluginHost();
    }

    /// The probe plugin's manifest: one Engine part, on this host's platform.
    internal static string ProbeManifest(string id)
    {
        PluginManifest manifest = new PluginManifest
        {
            Id = id,
            Version = "0.1.0",
            EngineVersion = "0.1",
        };
        manifest.Parts.Add(new PluginManifestPart { Kind = "Engine" });
        manifest.Platforms.Add(new PluginPlatform { Platform = PluginHost.HostPlatform });
        Core.Result<string> xml = manifest.Write();
        Assert.True(xml.IsOk);
        return xml.Value;
    }
}

/// The probe plugin's record: what its factory builds from.
[Serialized]
public sealed partial class ProbeRecord
{
    public int Value;
}

/// Registration for the probe's record.
[SerializableRegistry]
public static partial class ProbeSerializables
{
}

/// The probe plugin's product, counted as it goes.
///
/// The Beef counted in a DESTRUCTOR, which ran the moment the manager released the product. A
/// collector promises no such moment, so the product is disposable and the manager's release
/// disposes it, which is the same observation made deterministically.
public sealed class ProbeProduct : IDisposable
{
    public static int Destroyed { get; set; }

    public void Dispose() => Destroyed++;
}

public sealed class ProbeFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<ProbeProduct>();

    public Type CookedType => typeof(ProbeRecord);

    public object? Create(ResourceManager manager, Instance instance) => new ProbeProduct();
}

/// The probe plugin's Engine part: it adds its domain, whose one resource module has the probe's
/// factory.
public sealed class FactoriesProbePart : PluginPart
{
    /// The domain borrows the module, so both live for the process, as a plugin's would.
    private static readonly ResourceModule Resources = new ResourceModule("factories_probe",
        () => ProbeSerializables.RegisterAll(),
        [ResourceFactoryDesc.ByDefault<ProbeProduct, ProbeRecord, ProbeFactory>()]);

    private static readonly DomainModule Domain =
        new DomainModule("factories_probe", null, [Resources]);

    /// The host borrows its linked parts.
    public static FactoriesProbePart Part { get; } = new FactoriesProbePart();

    public override string PluginId => "factories_probe";

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        EnginePluginServices? services = context.Find<EnginePluginServices>();
        Assert.NotNull(services);
        Assert.True(services.AddDomain(Domain));
    }
}

/// A plugin's resource factories follow its domain: one that loads after the manager exists (as
/// every player's does) has them as it loads, and one that unloads takes them, and what they made,
/// with it.
[Collection("DefaultApp")]
public sealed class PluginFactoriesTests
{
    /// The player makes its manager and factories at startup and loads the project's plugins after,
    /// so a plugin's factories that came only with the startup set were never there: its resources
    /// failed to bind in every exported game.
    [Fact]
    public void APluginLoadedAfterTheManagerBringsItsFactoriesAndUnloadingTakesThemAndWhatTheyMade()
    {
        const string Root = "scratch_defaultapp_plugin_factories";
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        try
        {
            ProbeSerializables.RegisterAll();
            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase database = new ContentDatabase(mount, serializers, "asset");
            using ResourceManager resources = new ResourceManager(database);
            using StubHost host = new StubHost();
            using DefaultApplication app = new DefaultApplication();
            app.Configure(host);
            app.AttachResourceManager(resources, host);
            int engineFactories = resources.FactoryCount;
            ulong productId = ResourceManager.ProductTypeIdOf<ProbeProduct>();
            Assert.False(resources.HasFactory(productId));

            LoadProbe(app);
            Assert.True(resources.HasFactory(productId));
            Assert.Equal(engineFactories + 1, resources.FactoryCount);

            Instance? record = database.RootGroup.CreateInstance("probe",
                "Diligent.Engine.DefaultApp.Tests.ProbeRecord");
            Assert.NotNull(record);
            Assert.True(record.WriteObject(new ProbeRecord()).IsOk);
            Proxy<ProbeProduct> product = resources.Bind<ProbeProduct>(record.Id);
            Assert.NotNull(product.Get);

            // Unloading the plugin takes its factory out before its code could go, and the product
            // with it.
            int destroyedBefore = ProbeProduct.Destroyed;
            app.DestroyPluginHost();
            Assert.False(resources.HasFactory(productId));
            Assert.Equal(engineFactories, resources.FactoryCount);
            Assert.Null(product.Get);
            Assert.Equal(destroyedBefore + 1, ProbeProduct.Destroyed);

            // Loaded again (the editor's Reload Project Plugins): the factory is back and the
            // product rebuilds.
            LoadProbe(app);
            Assert.True(resources.HasFactory(productId));
            Assert.NotNull(resources.Bind<ProbeProduct>(record.Id).Get);
            app.DestroyPluginHost();
            app.AttachResourceManager(null, host);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    /// A plugin loaded before there is a manager (the editor loads a project's plugins, then
    /// attaches its resources) is in the composition by then, and its factories come with the rest.
    [Fact]
    public void APluginLoadedBeforeTheManagerIsAttachedHasItsFactoriesOnceItIs()
    {
        using EmptyProject project = new EmptyProject("scratch_defaultapp_plugin_before");
        ResourceManager resources = project.Resources;
        using StubHost host = new StubHost();
        using DefaultApplication app = new DefaultApplication();
        app.Configure(host);
        LoadProbe(app);
        app.AttachResourceManager(resources, host);
        ulong productId = ResourceManager.ProductTypeIdOf<ProbeProduct>();
        Assert.True(resources.HasFactory(productId));
        app.DestroyPluginHost();
        Assert.False(resources.HasFactory(productId));
        app.AttachResourceManager(null, host);
    }

    /// Loads the probe plugin into a fresh plugin host of `app`'s.
    private static void LoadProbe(DefaultApplication app)
    {
        PluginHost? plugins = app.CreatePluginHost(HostRole.Player);
        Assert.NotNull(plugins);
        string xml = PluginHostWiringTests.ProbeManifest("factories_probe");
        Assert.True(plugins.AddLinked(xml, [FactoriesProbePart.Part]).IsOk);
        PluginLoadReport report = new PluginLoadReport();
        plugins.Load(["factories_probe"], report);
        Assert.True(report.Loaded.Count == 1,
            (report.Refused.Count > 0) ? report.Refused[0].Reason : "");
    }
}
