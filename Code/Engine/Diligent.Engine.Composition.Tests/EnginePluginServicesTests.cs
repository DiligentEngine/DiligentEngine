using System;
using Diligent.Core;
using Diligent.Engine.Domain;
using Diligent.Engine.Run;
using Diligent.Resource;
using Diligent.Run;
using Diligent.Runtime;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Composition.Tests;

/// A scene manager a plugin contributes.
public sealed class ServicesProbeManager : SceneSystem
{
}

/// A run service a plugin contributes: its per run state.
public sealed class ServicesProbeRunService
{
    public int Value = 3;
}

/// The probe plugin's Engine part: a domain, a domain with scene content (refused), a scene manager
/// and a run service, all through EnginePluginServices.
public sealed class ServicesProbePart : PluginPart
{
    private readonly DomainModule m_sceneDomain =
        new DomainModule("services_scene", InstallNothing);

    private readonly DomainModule m_domain;

    public ServicesProbePart() =>
        m_domain = new DomainModule("services_probe", null,
            [new ResourceModule("services_probe", RegisterProbeTypes, null)]);


    public static int DomainTypes { get; set; }

    public static bool RefusedSceneDomain { get; set; }

    public static bool FoundServices { get; set; }

    public static bool AddedRunService { get; set; }

    public static Type ManagerType => typeof(ServicesProbeManager);

    public override string PluginId => "services_probe";

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public static void InstallProbeManager(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        _ = scene.AddSystem<ServicesProbeManager>();
    }

    public static void InstallProbeRunService(RunBase run)
    {
        ArgumentNullException.ThrowIfNull(run);
        run.Add(new ServicesProbeRunService());
    }

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        EnginePluginServices? services = context.Find<EnginePluginServices>();
        FoundServices = services != null;
        if (services == null)
        {
            return;
        }

        _ = services.AddDomain(m_domain);
        RefusedSceneDomain = !services.AddDomain(m_sceneDomain);
        SceneModuleContribution contribution = new SceneModuleContribution
        {
            Id = "services_probe",
            Install = InstallProbeManager,
            SystemType = ManagerType,
        };
        EnginePluginServices.AddSceneManager(contribution);
        AddedRunService = services.AddRunService(new RunServiceContribution("services_probe",
            typeof(ServicesProbeRunService), InstallProbeRunService));
    }

    private static void RegisterProbeTypes() => DomainTypes++;

    private static void InstallNothing(Scene scene)
    {
    }
}

/// What a plugin's Engine part adds through EnginePluginServices: a domain, a scene manager and a
/// run service, each reaching what it extends, and all gone when the host unloads.
[Collection("EngineComposition")]
public sealed class EnginePluginServicesTests
{
    [Fact]
    public void APartsDomainSceneManagerAndRunServiceArriveAndLeaveWithThePlugin()
    {
        string xml = ProbeManifest();
        ServicesProbePart probe = new ServicesProbePart();
        ServicesProbePart.DomainTypes = 0;
        SceneModuleContributions.Global.Remove(ServicesProbePart.ManagerType);

        using SubsystemManager subsystems = new SubsystemManager();
        EnginePluginServices services = new EnginePluginServices();
        using (PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0"))
        {
            Assert.True(services.Attach(host));
            Assert.True(host.AddLinked(xml, [probe]).IsOk);
            int runServices = RunServiceContributions.Global.Count;

            // Live as the plugin loads.
            using ApplicationRun run = new ApplicationRun();
            PluginLoadReport report = new PluginLoadReport();
            host.Load(["services_probe"], report);
            Assert.Single(report.Loaded);
            Assert.True(ServicesProbePart.AddedRunService);
            Assert.Equal(runServices + 1, RunServiceContributions.Global.Count);
            Assert.True((run.Get<ServicesProbeRunService>() != null)
                && (run.Get<ServicesProbeRunService>()!.Value == 3));

            Assert.True(ServicesProbePart.FoundServices);
            Assert.True(HasModule("services_probe"));
            Assert.Equal(1, ServicesProbePart.DomainTypes);
            Assert.True(ServicesProbePart.RefusedSceneDomain);
            Assert.False(HasModule("services_scene"));
            Assert.True(SceneModuleContributions.Global.Contains(ServicesProbePart.ManagerType));

            // A scene made now gets the contributed manager.
            using Scene scratch = new Scene("services-probe");
            SceneModuleContributions.Global.InstallAll(scratch);
            Assert.True(scratch.HasSystem<ServicesProbeManager>());

            host.Unload();
            Assert.False(HasModule("services_probe"));
            Assert.False(SceneModuleContributions.Global.Contains(ServicesProbePart.ManagerType));
            Assert.Equal(runServices, RunServiceContributions.Global.Count);
            Assert.True(run.Get<ServicesProbeRunService>() == null,
                "out of the live run with the plugin");
        }
    }

    /// A host whose layers provide nothing: the part finds no service and adds nothing.
    [Fact]
    public void APartOfAHostWithoutTheServiceFindsNone()
    {
        string xml = ProbeManifest();
        ServicesProbePart probe = new ServicesProbePart();
        using SubsystemManager subsystems = new SubsystemManager();
        using PluginHost host = new PluginHost(subsystems, HostRole.Cook, "0.1.0");
        Assert.True(host.AddLinked(xml, [probe]).IsOk);
        ServicesProbePart.FoundServices = true;
        PluginLoadReport report = new PluginLoadReport();
        host.Load(["services_probe"], report);
        Assert.Single(report.Loaded);
        Assert.False(ServicesProbePart.FoundServices);
        Assert.False(HasModule("services_probe"));
        host.Unload();
    }

    private static bool HasModule(string id)
    {
        foreach (DomainModule module in EngineComposition.Modules)
        {
            if (module.Id == id)
            {
                return true;
            }
        }

        return false;
    }

    /// The probe plugin's manifest: one Engine part, on this host's platform.
    private static string ProbeManifest()
    {
        PluginManifest manifest = new PluginManifest
        {
            Id = "services_probe",
            Version = "0.1.0",
            EngineVersion = "0.1",
        };
        manifest.Parts.Add(new PluginManifestPart { Kind = "Engine" });
        manifest.Platforms.Add(new PluginPlatform { Platform = PluginHost.HostPlatform });
        Result<string> xml = manifest.Write();
        Assert.True(xml.IsOk);
        return xml.Value;
    }
}
