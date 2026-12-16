using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.Resource.Tests;

/// What a holder reads out of a value by its generated walk: every Ref&lt;T&gt; id, in a nested struct, in
/// a list field's elements (an element object's fields too), never a nil id, and never through a
/// [Hidden] list.
[Collection("Resource")]
public class ReferenceIdsTests
{
    [Fact]
    public void EveryReferenceIsFoundNestedAndInListsAndNoneThroughAHiddenList()
    {
        Guid[] ids = new Guid[6];
        for (int i = 0; i < ids.Length; i++)
        {
            ids[i] = Guid.NewGuid();
        }

        Holder holder = new Holder
        {
            Mesh = new Ref<TestProduct>(ids[0]),
            Unset = new Ref<TestProduct>(Guid.Empty),
            Materials =
            [
                new Ref<TestProduct>(ids[2]),
                new Ref<TestProduct>(ids[3]),
            ],
            Layers =
            [
                new Layer { Texture = new Ref<TestProduct>(ids[4]) },
                null,
            ],
            Runtime = [new Ref<TestProduct>(ids[5])],
            Scale = 1.0f,
        };

        holder.Nested.Inner = new Ref<TestProduct>(ids[1]);

        HashSet<Guid> found = [];
        ReferenceIds.Collect(holder, found);

        for (int i = 0; i < 5; i++)
        {
            Assert.Contains(ids[i], found);
        }

        Assert.DoesNotContain(ids[5], found); // a [Hidden] list is runtime state
        Assert.DoesNotContain(Guid.Empty, found); // a nil id is no reference
        Assert.Equal(5, found.Count);

        // A Ref<T> on its own.
        HashSet<Guid> alone = [];
        ReferenceIds.Collect(holder.Mesh, alone);
        Assert.Equal([ids[0]], alone);
    }

    // The fields the walk reads: some are only there to be passed over, so they are never
    // assigned.
#pragma warning disable CS0649 // Field is never assigned to
    internal struct Nested
    {
        public Ref<TestProduct> Inner;
        public int Count;
    }

    internal sealed class Layer
    {
        public Ref<TestProduct> Texture;
    }

    internal struct Holder
    {
        public Ref<TestProduct> Mesh;
        public Ref<TestProduct> Unset;
        public Nested Nested;
        public List<Ref<TestProduct>> Materials;
        public List<Layer?> Layers;

        [Hidden]
        public List<Ref<TestProduct>> Runtime;

        public float Scale;
    }
#pragma warning restore CS0649 // Field is never assigned to
}
