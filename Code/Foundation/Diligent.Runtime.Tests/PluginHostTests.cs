using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Xunit;

namespace Diligent.Runtime.Tests;

/// A type a part registers, to show the recording reverses it on unload.
[Serialized]
internal sealed partial class HostProbeSettings
{
    public int Value;
}

/// A subsystem a part adds and its unload removes.
internal sealed class HostProbeSubsystem : Subsystem
{
}

/// A part that logs its load and unload as "load:&lt;id&gt;:&lt;Kind&gt;" and
/// "unload:&lt;id&gt;:&lt;Kind&gt;".
internal sealed class LoggedPart : PluginPart
{
    private readonly string m_id;
    private readonly PluginPartKind m_kind;

    public LoggedPart(string id, PluginPartKind kind)
    {
        m_id = id;
        m_kind = kind;
    }

    public override string PluginId => m_id;

    public override PluginPartKind Kind => m_kind;

    public override void Load(PluginContext context) =>
        PluginHostTests.Record("load", context, m_kind);

    public override void Unload(PluginContext context) =>
        PluginHostTests.Record("unload", context, m_kind);
}

/// A service a host provides, and one it does not.
internal sealed class ClockService
{
    public int Ticks { get; set; }
}

internal sealed class AbsentService
{
}

/// A part that uses the services its host provides.
internal sealed class ServiceUserPart : PluginPart
{
    public static bool SawAbsent { get; set; } = true;

    public override string PluginId => "service_user";

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override void Load(PluginContext context)
    {
        ClockService? clock = context.Find<ClockService>();
        if (clock is not null)
        {
            clock.Ticks++;
        }

        SawAbsent = context.Find<AbsentService>() is not null;
    }
}

/// The registrar's Engine part: registers a serializable type and adds a subsystem.
internal sealed class RegistrarPart : PluginPart
{
    public override string PluginId => "registrar";

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override void Load(PluginContext context)
    {
        GlobalSerializableRegistry.Current.Register(HostProbeSettings.StableTypeId,
            () => new HostProbeSettings());
        _ = context.Subsystems.AddSubsystem<HostProbeSubsystem>();
        PluginHostTests.Record("load", context, PluginPartKind.Engine);
    }

    public override void Unload(PluginContext context)
    {
        context.Subsystems.RemoveSubsystem<HostProbeSubsystem>();
        PluginHostTests.Record("unload", context, PluginPartKind.Engine);
    }
}

/// The plugin host: which of the plugins compiled in it enables for a project's ids and its role,
/// in what order, which it refuses and why, and that unload reverses everything.
[Collection("Runtime")]
public class PluginHostTests
{
    /// Every load and unload, in call order.
    private static readonly List<string> Log = [];

    /// The platforms a test plugin supports unless it names its own.
    private static readonly string[] EveryPlatform = ["Linux64", "Win64", "Web", "Android64"];

    internal static void Record(string what, PluginContext context, PluginPartKind kind) =>
        Log.Add($"{what}:{context.PluginId}:{kind}");

    [Fact]
    public void DependenciesLoadFirstAndUnloadLastWhateverOrderTheProjectListsThem()
    {
        Log.Clear();

        using SubsystemManager subsystems = new SubsystemManager();
        Linked linked = new Linked();
        AddStandardPlugins(linked);

        using PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
        linked.AddTo(host);

        PluginLoadReport report = new PluginLoadReport();
        host.Load(["gamma", "beta", "alpha"], report);

        Assert.Empty(report.Refused);
        Assert.Equal(["alpha", "beta", "gamma"], report.Loaded);

        // A player takes Engine parts only: alpha's Pipeline, Tooling and Editor parts stay out.
        Assert.Equal(["load:alpha:Engine", "load:beta:Engine", "load:gamma:Engine"], Log);

        host.Unload();
        Assert.Equal(
            [
                "load:alpha:Engine", "load:beta:Engine", "load:gamma:Engine",
                "unload:gamma:Engine", "unload:beta:Engine", "unload:alpha:Engine",
            ],
            Log);
        Assert.False(host.IsLoaded("alpha"));

        Log.Clear();
    }

    /// A project's own packages arrive after the host's first load, once the project's code has
    /// built: a later load enables them beside what is loaded, which counts as their dependencies
    /// and holds its slots, and they unload as a set without the rest. A set another loaded
    /// plugin depends on is refused, and nothing unloads.
    [Fact]
    public void ALaterLoadAddsToWhatIsLoadedAndASetUnloadsWithoutTheRest()
    {
        Log.Clear();

        using SubsystemManager subsystems = new SubsystemManager();
        Linked linked = new Linked();
        AddStandardPlugins(linked);

        using PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
        linked.AddTo(host);

        PluginLoadReport first = new PluginLoadReport();
        host.Load(["alpha", "online_local"], first);
        Assert.Equal(["alpha", "online_local"], first.Loaded);

        // Beta needs alpha, loaded already; alpha listed again stays as it is; the slot
        // online_local holds is taken.
        PluginLoadReport later = new PluginLoadReport();
        host.Load(["alpha", "gamma", "beta", "online_steam"], later);
        Assert.Equal(["beta", "gamma"], later.Loaded);
        Assert.True(RefusedWith(later, "online_steam", "which 'online_local' already provides"));
        Assert.Equal(
            [
                "load:alpha:Engine", "load:online_local:Engine", "load:beta:Engine",
                "load:gamma:Engine",
            ],
            Log);

        // Alpha cannot go while beta, staying, needs it.
        Assert.True(host.Unload(["alpha"], out string why).IsError);
        Assert.Contains("'beta' needs 'alpha'", why, StringComparison.Ordinal);
        Assert.True(host.IsLoaded("alpha"));

        Assert.True(host.Unload(["beta", "gamma"], out _).IsOk);
        Assert.Equal(["unload:gamma:Engine", "unload:beta:Engine"], Log.GetRange(4, 2));
        Assert.False(host.IsLoaded("beta"));
        Assert.False(host.Knows("beta"));
        Assert.True(host.IsLoaded("alpha"));

        host.Unload();
        Assert.Equal(["unload:online_local:Engine", "unload:alpha:Engine"], Log.GetRange(6, 2));

        Log.Clear();
    }

    [Fact]
    public void EachRoleLoadsThePartsTheTableGivesItInKindOrder()
    {
        Linked linked = new Linked();
        AddStandardPlugins(linked);

        for (int r = 0; r < HostRoles.Count; r++)
        {
            HostRole role = (HostRole)r;
            Log.Clear();

            using SubsystemManager subsystems = new SubsystemManager();
            using PluginHost host = new PluginHost(subsystems, role, "0.1.0");
            linked.AddTo(host);

            PluginLoadReport report = new PluginLoadReport();
            host.Load(["alpha"], report);
            Assert.Single(report.Loaded);

            switch (role)
            {
                case HostRole.Player:
                {
                    Assert.Equal(["load:alpha:Engine"], Log);
                    break;
                }

                case HostRole.Cook:
                {
                    Assert.Equal(["load:alpha:Engine", "load:alpha:Pipeline"], Log);
                    break;
                }

                case HostRole.Export:
                case HostRole.Mcp:
                {
                    Assert.Equal(
                        ["load:alpha:Engine", "load:alpha:Pipeline", "load:alpha:Tooling"], Log);
                    break;
                }

                default:
                {
                    Assert.Equal(
                        [
                            "load:alpha:Engine", "load:alpha:Pipeline", "load:alpha:Tooling",
                            "load:alpha:Editor",
                        ],
                        Log);
                    break;
                }
            }

            host.Unload();
        }

        Log.Clear();
    }

    [Fact]
    public void AMissingOrRefusedDependencyDisablesItsDependentsEachWithAMessage()
    {
        Log.Clear();

        using SubsystemManager subsystems = new SubsystemManager();
        Linked linked = new Linked();
        AddStandardPlugins(linked);

        using PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
        linked.AddTo(host);

        // alpha is not enabled: beta needs it, and gamma needs beta.
        PluginLoadReport report = new PluginLoadReport();
        host.Load(["beta", "gamma", "online_local"], report);

        Assert.Equal(["online_local"], report.Loaded);
        Assert.True(RefusedWith(report, "beta", "needs 'alpha', which is not enabled"));
        Assert.True(RefusedWith(report, "gamma", "needs 'beta', which was refused"));
        Assert.Equal(["load:online_local:Engine"], Log);

        host.Unload();
        Log.Clear();
    }

    [Fact]
    public void ADependencyOlderThanAskedIsRefused()
    {
        Log.Clear();

        using SubsystemManager subsystems = new SubsystemManager();
        Linked linked = new Linked();

        linked.Add("alpha", [PluginPartKind.Engine], [Linked.Logged("alpha", PluginPartKind.Engine)]);
        linked.Add("beta", [PluginPartKind.Engine], [Linked.Logged("beta", PluginPartKind.Engine)],
            dependsOn: "alpha", dependsOnVersion: "0.2");

        using PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
        linked.AddTo(host);

        PluginLoadReport report = new PluginLoadReport();
        host.Load(["alpha", "beta"], report);

        Assert.Equal(["alpha"], report.Loaded);
        Assert.True(RefusedWith(report, "beta", "needs 'alpha' 0.2 or later; it is 0.1.0"));

        host.Unload();
        Log.Clear();
    }

    [Fact]
    public void OneProviderPerSlotTheFirstEnabledKeepsIt()
    {
        Log.Clear();

        using SubsystemManager subsystems = new SubsystemManager();
        Linked linked = new Linked();
        AddStandardPlugins(linked);

        using PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
        linked.AddTo(host);

        PluginLoadReport report = new PluginLoadReport();
        host.Load(["online_steam", "online_local"], report);

        Assert.Equal(["online_steam"], report.Loaded);
        Assert.True(RefusedWith(report, "online_local",
            "provides 'online.backend', which 'online_steam' already provides"));

        host.Unload();
        Log.Clear();
    }

    /// lobby needs whichever plugin provides online.backend; matchmaking needs lobby; online_old
    /// is an online.backend for an older engine.
    private static void AddSlotDependents(Linked linked)
    {
        PluginPartKind[] engine = [PluginPartKind.Engine];
        linked.Add("lobby", engine, [Linked.Logged("lobby", PluginPartKind.Engine)],
            dependsOnSlot: "online.backend");
        linked.Add("matchmaking", engine, [Linked.Logged("matchmaking", PluginPartKind.Engine)],
            dependsOn: "lobby");
        linked.Add("online_old", engine, [Linked.Logged("online_old", PluginPartKind.Engine)],
            provides: "online.backend", engineVersion: "0.0");
    }

    [Fact]
    public void ASlotDependencyLoadsAfterTheSlotsProviderWhicheverItIsAndUnloadsBeforeIt()
    {
        Linked linked = new Linked();
        AddStandardPlugins(linked);
        AddSlotDependents(linked);
        string[] providers = ["online_steam", "online_local"];
        foreach (string provider in providers)
        {
            Log.Clear();
            using SubsystemManager subsystems = new SubsystemManager();
            using PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
            linked.AddTo(host);
            PluginLoadReport report = new PluginLoadReport();
            host.Load(["matchmaking", "lobby", provider], report); // listed dependents first
            Assert.Empty(report.Refused);
            Assert.Equal([provider, "lobby", "matchmaking"], report.Loaded);
            host.Unload();
            Assert.Equal(6, Log.Count);
            Assert.Equal("unload:matchmaking:Engine", Log[3]);
            Assert.Equal("unload:lobby:Engine", Log[4]);
            Assert.Equal($"unload:{provider}:Engine", Log[5]);
        }

        Log.Clear();
    }

    [Fact]
    public void ASlotDependentWithNoProviderOrARefusedOneIsRefusedAndSoAreItsDependents()
    {
        Linked linked = new Linked();
        AddStandardPlugins(linked);
        AddSlotDependents(linked);
        {
            Log.Clear();
            using SubsystemManager subsystems = new SubsystemManager();
            using PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
            linked.AddTo(host);
            PluginLoadReport report = new PluginLoadReport();
            host.Load(["lobby", "matchmaking", "alpha"], report);
            Assert.Equal(["alpha"], report.Loaded);
            Assert.True(RefusedWith(report, "lobby",
                "needs a provider of 'online.backend', and none is enabled"));
            Assert.True(RefusedWith(report, "matchmaking", "needs 'lobby', which was refused"));
            Assert.Equal(["load:alpha:Engine"], Log);
            host.Unload();
        }

        {
            Log.Clear();
            using SubsystemManager subsystems = new SubsystemManager();
            using PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
            linked.AddTo(host);
            PluginLoadReport report = new PluginLoadReport();
            host.Load(["online_old", "lobby"], report);
            Assert.Empty(report.Loaded);
            Assert.True(RefusedWith(report, "online_old", "needs engine 0.0"));
            Assert.True(RefusedWith(report, "lobby",
                "needs a provider of 'online.backend'; 'online_old' provides it and was refused"));
            Assert.Empty(Log);
            host.Unload();
        }

        Log.Clear();
    }

    [Fact]
    public void RefusedBeforeAnythingLoadsUnknownWrongEngineCycleImpostor()
    {
        Log.Clear();

        using SubsystemManager subsystems = new SubsystemManager();
        Linked linked = new Linked();
        AddStandardPlugins(linked);

        using PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
        linked.AddTo(host);

        PluginLoadReport report = new PluginLoadReport();
        host.Load(["nowhere", "old", "loop_a", "loop_b", "impostor"], report);

        Assert.Empty(report.Loaded);
        Assert.True(RefusedWith(report, "nowhere", "is not in this build"));
        Assert.True(RefusedWith(report, "old", "needs engine 0.0; this engine is 0.1.0"));
        Assert.True(RefusedWith(report, "loop_a", "dependency cycle"));
        Assert.True(RefusedWith(report, "loop_b", "dependency cycle"));
        Assert.True(RefusedWith(report, "impostor", "is not this plugin's"));
        Assert.Empty(Log);
    }

    [Fact]
    public void APartTheManifestListsButTheBuildLacksIsRefusedForTheRolesThatLoadIt()
    {
        Linked linked = new Linked();

        // Lists a Pipeline part but compiles in only its Engine part, as a player build would.
        linked.Add("alpha", [PluginPartKind.Engine, PluginPartKind.Pipeline],
            [Linked.Logged("alpha", PluginPartKind.Engine)]);

        {
            Log.Clear();
            using SubsystemManager subsystems = new SubsystemManager();
            using PluginHost player = new PluginHost(subsystems, HostRole.Player, "0.1.0");
            linked.AddTo(player);

            PluginLoadReport report = new PluginLoadReport();
            player.Load(["alpha"], report);
            Assert.Single(report.Loaded);
            player.Unload();
        }

        {
            Log.Clear();
            using SubsystemManager subsystems = new SubsystemManager();
            using PluginHost cook = new PluginHost(subsystems, HostRole.Cook, "0.1.0");
            linked.AddTo(cook);

            PluginLoadReport report = new PluginLoadReport();
            cook.Load(["alpha"], report);
            Assert.True(RefusedWith(report, "alpha", "its Pipeline part is not in this build"));
            Assert.Empty(Log);
        }

        Log.Clear();
    }

    [Fact]
    public void ADormantPluginRegistersNothingALoadedOnesRegistrationsAreReversedOnUnload()
    {
        Log.Clear();
        _ = GlobalSerializableRegistry.Current.Unregister(HostProbeSettings.StableTypeId);
        Assert.False(GlobalSerializableRegistry.Current.IsRegistered(
            HostProbeSettings.StableTypeId));

        using SubsystemManager subsystems = new SubsystemManager();
        Linked linked = new Linked();
        AddStandardPlugins(linked);

        {
            using PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
            linked.AddTo(host);

            PluginLoadReport report = new PluginLoadReport();
            host.Load(["alpha"], report);
            Assert.Single(report.Loaded);

            // The registrar is compiled in but not enabled: nothing of it ran.
            Assert.False(GlobalSerializableRegistry.Current.IsRegistered(
                HostProbeSettings.StableTypeId));
            Assert.False(subsystems.HasSubsystem<HostProbeSubsystem>());
        }

        {
            using PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
            linked.AddTo(host);

            PluginLoadReport report = new PluginLoadReport();
            host.Load(["registrar"], report);
            Assert.Single(report.Loaded);
            Assert.True(GlobalSerializableRegistry.Current.IsRegistered(
                HostProbeSettings.StableTypeId));
            Assert.True(subsystems.HasSubsystem<HostProbeSubsystem>());

            host.Unload();

            // Reversed by the recording, and removed by its unload.
            Assert.False(GlobalSerializableRegistry.Current.IsRegistered(
                HostProbeSettings.StableTypeId));
            Assert.False(subsystems.HasSubsystem<HostProbeSubsystem>());
        }

        Log.Clear();
    }

    /// The host says which loaded plugin registered a type (what a script's facade belongs to),
    /// lists a plugin's types, and knows none once it unloads; the engine's types belong to no
    /// plugin.
    [Fact]
    public void ATypesOwnerIsThePluginWhoseLoadRegisteredIt()
    {
        Log.Clear();
        _ = GlobalSerializableRegistry.Current.Unregister(HostProbeSettings.StableTypeId);

        using SubsystemManager subsystems = new SubsystemManager();
        Linked linked = new Linked();
        AddStandardPlugins(linked);

        using PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
        linked.AddTo(host);

        PluginLoadReport report = new PluginLoadReport();
        host.Load(["alpha", "registrar"], report);
        Assert.Equal(2, report.Loaded.Count);

        Assert.Equal("registrar", host.OwnerOf(HostProbeSettings.StableTypeId));
        Assert.Equal(string.Empty, host.OwnerOf(PluginManifest.StableTypeId)); // the engine's

        List<ulong> types = [];
        host.TypesOf("registrar", types);
        Assert.Equal([HostProbeSettings.StableTypeId], types);

        types.Clear();
        host.TypesOf("alpha", types);
        Assert.Empty(types); // alpha registered nothing

        Assert.Equal(2, host.Loaded.Count);
        Assert.True(host.IsLoaded("registrar"));
        Assert.True(host.IsLoaded("alpha"));

        host.Unload();
        Assert.Equal(string.Empty, host.OwnerOf(HostProbeSettings.StableTypeId));
        host.TypesOf("registrar", types);
        Assert.Empty(types);
        Assert.Empty(host.Loaded);

        Log.Clear();
    }

    [Fact]
    public void APluginListedTwiceLoadsOnceAndAManifestThatDoesNotReadIsInternal()
    {
        Log.Clear();

        using SubsystemManager subsystems = new SubsystemManager();
        Linked linked = new Linked();
        AddStandardPlugins(linked);

        using PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
        linked.AddTo(host);

        Assert.True(host.Knows("alpha"));
        Assert.False(host.Knows("nowhere"));

        PluginLoadReport report = new PluginLoadReport();
        host.Load(["alpha", "alpha"], report);
        Assert.Equal(["alpha"], report.Loaded);
        Assert.Equal(["load:alpha:Engine"], Log);

        host.Unload();
        Assert.Equal(ErrorCode.Internal,
            host.AddLinked("<root>not a manifest", ReadOnlySpan<PluginPart>.Empty).Error);

        Log.Clear();
    }

    [Fact]
    public void APartFindsTheServicesItsHostProvidesByTypeAndNullForTheRest()
    {
        using SubsystemManager subsystems = new SubsystemManager();
        Linked linked = new Linked();
        linked.Add("service_user", [PluginPartKind.Engine], [new ServiceUserPart()]);

        ClockService clock = new ClockService();
        ClockService replacement = new ClockService();

        using PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
        linked.AddTo(host);

        Assert.True(host.Provide(clock));
        Assert.True(host.Provide(replacement)); // one per type: this one replaces the first

        PluginLoadReport report = new PluginLoadReport();
        host.Load(["service_user"], report);
        Assert.Single(report.Loaded);
        Assert.Equal(0, clock.Ticks);
        Assert.Equal(1, replacement.Ticks);
        Assert.False(ServiceUserPart.SawAbsent);

        // Loaded plugins read the table: it is fixed now.
        Assert.False(host.Provide(clock));

        host.Unload();
    }

    [Fact]
    public void TheRolesPartTable()
    {
        for (int r = 0; r < HostRoles.Count; r++)
        {
            Assert.True(((HostRole)r).Loads(PluginPartKind.Engine));
        }

        Assert.False(HostRole.Player.Loads(PluginPartKind.Pipeline));
        Assert.True(HostRole.Cook.Loads(PluginPartKind.Pipeline));
        Assert.False(HostRole.Cook.Loads(PluginPartKind.Tooling));
        Assert.True(HostRole.Mcp.Loads(PluginPartKind.Tooling));
        Assert.True(HostRole.Export.Loads(PluginPartKind.Tooling));
        Assert.False(HostRole.Mcp.Loads(PluginPartKind.Editor));
        Assert.False(HostRole.Export.Loads(PluginPartKind.Editor));
        Assert.True(HostRole.Editor.Loads(PluginPartKind.Editor));
    }

    /// The platform tag this build reports, which must be one the manifests name.
    [Fact]
    public void TheHostPlatformIsOneOfTheExportTags()
    {
        string[] tags = ["Win64", "macOS", "Web", "Android64", "Linux64"];
        Assert.Contains(PluginHost.HostPlatform, tags);

        // An empty platform is the one the host runs on.
        using SubsystemManager subsystems = new SubsystemManager();
        using PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
        Assert.Equal(PluginHost.HostPlatform, host.Platform);
    }

    /// alpha (all four parts) &lt;- beta (Engine) &lt;- gamma (Engine, Pipeline); two online
    /// backends for one slot; one built for an older engine; a dependency cycle; an impostor whose
    /// part is another plugin's; the registrar.
    private static void AddStandardPlugins(Linked linked)
    {
        PluginPartKind[] all =
        [
            PluginPartKind.Engine, PluginPartKind.Pipeline, PluginPartKind.Tooling,
            PluginPartKind.Editor,
        ];

        PluginPartKind[] engine = [PluginPartKind.Engine];
        PluginPartKind[] enginePipeline = [PluginPartKind.Engine, PluginPartKind.Pipeline];

        PluginPart alphaEngine = Linked.Logged("alpha", PluginPartKind.Engine);
        linked.Add("alpha", all,
            [
                alphaEngine, Linked.Logged("alpha", PluginPartKind.Pipeline),
                Linked.Logged("alpha", PluginPartKind.Tooling),
                Linked.Logged("alpha", PluginPartKind.Editor),
            ]);

        linked.Add("beta", engine, [Linked.Logged("beta", PluginPartKind.Engine)],
            dependsOn: "alpha");
        linked.Add("gamma", enginePipeline,
            [
                Linked.Logged("gamma", PluginPartKind.Engine),
                Linked.Logged("gamma", PluginPartKind.Pipeline),
            ],
            dependsOn: "beta");

        linked.Add("online_local", engine, [Linked.Logged("online_local", PluginPartKind.Engine)],
            provides: "online.backend");
        linked.Add("online_steam", engine, [Linked.Logged("online_steam", PluginPartKind.Engine)],
            provides: "online.backend");

        linked.Add("old", engine, [Linked.Logged("old", PluginPartKind.Engine)],
            engineVersion: "0.0");

        linked.Add("loop_a", engine, [Linked.Logged("loop_a", PluginPartKind.Engine)],
            dependsOn: "loop_b");
        linked.Add("loop_b", engine, [Linked.Logged("loop_b", PluginPartKind.Engine)],
            dependsOn: "loop_a");

        linked.Add("impostor", engine, [alphaEngine]);
        linked.Add("registrar", engine, [new RegistrarPart()]);
    }

    private static bool RefusedWith(PluginLoadReport report, string id, string reason)
    {
        PluginRefusal? refusal = report.FindRefusal(id);
        return refusal is not null
            && refusal.Reason.Contains(reason, StringComparison.Ordinal);
    }

    /// The parts compiled into the test, and the manifests their plugins carry.
    private sealed class Linked
    {
        public List<string> Manifests { get; } = [];

        public List<List<PluginPart>> Sets { get; } = [];

        /// A plugin of <paramref name="id"/> whose manifest lists <paramref name="kinds"/>,
        /// compiled in with <paramref name="parts"/>.
        public void Add(string id, PluginPartKind[] kinds, PluginPart[] parts,
            string dependsOn = "", string dependsOnVersion = "0.1", string provides = "",
            string version = "0.1.0", string engineVersion = "0.1", string[]? platforms = null,
            string dependsOnSlot = "")
        {
            PluginManifest manifest = new PluginManifest
            {
                Id = id,
                Name = id,
                Version = version,
                EngineVersion = engineVersion,
            };

            if (dependsOn.Length != 0)
            {
                manifest.DependsOn.Add(new PluginDependency
                {
                    Id = dependsOn,
                    Version = dependsOnVersion,
                });
            }

            if (dependsOnSlot.Length != 0)
            {
                manifest.DependsOn.Add(new PluginDependency { Slot = dependsOnSlot });
            }

            if (provides.Length != 0)
            {
                manifest.Provides.Add(provides);
            }

            foreach (PluginPartKind kind in kinds)
            {
                manifest.Parts.Add(new PluginManifestPart { Kind = kind.ToString() });
            }

            foreach (string platform in platforms ?? EveryPlatform)
            {
                manifest.Platforms.Add(new PluginPlatform { Platform = platform });
            }

            Result<string> xml = manifest.Write();
            Assert.True(xml.IsOk);
            Manifests.Add(xml.Value);
            Sets.Add([.. parts]);
        }

        /// A logged part, kept with the set.
        public static PluginPart Logged(string id, PluginPartKind kind) =>
            new LoggedPart(id, kind);

        public void AddTo(PluginHost host)
        {
            for (int i = 0; i < Manifests.Count; i++)
            {
                Assert.True(host.AddLinked(Manifests[i], Sets[i].ToArray()).IsOk);
            }
        }
    }
}
