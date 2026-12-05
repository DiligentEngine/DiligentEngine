using System;
using System.Reflection;
using Diligent.Core;
using Diligent.Scene;
using Xunit;

namespace Diligent.Core.Tests;

/// The reflection marks, applied to a probe and read back.
///
/// It has no Beef counterpart: the Beef's two tests here were for its own language (an
/// extension's attribute reaching the extended type) and for IReflectedList, and both went with
/// their subjects. This one exists because these attributes are a SURFACE that an editor and the
/// descriptor generator read, and nothing else in the suite would notice an AttributeUsage too
/// narrow for the sites the engine applies it to, or a property renamed out from under a reader.
public class ReflectionAttributeTests
{
    [Fact]
    public void TheMarksOnATypeReadBack()
    {
        Type probe = typeof(Probe);

        Assert.Equal("A Probe", probe.GetCustomAttribute<DisplayNameAttribute>()!.Name);
        Assert.Equal("What a probe is.", probe.GetCustomAttribute<DescriptionAttribute>()!.Text);
        Assert.Equal("Testing", probe.GetCustomAttribute<CategoryAttribute>()!.Name);
        Assert.Equal("editor", probe.GetCustomAttribute<TypeDomainAttribute>()!.Domain);
    }

    [Fact]
    public void TheMarksOnAFieldReadBack()
    {
        FieldInfo speed = typeof(Probe).GetField(nameof(Probe.Speed))!;

        RangeAttribute range = speed.GetCustomAttribute<RangeAttribute>()!;
        Assert.Equal(0.0f, range.Min);
        Assert.Equal(10.0f, range.Max);
        Assert.Equal(0.5f, range.Step);
        Assert.Equal("Speed", speed.GetCustomAttribute<DisplayNameAttribute>()!.Name);
        Assert.Equal("loop", speed.GetCustomAttribute<VisibleWhenAttribute>()!.Condition);

        // A step left out is nought, which the reader reads as "pick one".
        FieldInfo weight = typeof(Probe).GetField(nameof(Probe.Weight))!;
        Assert.Equal(0.0f, weight.GetCustomAttribute<RangeAttribute>()!.Step);

        FieldInfo tint = typeof(Probe).GetField(nameof(Probe.Tint))!;
        Assert.False(tint.GetCustomAttribute<AsColorAttribute>()!.ShowsAlpha);
        Assert.True(typeof(Probe).GetField(nameof(Probe.Glow))!
            .GetCustomAttribute<AsColorAttribute>()!.ShowsAlpha);

        Assert.NotNull(typeof(Probe).GetField(nameof(Probe.Cache))!
            .GetCustomAttribute<HiddenAttribute>());
        Assert.NotNull(typeof(Probe).GetField(nameof(Probe.Authority))!
            .GetCustomAttribute<ReadOnlyAttribute>());
        Assert.NotNull(typeof(Probe).GetField(nameof(Probe.Source))!
            .GetCustomAttribute<SceneOnlyAttribute>());

        // A private field an inspector shows as a row, which is the one mark that is only about
        // the inspector.
        FieldInfo hidden = typeof(Probe).GetField(
            "m_shown", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Assert.NotNull(hidden.GetCustomAttribute<InspectorFieldAttribute>());
    }

    /// A Guid says what it is the id OF two ways: by type where the library can see it, and by
    /// name where it cannot.
    [Fact]
    public void AReferenceNamesItsTargetByTypeOrByName()
    {
        ReferencesAttribute byType = typeof(Probe).GetField(nameof(Probe.Mesh))!
            .GetCustomAttribute<ReferencesAttribute>()!;
        Assert.Equal(typeof(Probe), byType.Target);
        Assert.Equal(string.Empty, byType.TargetName);

        ReferencesAttribute byName = typeof(Probe).GetField(nameof(Probe.Texture))!
            .GetCustomAttribute<ReferencesAttribute>()!;
        Assert.Null(byName.Target);
        Assert.Equal("Diligent.Render.Texture", byName.TargetName);
    }

    /// A computed row names its getter and, when it has one, its setter. `nameof` is what keeps
    /// the name and the method together, which the Beef's string could not.
    [Fact]
    public void AComputedRowNamesItsGetterAndSetter()
    {
        MethodInfo getter = typeof(Probe).GetMethod(nameof(Probe.GetLoad))!;
        InspectorPropertyAttribute row = getter.GetCustomAttribute<InspectorPropertyAttribute>()!;
        Assert.Equal("Load", row.Name);
        Assert.Equal(nameof(Probe.SetLoad), row.Setter);

        MethodInfo readOnly = typeof(Probe).GetMethod(nameof(Probe.GetCount))!;
        Assert.Equal(
            string.Empty, readOnly.GetCustomAttribute<InspectorPropertyAttribute>()!.Setter);
    }

    /// A component is a struct, and a serializable one states its identity on disk, its data
    /// version and the oldest version a legacy reader still takes.
    [Fact]
    public void AComponentStatesWhatItIsAndASerializableOneItsIdentityOnDisk()
    {
        Assert.NotNull(typeof(PlainComponent).GetCustomAttribute<ComponentAttribute>());

        SerializableComponentAttribute stored =
            typeof(StoredComponent).GetCustomAttribute<SerializableComponentAttribute>()!;
        Assert.Equal("test.stored", stored.StoredTypeId);
        Assert.Equal(3u, stored.DataVersion);
        Assert.Equal(2u, stored.MinReadDataVersion);

        // The defaults: version one, and no legacy reader.
        SerializableComponentAttribute plain =
            typeof(StoredDefaults).GetCustomAttribute<SerializableComponentAttribute>()!;
        Assert.Equal(1u, plain.DataVersion);
        Assert.Equal(0u, plain.MinReadDataVersion);
    }

    // These fields exist to carry attributes, and nothing reads their values, which is what
    // CS0649 is otherwise right to point out.
#pragma warning disable CS0649

    [DisplayName("A Probe")]
    [Description("What a probe is.")]
    [Category("Testing")]
    [TypeDomain("editor")]
    private sealed class Probe
    {
        [Range(0.0f, 10.0f, 0.5f)]
        [DisplayName("Speed")]
        [VisibleWhen("loop")]
        public float Speed;

        [Range(0.0f, 1.0f)]
        public float Weight;

        [AsColor(false)]
        public Float4 Tint;

        [AsColor]
        public Float4 Glow;

        [Hidden]
        public int Cache;

        [ReadOnly]
        public int Authority;

        [SceneOnly]
        public string Source = string.Empty;

        [References(typeof(Probe))]
        public Guid Mesh;

        [References("Diligent.Render.Texture")]
        public Guid Texture;

        [InspectorField]
        private int m_shown;

        [InspectorProperty("Load", nameof(SetLoad))]
        public float GetLoad() => m_shown;

        public void SetLoad(float value) => m_shown = (int)value;

        [InspectorProperty("Count")]
        public int GetCount() => m_shown;
    }

    [Component]
    private struct PlainComponent
    {
        public float Value;
    }

    [SerializableComponent("test.stored", 3, 2)]
    private struct StoredComponent
    {
        public float Value;
    }

    [SerializableComponent("test.defaults")]
    private struct StoredDefaults
    {
        public float Value;
    }

#pragma warning restore CS0649
}
