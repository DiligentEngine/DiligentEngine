using Diligent.Core.Reflection;
using Xunit;

namespace Diligent.Core.Tests.Reflection;

/// The type catalog: the table the descriptor generator fills.
///
/// It holds what the engine knows about its own types WITHOUT reflecting, because the player is
/// NativeAOT and the trimmer removes what no code names. Everything here is a plain string the
/// generator wrote at compile time.
public class TypeCatalogTests
{
    [Fact]
    public void ACatalogFindsATypeByFullNameAndByName()
    {
        TypeCatalog catalog = new TypeCatalog();
        catalog.Add(Describe("Widget", "Probe.Alpha"));
        catalog.Add(Describe("Widget", "Probe.Beta"));
        catalog.Add(Describe("Gadget", "Probe.Alpha"));

        Assert.Equal(3, catalog.Count);
        Assert.Equal(3, catalog.Types.Count);

        Assert.Equal("Probe.Beta", catalog.Find("Probe.Beta.Widget")?.Namespace);
        Assert.Null(catalog.Find("Probe.Gamma.Widget"));

        // An empty namespace takes the FIRST match, which is why the argument exists: a name
        // appearing in two namespaces needs it to pick one.
        Assert.Equal("Probe.Alpha", catalog.FindByName("Widget")?.Namespace);
        Assert.Equal("Probe.Beta", catalog.FindByName("Widget", "Probe.Beta")?.Namespace);
        Assert.Null(catalog.FindByName("Widget", "Probe.Gamma"));
        Assert.Null(catalog.FindByName("NoSuchType"));
    }

    /// A full name already held keeps the description it holds, as a registered type id does: a
    /// project whose RegisterAll runs twice changes nothing.
    [Fact]
    public void AddingAHeldFullNameAgainChangesNothing()
    {
        TypeCatalog catalog = new TypeCatalog();
        catalog.Add(Describe("Widget", "Probe", baseName: "First"));
        catalog.Add(Describe("Widget", "Probe", baseName: "Second"));

        Assert.Equal(1, catalog.Count);
        Assert.Equal("First", catalog.Find("Probe.Widget")?.BaseName);
    }

    /// A type in no namespace is named by itself, with no leading dot.
    [Fact]
    public void ATypeInNoNamespaceIsItsOwnFullName()
    {
        TypeCatalog catalog = new TypeCatalog();
        catalog.Add(Describe("Loose", string.Empty));

        Assert.Equal("Loose", catalog.Types[0].FullName);
        Assert.NotNull(catalog.Find("Loose"));
    }

    [Fact]
    public void ADescriptionCarriesItsMembersMethodsAndCases()
    {
        TypeDescriptor widget = new TypeDescriptor("Widget", "Probe", "Shape",
            [new MemberDescriptor("Width", "int")],
            [new MethodDescriptor("Resize", "void",
                [new MemberDescriptor("width", "int"), new MemberDescriptor("height", "int")])],
            []);

        Assert.Equal("Probe.Widget", widget.FullName);
        Assert.Equal("Shape", widget.BaseName);
        Assert.Equal("int", Assert.Single(widget.Properties).TypeName);

        MethodDescriptor resize = Assert.Single(widget.Methods);
        Assert.Equal("void", resize.Returns);
        Assert.Equal(2, resize.Parameters.Count);
        Assert.Equal("height", resize.Parameters[1].Name);

        // No cases, so not an enum: the tools report the key only when there is something to say.
        Assert.False(widget.IsEnum);
        Assert.Empty(widget.EnumValues);
    }

    [Fact]
    public void AnEnumDescriptionCarriesItsValues()
    {
        TypeDescriptor mode = new TypeDescriptor("Mode", "Probe", null, [], [],
            [new EnumValueDescriptor("Off", 0), new EnumValueDescriptor("Running", 7)]);

        Assert.True(mode.IsEnum);
        Assert.Equal(2, mode.EnumValues.Count);
        Assert.Equal(7, mode.EnumValues[1].Value);
    }

    private static TypeDescriptor Describe(string name, string namespaceName,
        string? baseName = null) =>
        new TypeDescriptor(name, namespaceName, baseName, [], [], []);
}
