using System.Collections.Generic;
using Xunit;

namespace Diligent.Render.Tests;

/// The sort keys, and the sort over them.
public sealed class SortKeyTests
{
    /// The fields are ordered by SIGNIFICANCE, so one ascending sort gives the frame's order:
    /// category first, then the state clustering, then depth.
    [Fact]
    public void TheCategoryDominatesThenStateThenDepth()
    {
        ulong opaqueLate = SortKeys.MakeSortKey(RenderCategories.Opaque, 0xFFFFFF, 0xFFFFFF);
        ulong transparentEarly = SortKeys.MakeSortKey(RenderCategories.Transparent, 0, 0);
        Assert.True(opaqueLate < transparentEarly, "the category outranks everything");

        ulong lowState = SortKeys.MakeSortKey(RenderCategories.Opaque, 1, 0xFFFFFF);
        ulong highState = SortKeys.MakeSortKey(RenderCategories.Opaque, 2, 0);
        Assert.True(lowState < highState, "then the state clustering");

        ulong nearer = SortKeys.MakeSortKey(RenderCategories.Opaque, 1, 10);
        ulong further = SortKeys.MakeSortKey(RenderCategories.Opaque, 1, 20);
        Assert.True(nearer < further, "and then depth");
    }

    /// A field wider than its slot is MASKED rather than spilling into the one above it.
    [Fact]
    public void TheFieldsCannotSpillIntoEachOther()
    {
        ulong overflowing = SortKeys.MakeSortKey(RenderCategories.Opaque, 0xFFFFFFFF, 0xFFFFFFFF);
        ulong saturated = SortKeys.MakeSortKey(RenderCategories.Opaque, 0xFFFFFF, 0xFFFFFF);
        Assert.Equal(saturated, overflowing);
    }

    [Fact]
    public void DepthQuantisesAcrossTheWholeRange()
    {
        Assert.Equal(0u, SortKeys.QuantizeDepth(0.0f, false));
        Assert.Equal((1u << (int)SortKeys.DepthBits) - 1, SortKeys.QuantizeDepth(1.0f, false));
        Assert.Equal(0u, SortKeys.QuantizeDepth(-5.0f, false));
        Assert.Equal((1u << (int)SortKeys.DepthBits) - 1, SortKeys.QuantizeDepth(5.0f, false));
    }

    /// Inverting is what turns a front to back key into a back to front one, which is the only
    /// difference between an opaque draw's key and a blended one's.
    [Fact]
    public void InvertingReversesTheDepthOrder()
    {
        uint near = SortKeys.QuantizeDepth(0.25f, false);
        uint far = SortKeys.QuantizeDepth(0.75f, false);
        Assert.True(near < far);

        uint nearInverted = SortKeys.QuantizeDepth(0.25f, true);
        uint farInverted = SortKeys.QuantizeDepth(0.75f, true);
        Assert.True(nearInverted > farInverted);
    }

    /// The batch key folds two identities together and stays inside the state field, so it cannot
    /// disturb the category above it.
    [Fact]
    public unsafe void TheBatchKeyStaysWithinItsField()
    {
        // NOT the addresses of two locals: the key shifts away the low four bits, so a pair sharing
        // a sixteen byte block collapses to one value and the order stops mattering. Nothing
        // dereferences these, so a pair of made up addresses is the honest input.
        void* a = (void*)0x1000;
        void* b = (void*)0x2000;
        uint key = SortKeys.BatchKey(a, b);

        Assert.True(key < (1U << (int)SortKeys.StateBits));
        Assert.Equal(key, SortKeys.BatchKey(a, b));
        Assert.NotEqual(key, SortKeys.BatchKey(b, a));
    }

    [Fact]
    public void TheSortIsAscending()
    {
        List<DrawItem> items =
        [
            new DrawItem(500, null),
            new DrawItem(3, null),
            new DrawItem(0xFFFFFFFFFFUL, null),
            new DrawItem(42, null),
        ];

        List<DrawItem> scratch = [];
        DrawItemSorter.RadixSortDrawItems(items, scratch);

        for (int i = 1; i < items.Count; i++)
        {
            Assert.True(items[i - 1].Key <= items[i].Key);
        }

        Assert.Equal(3ul, items[0].Key);
    }

    /// STABLE: two draws with equal keys keep the order extraction gave them, so a frame does not
    /// flicker between two orderings of the same scene.
    [Fact]
    public void EqualKeysKeepTheirOrder()
    {
        MeshRenderData first = new MeshRenderData();
        MeshRenderData second = new MeshRenderData();
        MeshRenderData third = new MeshRenderData();

        List<DrawItem> items =
        [
            new DrawItem(7, first),
            new DrawItem(7, second),
            new DrawItem(7, third),
        ];

        List<DrawItem> scratch = [];
        DrawItemSorter.RadixSortDrawItems(items, scratch);

        Assert.Same(first, items[0].Data);
        Assert.Same(second, items[1].Data);
        Assert.Same(third, items[2].Data);
    }

    [Fact]
    public void SortingNothingIsFine()
    {
        List<DrawItem> items = [];
        List<DrawItem> scratch = [];

        DrawItemSorter.RadixSortDrawItems(items, scratch);
        Assert.Empty(items);

        items.Add(new DrawItem(1, null));
        DrawItemSorter.RadixSortDrawItems(items, scratch);
        Assert.Single(items);
    }
}
