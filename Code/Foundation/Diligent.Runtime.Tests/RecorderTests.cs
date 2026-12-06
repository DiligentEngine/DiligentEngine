using Diligent.Core.Serialization;
using Xunit;

namespace Diligent.Runtime.Tests;

/// The extension point that lets a layer ABOVE Runtime have its registrations reversed by the
/// same unload.
///
/// The recorder here is over a stand-in table rather than a scene manager's contribution table;
/// the contract being tested is the host's, not the table's.
[Collection("Runtime")]
public class RecorderTests
{
    [Fact]
    public void ARecordersRegistrationsAreReversedOnUnload()
    {
        using SubsystemManager context = new SubsystemManager();
        FakeContributionRecorder recorder = new FakeContributionRecorder();

        // Something the layer owned BEFORE any plugin, which must survive.
        recorder.Contribute(1000);

        using PluginLoader host = new PluginLoader();
        host.AddRecorder(recorder);

        ContributingPart plugin = new ContributingPart(recorder, 2000);
        host.AddPart(plugin, new PluginContext(HostRole.Player, context, plugin.PluginId));

        // Armed for exactly the duration of its load.
        Assert.Equal(1, recorder.ArmCount);
        Assert.Equal(1, recorder.DisarmCount);
        Assert.Contains(2000UL, recorder.Contributions); // the plugin contributed
        Assert.Contains(1000UL, recorder.Contributions);

        host.UnloadAll();
        Assert.DoesNotContain(2000UL, recorder.Contributions); // the unload took it back
        Assert.Contains(1000UL, recorder.Contributions); // without touching what it did not add
    }

    /// Contributing something the layer already holds is not this plugin's to reverse.
    [Fact]
    public void ARecorderDoesNotReverseWhatAnotherPartyOwns()
    {
        using SubsystemManager context = new SubsystemManager();
        FakeContributionRecorder recorder = new FakeContributionRecorder();
        recorder.Contribute(3000);

        using PluginLoader host = new PluginLoader();
        host.AddRecorder(recorder);
        host.AddPart(new ContributingPart(recorder, 3000),
            new PluginContext(HostRole.Player, context, "contributor"));
        host.UnloadAll();

        // The plugin re-registered what was already there, so it owns none of it.
        Assert.Contains(3000UL, recorder.Contributions);
    }

    /// A recorder is disarmed between plugins, or the second plugin's contributions get
    /// attributed to the first and reversed with it.
    [Fact]
    public void RecordingDoesNotLeakBetweenPlugins()
    {
        using SubsystemManager context = new SubsystemManager();
        FakeContributionRecorder recorder = new FakeContributionRecorder();

        using PluginLoader host = new PluginLoader();
        host.AddRecorder(recorder);
        host.AddPart(new ContributingPart(recorder, 4000),
            new PluginContext(HostRole.Player, context, "contributor"));
        host.AddPart(new ContributingPart(recorder, 5000),
            new PluginContext(HostRole.Player, context, "contributor"));

        Assert.Equal(2, recorder.ArmCount);
        Assert.Equal(2, recorder.DisarmCount);
        Assert.Equal(2, recorder.Contributions.Count);

        host.UnloadAll();
        Assert.Empty(recorder.Contributions); // each plugin took back exactly its own
    }

    /// A recorder added after a plugin loaded never saw that plugin, so its unload cannot reverse
    /// anything through it. Recorded here because it is a real footgun.
    [Fact]
    public void ARecorderAddedTooLateRecordsNothing()
    {
        using SubsystemManager context = new SubsystemManager();
        FakeContributionRecorder recorder = new FakeContributionRecorder();

        using PluginLoader host = new PluginLoader();
        ContributingPart plugin = new ContributingPart(recorder, 6000);
        host.AddPart(plugin, new PluginContext(HostRole.Player, context, plugin.PluginId));

        host.AddRecorder(recorder); // Too late.
        Assert.Equal(0, recorder.ArmCount);

        host.UnloadAll();
        Assert.Contains(6000UL, recorder.Contributions); // nothing recorded it, nothing reverses
    }

    /// The observer records only what the PLUGIN inserted.
    ///
    /// A snapshot either side of a load cannot tell who added an id: anything else that
    /// registered while it ran would be attributed to the plugin and torn out with it.
    [Fact]
    public void RegistrationsMadeByOthersAreNotAttributedToThePlugin()
    {
        using SubsystemManager context = new SubsystemManager();
        GlobalSerializableRegistry.Current.Clear();

        try
        {
            using PluginLoader host = new PluginLoader();

            // A part whose load causes a THIRD party to register as a side effect, which is what
            // a snapshot cannot distinguish from the plugin registering it itself.
            TestPart plugin = new TestPart("registrar") { RegistersASerializable = true };
            host.AddPart(plugin, new PluginContext(HostRole.Player, context, plugin.PluginId));

            // Registered after its load returned, by someone else.
            GlobalSerializableRegistry.Current.Register(HostOwnedType.StableTypeId,
                () => new HostOwnedType());

            host.UnloadAll();

            // Not the plugin's, so not reversed.
            Assert.True(GlobalSerializableRegistry.Current.IsRegistered(
                HostOwnedType.StableTypeId));
            Assert.False(GlobalSerializableRegistry.Current.IsRegistered(
                PluginOwnedType.StableTypeId));
        }
        finally
        {
            GlobalSerializableRegistry.Current.Clear();
        }
    }
}
