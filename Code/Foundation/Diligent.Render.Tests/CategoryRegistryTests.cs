namespace Diligent.Render.Tests;

using Xunit;

/// The category registry.
public sealed class CategoryRegistryTests
{
    /// The built ins are registered at their WELL KNOWN ids, which is what keeps the constants
    /// beside them true.
    [Fact]
    public void TheBuiltInsSitAtTheirConstants()
    {
        CategoryRegistry registry = new CategoryRegistry();

        Assert.Equal(RenderCategories.BuiltinCount, registry.Count);
        Assert.Equal("Opaque", registry.Name(RenderCategories.Opaque));
        Assert.Equal("Transparent", registry.Name(RenderCategories.Transparent));
        Assert.Equal("WorldUI", registry.Name(RenderCategories.WorldUI));
        Assert.Equal("Distortion", registry.Name(RenderCategories.Distortion));
    }

    [Fact]
    public void EachBuiltInCarriesItsSortAndPass()
    {
        CategoryRegistry registry = new CategoryRegistry();

        Assert.Equal(SortMode.FrontToBack, registry.Sort(RenderCategories.Opaque));
        Assert.Equal(PassAffinity.Opaque, registry.Affinity(RenderCategories.Opaque));

        Assert.Equal(SortMode.BackToFront, registry.Sort(RenderCategories.Transparent));
        Assert.Equal(PassAffinity.Blended, registry.Affinity(RenderCategories.Transparent));

        // A light is a shading input rather than something drawn.
        Assert.Equal(PassAffinity.None, registry.Affinity(RenderCategories.Light));
        Assert.Equal(PassAffinity.None, registry.Affinity(RenderCategories.Sky));

        Assert.Equal(PassAffinity.PostTonemap, registry.Affinity(RenderCategories.WorldUI));

        // Distortion is drawn back to front, as the blended work is, into a pass of its own.
        Assert.Equal(SortMode.BackToFront, registry.Sort(RenderCategories.Distortion));
        Assert.Equal(PassAffinity.Distortion, registry.Affinity(RenderCategories.Distortion));
    }

    /// An extension registers a category of its own without editing anything here.
    [Fact]
    public void AnExtensionCanRegisterItsOwn()
    {
        CategoryRegistry registry = new CategoryRegistry();

        ushort id = registry.Register("Ribbons", SortMode.BackToFront, PassAffinity.Blended);
        Assert.Equal(RenderCategories.BuiltinCount, id);
        Assert.Equal(RenderCategories.BuiltinCount + 1, registry.Count);
        Assert.Equal(SortMode.BackToFront, registry.Sort(id));
        Assert.Equal("Ribbons", registry.Name(id));
    }

    /// Registration is IDEMPOTENT by name, so two subsystems asking for the same category get the
    /// same id rather than two that sort apart.
    [Fact]
    public void RegisteringAKnownNameAnswersItsId()
    {
        CategoryRegistry registry = new CategoryRegistry();

        ushort first = registry.Register("Ribbons", SortMode.BackToFront, PassAffinity.Blended);
        ushort second = registry.Register("Ribbons", SortMode.FrontToBack, PassAffinity.Opaque);

        Assert.Equal(first, second);
        Assert.Equal(RenderCategories.BuiltinCount + 1, registry.Count);
        Assert.Equal(SortMode.BackToFront, registry.Sort(first));
    }

    /// An unknown category answers the safe defaults rather than reading past the table.
    [Fact]
    public void AnUnknownCategoryAnswersSafely()
    {
        CategoryRegistry registry = new CategoryRegistry();
        ushort unknown = RenderCategories.MaxCategories - 1;

        Assert.Equal(SortMode.FrontToBack, registry.Sort(unknown));
        Assert.Equal(PassAffinity.None, registry.Affinity(unknown));
        Assert.Empty(registry.Name(unknown));
    }

    /// A full table REFUSES rather than overflowing.
    [Fact]
    public void AFullRegistryRefuses()
    {
        CategoryRegistry registry = new CategoryRegistry();

        // The Beef scoped each name to the enclosing method, since the registry borrowed it. A C#
        // string reference carries its own lifetime, so the loop can simply make them.
        for (int i = registry.Count; i < RenderCategories.MaxCategories; i++)
        {
            _ = registry.Register($"Extra{i}", SortMode.FrontToBack, PassAffinity.None);
        }

        Assert.Equal(RenderCategories.MaxCategories, registry.Count);
        Assert.Equal(RenderCategories.MaxCategories,
            registry.Register("OneTooMany", SortMode.FrontToBack, PassAffinity.None));
    }

    /// The shared registry is ONE instance: two copies would disagree about the ids, which sorts a
    /// draw into the wrong pass rather than failing.
    [Fact]
    public void TheSharedRegistryIsShared()
    {
        Assert.Same(CategoryRegistry.Instance, CategoryRegistry.Instance);
        Assert.Equal("Opaque", CategoryRegistry.Instance.Name(RenderCategories.Opaque));
    }
}
