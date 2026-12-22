using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Core;
using Xunit;

namespace Diligent.Engine.Behavior.Tests;

/// A class described from itself: its kind, its properties with their defaults and how each shows,
/// by the name it is registered under, made again when the registry changes.
public sealed class ClassCatalogTests
{
    [Fact]
    public void AClassIsDescribedFromAFreshInstance()
    {
        BehaviorRegistry registry = new BehaviorRegistry();
        registry.Register<CatalogLamp>("Lantern.Lamp");
        BehaviorClassCatalog catalog = new BehaviorClassCatalog(registry);

        BehaviorClass? lamp = catalog.Find("Lantern.Lamp");
        Assert.NotNull(lamp);
        Assert.Equal("Lantern.Lamp", lamp!.ClassName);
        Assert.Equal(BehaviorKind.Entity, lamp.Kind);
        Assert.Equal("Behavior Lamp", lamp.ProfileName);

        // A field's default and what its attributes say; a property bound in code shows plainly.
        BehaviorPropertyDescriptor? brightness = lamp.FindProperty("brightness");
        Assert.NotNull(brightness);
        Assert.Equal(BehaviorValueKind.Float, brightness!.Kind);
        Assert.Equal(0.75f, brightness.Default.AsFloat());
        Assert.Equal("How bright it burns", brightness.Description);
        Assert.True(brightness.Display.HasRange);
        Assert.Equal(2.0f, brightness.Display.Max);
        BehaviorPropertyDescriptor? flicker = lamp.FindProperty("flicker");
        Assert.NotNull(flicker);
        Assert.True(flicker!.Default.AsBool());
        Assert.False(flicker.Display.HasRange);

        // Asked again, the same description; no class of that name, none.
        Assert.Same(lamp, catalog.Find("Lantern.Lamp"));
        Assert.Null(catalog.Find("Lamp"));
        Assert.Null(catalog.Find(string.Empty));
    }

    [Fact]
    public void ARegistryThatChangedDescribesItsClassesAgain()
    {
        BehaviorRegistry registry = new BehaviorRegistry();
        ulong source = registry.BeginSource();
        registry.Register<CatalogLamp>("Lantern.Lamp", source);
        BehaviorClassCatalog catalog = new BehaviorClassCatalog(registry);
        BehaviorClass? before = catalog.Find("Lantern.Lamp");
        Assert.NotNull(before);

        // A rebuild: the old classes taken out and registered again.
        Assert.Equal(1, registry.Forget(source));
        Assert.Null(catalog.Find("Lantern.Lamp"));
        registry.Register<CatalogLamp>("Lantern.Lamp");
        BehaviorClass? after = catalog.Find("Lantern.Lamp");
        Assert.NotNull(after);
        Assert.NotSame(before, after);
    }
}

/// A lamp with a tunable field and one bound in code.
public sealed class CatalogLamp : EntityBehavior
{
    [BehaviorProperty, Description("How bright it burns"), Range(0.0f, 2.0f)]
    private float m_brightness = 0.75f;

    private bool m_flicker = true;

    public CatalogLamp()
    {
        Properties.Bind("flicker", () => m_flicker, value => m_flicker = value);
    }

    public float Brightness => m_brightness;
}
