using System;
using System.Collections.Generic;
using System.Reflection;
using Diligent.Core.Serialization;
using Xunit;
using MemoryStream = Diligent.Core.IO.MemoryStream;

namespace Diligent.Resource.Tests;

/// An asset nothing loads, named by an id alone.
internal sealed class TestDocument
{
}

/// A field naming a TestDocument by its id: an id reference.
[IdReference(typeof(TestDocument))]
internal struct TestDocumentRef
{
    // Written only through ReferenceShape, by name: that is the point of the shape.
#pragma warning disable CS0649 // Field is never assigned to
    public Guid Id;
#pragma warning restore CS0649 // Field is never assigned to
}

/// What a component stores, and what of it reaches the file.
[Collection("Resource")]
public class RefTests
{
    /// An id reference reads and writes as a reference does, its target the type it declares;
    /// assigning it with a manager at hand binds nothing.
    [Fact]
    public void AnIdReferenceIsAReferenceThatNothingBinds()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_ref_id_shape");
        fixture.Manager.AddFactory(new TestProductFactory());

        Guid named = fixture.Author("a", 2, 2);
        Type type = typeof(TestDocumentRef);

        Assert.True(ReferenceShape.Is(type));
        Assert.True(ReferenceShape.IsIdReference(type));
        Assert.False(ReferenceShape.IsBound(type));
        Assert.Equal(typeof(TestDocument), ReferenceShape.Target(type));
        Assert.True(ReferenceShape.IsBound(typeof(Ref<TestProduct>)));
        Assert.False(ReferenceShape.IsIdReference(typeof(Ref<TestProduct>)));
        Assert.False(ReferenceShape.IsIdReference(typeof(Guid)));

        // The BOX is what Assign writes, so the caller unboxes it back. The Beef wrote through
        // the value's address; C# reflection has none.
        object boxed = new TestDocumentRef();
        Assert.True(ReferenceShape.Assign(boxed, named, fixture.Manager).IsOk);

        TestDocumentRef reference = (TestDocumentRef)boxed;
        Assert.Equal(named, reference.Id);
        Assert.Equal(named, ReferenceShape.Id(boxed).Value);

        // Nothing bound, though a factory could.
        Assert.Null(fixture.Manager.FindHandle(named));

        Assert.True(ReferenceShape.Assign(boxed, Guid.Empty, null).IsOk);
        Assert.Equal(Guid.Empty, ((TestDocumentRef)boxed).Id);
    }

    /// ONLY the identity is serialized. The binding and the direct override are runtime state, so
    /// a component read from a file arrives unbound and is bound afterwards.
    [Fact]
    public void OnlyTheIdentityCrossesTheWire()
    {
        Guid id = Guid.NewGuid();
        MemoryStream stream = new MemoryStream();

        {
            TestComponent component = new TestComponent { SortOrder = 3 };
            component.Mesh.SetId(id);

            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            ((ISerializable)component).Serialize(writer);
            Assert.True(writer.IsOk);
        }

        // An int plus a raw guid, and nothing else: the reference costs exactly what a bare
        // identity field would.
        Assert.Equal(4 + 16, stream.Size());
        Assert.Equal(0, stream.Seek(0, System.IO.SeekOrigin.Begin));

        TestComponent loaded = new TestComponent();
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            ((ISerializable)loaded).Serialize(reader);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(3, loaded.SortOrder);
        Assert.Equal(id, loaded.Mesh.Id);
        Assert.False(loaded.Mesh.IsBound); // it arrives unbound
        Assert.Null(loaded.Mesh.Get);
    }

    /// An object made in code has no identity, is never serialized, and wins over the binding for
    /// as long as it is set.
    [Fact]
    public void ADirectOverrideWinsAndIsNotSerialized()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_ref_direct");
        fixture.Manager.AddFactory(new TestProductFactory());

        Guid id = fixture.Author("mesh", 2, 2);

        // The creator owns it, which is the contract: a struct field cannot release it.
        TestProduct procedural = new TestProduct { Area = 999 };

        Ref<TestProduct> reference = new Ref<TestProduct>(id);
        reference.Bind(fixture.Manager);
        Assert.Equal(4, reference.Get!.Area); // the bound resource

        reference.SetDirect(procedural);
        Assert.Equal(999, reference.Get!.Area); // the override wins

        // And it does not reach the file: only the identity does.
        MemoryStream stream = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            reference.Serialize(writer);
        }

        Assert.Equal(16, stream.Size());
    }

    /// Replaying over a LIVE component, which is what a paste or an undo does. A changed identity
    /// must drop the stale binding, and a NIL identity must actually unbind, or the previous
    /// resource carries on being shown by something told to stop.
    [Fact]
    public void ReadingADifferentIdentityDropsTheStaleBinding()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_ref_replay");
        fixture.Manager.AddFactory(new TestProductFactory());

        Guid first = fixture.Author("a", 2, 2);
        Guid second = fixture.Author("b", 3, 3);

        Ref<TestProduct> live = new Ref<TestProduct>(first);
        live.Bind(fixture.Manager);
        Assert.Equal(4, live.Get!.Area);
        Assert.True(live.IsBound);

        // A blob naming a DIFFERENT resource replays over it.
        MemoryStream stream = new MemoryStream();
        {
            Ref<TestProduct> incoming = new Ref<TestProduct>(second);
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            incoming.Serialize(writer);
        }

        Assert.Equal(0, stream.Seek(0, System.IO.SeekOrigin.Begin));
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            live.Serialize(reader);
        }

        Assert.Equal(second, live.Id);
        Assert.False(live.IsBound); // the stale binding went
        Assert.Null(live.Get); // and it does not still show the old resource

        live.Bind(fixture.Manager);
        Assert.Equal(9, live.Get!.Area); // rebinding reaches the new one
    }

    /// The case worth calling out specifically: reading a nil identity has to unbind, not leave
    /// the old resource in place.
    [Fact]
    public void ReadingANilIdentityUnbinds()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_ref_nil");
        fixture.Manager.AddFactory(new TestProductFactory());

        Ref<TestProduct> live = new Ref<TestProduct>(fixture.Author("a", 2, 2));
        live.Bind(fixture.Manager);
        Assert.NotNull(live.Get);

        MemoryStream stream = new MemoryStream();
        {
            Ref<TestProduct> cleared = new Ref<TestProduct>(Guid.Empty);
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            cleared.Serialize(writer);
        }

        Assert.Equal(0, stream.Seek(0, System.IO.SeekOrigin.Begin));
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            live.Serialize(reader);
        }

        Assert.Equal(Guid.Empty, live.Id);

        // Cleared, not still rendering the previous resource.
        Assert.Null(live.Get);
    }

    /// Rebind drops the override as well as the binding, which is what an editor picker assigning
    /// a different asset needs.
    [Fact]
    public void RebindDropsTheOverride()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_ref_rebind");
        fixture.Manager.AddFactory(new TestProductFactory());

        TestProduct procedural = new TestProduct { Area = 999 };

        Ref<TestProduct> reference = new Ref<TestProduct>(fixture.Author("a", 2, 2));
        reference.SetDirect(procedural);
        Assert.Equal(999, reference.Get!.Area);

        reference.Rebind(fixture.Manager);

        // The override went and the identity resolved.
        Assert.Equal(4, reference.Get!.Area);
    }

    /// A reference cleared in place (an inspector's None) and bound again lets go of what it
    /// named, while a direct override, which is code's own, stays.
    [Fact]
    public void BindingAClearedReferenceLetsItsBindingGoAndKeepsTheOverride()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_ref_cleared");
        fixture.Manager.AddFactory(new TestProductFactory());

        Ref<TestProduct> reference = new Ref<TestProduct>(fixture.Author("a", 2, 2));
        reference.Bind(fixture.Manager);
        Assert.Equal(4, reference.Get!.Area);

        reference.SetId(Guid.Empty);
        reference.Bind(fixture.Manager);
        Assert.False(reference.IsBound); // the binding went
        Assert.Null(reference.Get);

        TestProduct procedural = new TestProduct { Area = 999 };
        reference.SetDirect(procedural);
        reference.Bind(fixture.Manager);
        Assert.Equal(999, reference.Get!.Area); // the override stays
    }

    /// A reference that names nothing is inert rather than dangerous.
    [Fact]
    public void AnUnsetReferenceIsHarmless()
    {
        Ref<TestProduct> reference = default;

        Assert.Equal(Guid.Empty, reference.Id);
        Assert.False(reference.HasValue);
        Assert.Null(reference.Get);
        Assert.False(reference.IsBound);
        Assert.Equal(ResourceState.Unloaded, reference.State);

        // Binding with no manager, or no identity, does nothing.
        reference.Bind(null);
        Assert.False(reference.IsBound);
    }

    /// A Ref&lt;T&gt; is reference shaped: through run time reflection, knowing only the value, a
    /// tool reads the identity, and a write either drops the stale binding (no manager) or
    /// rebinds it to the new identity.
    [Fact]
    public void AReferenceIsReadAndWrittenByIdentityWithoutNamingItsType()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_ref_shape");
        fixture.Manager.AddFactory(new TestProductFactory());

        Guid first = fixture.Author("a", 2, 2);
        Guid second = fixture.Author("b", 3, 3);

        Ref<TestProduct> reference = new Ref<TestProduct>(first);
        reference.Bind(fixture.Manager);
        Assert.Equal(4, reference.Get!.Area);

        Type type = typeof(Ref<TestProduct>);
        Assert.True(ReferenceShape.Is(type));
        Assert.False(ReferenceShape.Is(typeof(Guid)));
        Assert.False(ReferenceShape.Is(typeof(TestComponent)));

        // What the guid names: the runtime type, as the manager keys its factories.
        Assert.Equal(typeof(TestProduct), ReferenceShape.Target(type));
        Assert.Null(ReferenceShape.Target(typeof(Guid)));

        object boxed = reference;
        Assert.Equal(first, ReferenceShape.Id(boxed).Value);

        // With a manager: the identity lands and the binding follows it.
        Assert.True(ReferenceShape.Assign(boxed, second, fixture.Manager).IsOk);
        reference = (Ref<TestProduct>)boxed;
        Assert.Equal(second, reference.Id);
        Assert.True(reference.IsBound);
        Assert.Equal(9, reference.Get!.Area); // bound to the new resource

        // With none: the identity lands and the stale binding and any override go.
        reference.SetDirect(new TestProduct());
        boxed = reference;
        Assert.True(ReferenceShape.Assign(boxed, first, null).IsOk);
        reference = (Ref<TestProduct>)boxed;
        Assert.Equal(first, reference.Id);
        Assert.False(reference.IsBound);
        Assert.Null(reference.Get); // the override went with the binding

        // Reached as a component field is: the field read off the owner, written back to it.
        TestComponent component = new TestComponent();
        component.Mesh.SetId(second);

        FieldInfo field = typeof(TestComponent).GetField("Mesh")!;
        Assert.True(ReferenceShape.Is(field.FieldType));
        Assert.Equal(second, ReferenceShape.Id(field.GetValue(component)).Value);
    }

    /// A reference as a LIST element: read and written by identity, the element standing in for a
    /// field's value. The Beef wrote through the element's address; C# writes the element back.
    [Fact]
    public void AReferenceInAListIsReadByIdentity()
    {
        Guid first = Guid.NewGuid();
        Guid second = Guid.NewGuid();

        List<Ref<TestProduct>> materials =
        [
            new Ref<TestProduct>(first),
            new Ref<TestProduct>(Guid.Empty),
            new Ref<TestProduct>(second),
        ];

        Assert.True(ReferenceShape.Is(typeof(Ref<TestProduct>)));
        Assert.Equal(first, ReferenceShape.Id(materials[0]).Value);

        // An unset element reads nil.
        Assert.Equal(Guid.Empty, ReferenceShape.Id(materials[1]).Value);
        Assert.Equal(second, ReferenceShape.Id(materials[2]).Value);

        object boxed = materials[1];
        Assert.True(ReferenceShape.Assign(boxed, first, null).IsOk);
        materials[1] = (Ref<TestProduct>)boxed;
        Assert.Equal(first, materials[1].Id); // written back
    }
}
