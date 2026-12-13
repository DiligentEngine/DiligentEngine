using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Xunit;

namespace Diligent.Runtime.Tests;

/// The plugin loader, and specifically getting a part back OUT.
[Collection("Runtime")]
public class PluginLoaderTests
{
    [Fact]
    public void AddingAPluginLoadsItIntoTheContext()
    {
        using SubsystemManager context = new SubsystemManager();
        Trace.Clear();

        TestPart plugin = new TestPart("alpha");
        using PluginLoader host = new PluginLoader();
        host.AddPart(plugin,
            new PluginContext(HostRole.Player, context, plugin.PluginId));

        Assert.Equal(1, host.Count);
        Assert.True(Trace.Has("alpha.load"));
        Assert.True(context.HasSubsystem<Recording>()); // the plugin registered its subsystem

        host.UnloadAll();
        Assert.Equal(0, host.Count);
        Assert.True(Trace.Has("alpha.unload"));
        Assert.False(context.HasSubsystem<Recording>()); // and took it back out
    }

    /// Plugins come down in reverse load order, so one built on another goes first.
    [Fact]
    public void PluginsUnloadInReverseOrder()
    {
        using SubsystemManager context = new SubsystemManager();
        Trace.Clear();

        TestPart first = new TestPart("first") { RegistersASubsystem = false };
        TestPart second = new TestPart("second") { RegistersASubsystem = false };

        using PluginLoader host = new PluginLoader();
        host.AddPart(first, new PluginContext(HostRole.Player, context, first.PluginId));
        host.AddPart(second, new PluginContext(HostRole.Player, context, second.PluginId));
        Assert.True(Trace.Before("first.load", "second.load"));

        host.UnloadAll();
        Assert.True(Trace.Before("second.unload", "first.unload")); // reverse
    }

    /// The reason the host records anything at all.
    ///
    /// A plugin that is no longer enabled must leave no type of its constructible: the loader
    /// takes the registration back without the part having to declare it.
    [Fact]
    public void APluginsRegistrationsAreTakenBackOnUnload()
    {
        using SubsystemManager context = new SubsystemManager();
        Trace.Clear();
        GlobalSerializableRegistry.Current.Clear();

        try
        {
            // Something the HOST registered, which must survive the plugin coming and going.
            GlobalSerializableRegistry.Current.Register(HostOwnedType.StableTypeId,
                () => new HostOwnedType());
            Assert.Equal(1, GlobalSerializableRegistry.Current.Count);

            TestPart plugin = new TestPart("registrar") { RegistersASerializable = true };
            using PluginLoader host = new PluginLoader();
            host.AddPart(plugin, new PluginContext(HostRole.Player, context, plugin.PluginId));

            // The plugin added its type.
            Assert.True(GlobalSerializableRegistry.Current.IsRegistered(
                PluginOwnedType.StableTypeId));
            Assert.Equal(2, GlobalSerializableRegistry.Current.Count);

            host.UnloadAll();

            // The plugin's registration went with it, and the host's did not.
            Assert.False(GlobalSerializableRegistry.Current.IsRegistered(
                PluginOwnedType.StableTypeId));
            Assert.True(GlobalSerializableRegistry.Current.IsRegistered(
                HostOwnedType.StableTypeId));
            Assert.Equal(1, GlobalSerializableRegistry.Current.Count);
        }
        finally
        {
            GlobalSerializableRegistry.Current.Clear();
        }
    }

    /// The reflect catalog is observed the same way, and for the same reason: the MCP reflection
    /// tools and an inspector read it, so a tool still describing a disabled plugin's types is
    /// telling an agent about a surface the host no longer has.
    ///
    /// THE COMPOSITION DOES NOT BOOK THIS. A plugin's domain registers its catalog inside the
    /// part's own Load, which is the window the loader observes, so there is one mechanism for
    /// the job rather than two.
    [Fact]
    public void APluginsTypeDESCRIPTIONSAreTakenBackOnUnloadToo()
    {
        using SubsystemManager context = new SubsystemManager();
        Trace.Clear();

        // Something the HOST described, which must survive the plugin coming and going.
        GlobalTypeCatalog.Current.Add(new TypeDescriptor("HostDescribed", "Host.Probe", null,
            [], [], []));
        int before = GlobalTypeCatalog.Current.Count;

        TestPart plugin = new TestPart("describer") { DescribesAType = true };
        using PluginLoader host = new PluginLoader();
        host.AddPart(plugin, new PluginContext(HostRole.Player, context, plugin.PluginId));

        Assert.NotNull(GlobalTypeCatalog.Current.Find(TestPart.DescribedTypeName));
        Assert.Equal(before + 1, GlobalTypeCatalog.Current.Count);

        host.UnloadAll();

        Assert.Null(GlobalTypeCatalog.Current.Find(TestPart.DescribedTypeName));
        Assert.NotNull(GlobalTypeCatalog.Current.Find("Host.Probe.HostDescribed"));
        Assert.Equal(before, GlobalTypeCatalog.Current.Count);

        // And the host's description stays for the next case to find, since the catalog is
        // process wide and has no Clear: what this suite adds, it names apart.
        _ = GlobalTypeCatalog.Current.Remove("Host.Probe.HostDescribed");
    }

    /// A plugin that registers nothing takes nothing away, which is the case that would otherwise
    /// quietly unregister a type someone else owns.
    [Fact]
    public void APluginThatRegistersNothingRemovesNothing()
    {
        using SubsystemManager context = new SubsystemManager();
        Trace.Clear();
        GlobalSerializableRegistry.Current.Clear();

        try
        {
            GlobalSerializableRegistry.Current.Register(HostOwnedType.StableTypeId,
                () => new HostOwnedType());
            GlobalSerializableRegistry.Current.Register(PluginOwnedType.StableTypeId,
                () => new PluginOwnedType());

            TestPart plugin = new TestPart("quiet");
            using PluginLoader host = new PluginLoader();
            host.AddPart(plugin, new PluginContext(HostRole.Player, context, plugin.PluginId));
            host.UnloadAll();

            Assert.Equal(2, GlobalSerializableRegistry.Current.Count); // both untouched
            Assert.True(GlobalSerializableRegistry.Current.IsRegistered(
                PluginOwnedType.StableTypeId));
        }
        finally
        {
            GlobalSerializableRegistry.Current.Clear();
        }
    }

    /// Re-registering a type the host already had is NOT the plugin's to take away: the observer
    /// fires only on a real insert, so a type that was already there was never recorded.
    [Fact]
    public void ReRegisteringAnExistingTypeDoesNotClaimIt()
    {
        using SubsystemManager context = new SubsystemManager();
        Trace.Clear();
        GlobalSerializableRegistry.Current.Clear();

        try
        {
            GlobalSerializableRegistry.Current.Register(PluginOwnedType.StableTypeId,
                () => new PluginOwnedType());

            // Registers the SAME id the host already had.
            TestPart plugin = new TestPart("overrider") { RegistersASerializable = true };
            using PluginLoader host = new PluginLoader();
            host.AddPart(plugin, new PluginContext(HostRole.Player, context, plugin.PluginId));
            host.UnloadAll();

            // It was already registered before the plugin, so it stays.
            Assert.True(GlobalSerializableRegistry.Current.IsRegistered(
                PluginOwnedType.StableTypeId));
        }
        finally
        {
            GlobalSerializableRegistry.Current.Clear();
        }
    }
}
