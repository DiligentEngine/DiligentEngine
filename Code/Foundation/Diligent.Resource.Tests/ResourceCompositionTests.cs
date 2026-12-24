using System;
using System.Collections.Generic;
using Diligent.Content;
using Xunit;

namespace Diligent.Resource.Tests;

/// Resource composition: a module's factory descriptions, the services a gated factory asks for
/// by type, and the set that creates, holds and registers.
[Collection("Resource")]
public class ResourceCompositionTests
{
    private static int s_registered;

    private static readonly ResourceModule FakeModule = new ResourceModule(
        "fake",
        () => s_registered++,
        [
            ResourceFactoryDesc.ByDefault<PlainProduct, TestSource, PlainFactory>(),
            new ResourceFactoryDesc(typeof(GatedProduct), typeof(GatedProduct),
                typeof(FakeDevice),
                services => services.Service(typeof(FakeDevice)) is FakeDevice device
                    ? new GatedFactory(device)
                    : null),
        ]);

    [Fact]
    public void AModuleDescribesItsFactoriesProductCookedFormAndService()
    {
        Assert.Equal("fake", FakeModule.Id);
        Assert.Equal(2, FakeModule.Factories.Count);

        ResourceFactoryDesc plain = FakeModule.Factories[0];
        ResourceFactoryDesc gated = FakeModule.Factories[1];

        Assert.Equal(typeof(PlainProduct), plain.Product);
        Assert.Equal(typeof(TestSource), plain.Cooked);
        Assert.Null(plain.Service);
        Assert.Equal(typeof(GatedProduct), gated.Product);
        Assert.Equal(typeof(FakeDevice), gated.Service);

        // The descriptions agree with the factories they make.
        NoResourceServices none = new NoResourceServices();
        IResourceFactory? made = plain.Create(none);
        Assert.NotNull(made);
        Assert.Equal(ResourceManager.ProductTypeIdOf(plain.Product), made.ProductTypeId);
        Assert.Equal(plain.Cooked, made.CookedType);

        Assert.Null(gated.Create(none)); // no device, no factory

        // Type registration goes through the module.
        int before = s_registered;
        FakeModule.RegisterTypes();
        Assert.Equal(before + 1, s_registered);

        ResourceModule silent = new ResourceModule("silent", null, null);
        silent.RegisterTypes(); // a module with no registrar is fine
        Assert.Empty(silent.Factories);
    }

    [Fact]
    public void TheSetCreatesWhatTheServicesAllowReportsTheRestFillsTheGapLaterAndNeverDuplicates()
    {
        ResourceModule[] modules = [FakeModule];
        using ResourceFactorySet set = new ResourceFactorySet();

        // Headless: the gated factory is skipped and says which service it wanted.
        NoResourceServices none = new NoResourceServices();
        set.Create(modules, none);
        Assert.Equal(1, set.Count);
        Assert.True(set.Has(typeof(PlainProduct)));
        Assert.False(set.Has(typeof(GatedProduct)));
        Assert.Single(set.Skipped);
        Assert.Equal(typeof(GatedProduct), set.Skipped[0].Product);
        Assert.Equal(typeof(FakeDevice), set.Skipped[0].Service);

        // Still headless: nothing new, nothing duplicated, the skip still recorded once.
        set.Create(modules, none);
        Assert.Equal(1, set.Count);
        Assert.Single(set.Skipped);

        // The device arrives: the gap fills, the skip clears, the plain one is not made again.
        FakeDevice device = new FakeDevice();
        ResourceServiceTable services = new ResourceServiceTable();
        services.Add(typeof(FakeDevice), device);

        set.Create(modules, services);
        Assert.Equal(2, set.Count);
        Assert.Empty(set.Skipped);

        int seen = 0;
        foreach (IResourceFactory factory in set.Factories)
        {
            seen++;
            if (factory is GatedFactory gated)
            {
                Assert.Same(device, gated.Device);
            }
        }

        Assert.Equal(2, seen);

        // A table answers only what it was given; a null instance is not offered.
        services.Add(typeof(string), null);
        Assert.Null(services.Service(typeof(string)));
        Assert.Same(device, services.Service(typeof(FakeDevice)));
    }

    [Fact]
    public void RegisterHandsEveryCreatedFactoryToAManager()
    {
        // The Beef stood this up with a NULL database, since nothing here binds. A C# manager
        // refuses one, so it gets a real database it never reads.
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_composition");
        using ResourceManager manager = new ResourceManager(fixture.Database);

        ResourceModule[] modules = [FakeModule];
        using ResourceFactorySet set = new ResourceFactorySet();

        FakeDevice device = new FakeDevice();
        ResourceServiceTable services = new ResourceServiceTable();
        services.Add(typeof(FakeDevice), device);

        set.Create(modules, services);
        set.Register(manager);

        Assert.Equal(2, manager.FactoryCount);
        Assert.True(manager.HasFactory(ResourceManager.ProductTypeIdOf<PlainProduct>()));
        Assert.True(manager.HasFactory(ResourceManager.ProductTypeIdOf<GatedProduct>()));

        // A manager that outlives the set is handed them back out; one registered for the same
        // product by someone else is not this set's to take.
        PlainFactory other = new PlainFactory();
        set.Unregister(manager);
        Assert.Equal(0, manager.FactoryCount);

        manager.AddFactory(other);
        set.Unregister(manager);
        Assert.True(manager.HasFactory(ResourceManager.ProductTypeIdOf<PlainProduct>()));
    }

    /// A set disposed holding both factories and skipped descriptions.
    ///
    /// The Beef's version of this was about FIELD ORDER: its factories' teardown cleared the
    /// skipped list, fields go in reverse declaration order, and with the list declared second it
    /// was freed first, which trapped the editor on exit after any play-in-editor run. C# has no
    /// such order, so what is left to state is that the disposal itself is clean.
    [Fact]
    public void ASetDisposedHoldingFactoriesAndSkipsTearsDownCleanly()
    {
        ResourceModule[] modules = [FakeModule];
        ResourceFactorySet set = new ResourceFactorySet();
        set.Create(modules, new NoResourceServices());
        Assert.Equal(1, set.Count);
        Assert.Single(set.Skipped);

        set.Dispose();
        Assert.Equal(0, set.Count);
        Assert.Empty(set.Skipped);
    }

    /// A factory with an optional service (the material factory and the shader system) is not
    /// gated: it is made in every host, and given the service where there is one.
    [Fact]
    public void AFactoryWithAnOptionalServiceIsMadeInEveryHostGivenItWhereThereIsOne()
    {
        ResourceFactoryDesc optional = new ResourceFactoryDesc(typeof(PlainProduct),
            typeof(TestSource), null,
            services => new OptionalFactory(services.Service(typeof(FakeDevice)) as FakeDevice));

        Assert.Null(optional.Service); // not gated: never skipped
        Assert.Equal(typeof(PlainProduct), optional.Product);

        IResourceFactory? headless = optional.Create(new NoResourceServices());
        Assert.NotNull(headless);
        Assert.Null(((OptionalFactory)headless).Device);

        FakeDevice device = new FakeDevice();
        ResourceServiceTable services = new ResourceServiceTable();
        services.Add(typeof(FakeDevice), device);

        IResourceFactory? hosted = optional.Create(services);
        Assert.NotNull(hosted);
        Assert.Same(device, ((OptionalFactory)hosted).Device);
    }

    /// The inverse of Create for one module, as its plugin unloads: its factories released and its
    /// skips forgotten, so the set keeps nothing of the module's tables.
    [Fact]
    public void RemovingAModuleReleasesItsFactoriesAndForgetsWhatItSkipped()
    {
        ResourceModule[] modules = [FakeModule];
        using ResourceFactorySet set = new ResourceFactorySet();
        NoResourceServices none = new NoResourceServices();

        set.Create(modules, none);
        Assert.Equal(1, set.Count);

        // The gated factory, for want of the device.
        Assert.Single(set.Skipped);

        set.Remove(FakeModule);
        Assert.Equal(0, set.Count);
        Assert.False(set.Has(typeof(PlainProduct)));
        Assert.Empty(set.Skipped);

        // Created again, as when its plugin loads again.
        set.Create(modules, none);
        Assert.Equal(1, set.Count);
        Assert.True(set.Has(typeof(PlainProduct)));
    }

    /// Cooked, then every further form the factory reads beside it.
    [Fact]
    public void ForEachCookedVisitsTheCookedFormAndThenTheRest()
    {
        ResourceFactoryDesc desc = new ResourceFactoryDesc(typeof(PlainProduct),
            typeof(TestSource), null, _ => new PlainFactory())
        {
            AlsoCooked = [typeof(AuthoredRecord)],
        };

        List<Type> seen = [];
        desc.ForEachCooked(seen.Add);
        Assert.Equal([typeof(TestSource), typeof(AuthoredRecord)], seen);
    }

    internal sealed class PlainProduct
    {
    }

    internal sealed class GatedProduct
    {
    }

    /// The service a gated factory asks for: any type.
    private sealed class FakeDevice
    {
        public int Generation = 7;
    }

    private sealed class PlainFactory : IResourceFactory
    {
        public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<PlainProduct>();

        public Type CookedType => typeof(TestSource);

        public object? Create(ResourceManager manager, Instance instance) => null;
    }

    private sealed class GatedFactory : IResourceFactory
    {
        public GatedFactory(FakeDevice device) => Device = device;

        public FakeDevice Device { get; }

        public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<GatedProduct>();

        public Type CookedType => typeof(GatedProduct);

        public object? Create(ResourceManager manager, Instance instance) => null;
    }

    /// A factory that uses the device when the host has one and works without it.
    private sealed class OptionalFactory : IResourceFactory
    {
        public OptionalFactory(FakeDevice? device) => Device = device;

        public FakeDevice? Device { get; }

        public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<PlainProduct>();

        public Type CookedType => typeof(TestSource);

        public object? Create(ResourceManager manager, Instance instance) => null;
    }
}
