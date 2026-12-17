using System.Collections.Generic;
using Diligent.RHI;
using Xunit;

namespace Diligent.Render.Tests;

/// A pass's runs joined where they record the same commands.
public sealed unsafe class InstancedDrawMergerTests
{
    private const uint Generation = (1 << 24) | 1;

    [Fact]
    public void RunsThatRecordTheSameCommandsJoinTheirInstancesOneDraws()
    {
        InstancedDrawMerger merger = new InstancedDrawMerger();

        // Two materials whose depth draws bind nothing of theirs: one group. A cut-out keeps its
        // own, and so does a different cut-out threshold.
        BindGroupHandle cutout = new BindGroupHandle(40, Generation);
        int a = Run(merger, BindGroupHandle.Invalid, -1.0f);
        int b = Run(merger, BindGroupHandle.Invalid, -1.0f);
        int cut = Run(merger, cutout, 0.5f);
        int cutOther = Run(merger, cutout, 0.25f);
        Assert.Equal(a, b);
        Assert.NotEqual(a, cut);
        Assert.NotEqual(cut, cutOther);
        Assert.Equal(3, merger.GroupCount);

        // Instances land in each group's place in the order they came; a group placed nowhere
        // draws nothing.
        merger.Add(a, new Record(1));
        merger.Add(cut, new Record(2));
        merger.Add(b, new Record(3));
        merger.Add(cutOther, new Record(4));
        Assert.Equal(2u, merger.CountOf(a));
        Record* joined = stackalloc Record[2];
        Record* lone = stackalloc Record[1];
        merger.Place(a, joined, 512);
        merger.Place(cut, lone, 1024);
        List<ResolvedDraw> draws = [];
        Assert.Equal(2u, merger.Emit(draws));
        Assert.Equal(2, draws.Count);
        Assert.Equal(512u, draws[0].DrawOffset);
        Assert.Equal(2u, draws[0].InstanceCount);
        Assert.Equal(1024u, draws[1].DrawOffset);
        Assert.Equal(1u, draws[1].InstanceCount);
        Assert.Equal(1u, joined[0].Id);
        Assert.Equal(3u, joined[1].Id);
        Assert.Equal(2u, lone[0].Id);

        // A run that resolved to nothing joins nothing.
        _ = merger.Open();
        Assert.Equal(-1, merger.Join());
        Assert.Equal(-1, merger.JoinLast());
    }

    [Fact]
    public void WhereTheOrderIsSeenARunJoinsOnlyTheGroupBeforeIt()
    {
        InstancedDrawMerger merger = new InstancedDrawMerger();
        int Next(BindGroupHandle material)
        {
            merger.Open().Add(new ResolvedDraw { MaterialSet = material, IndexCount = 36 });
            return merger.JoinLast();
        }

        BindGroupHandle other = new BindGroupHandle(41, Generation);
        Assert.Equal(0, Next(BindGroupHandle.Invalid));
        Assert.Equal(0, Next(BindGroupHandle.Invalid));
        Assert.Equal(1, Next(other));

        // Not one further back, though it draws the same.
        Assert.Equal(2, Next(BindGroupHandle.Invalid));
        Assert.Equal(3, merger.GroupCount);
    }

    private static int Run(InstancedDrawMerger merger, BindGroupHandle material, float threshold)
    {
        merger.Open().Add(new ResolvedDraw
        {
            Pso = new RenderPipelineHandle(1, Generation),
            MaterialSet = material,
            AlphaThreshold = threshold,
            IndexBuffer = new BufferHandle(22, Generation),
            IndexCount = 36,

            // A run's own offset and count are not compared.
            DrawOffset = 999,
            InstanceCount = 999,
        });
        return merger.Join();
    }

    private readonly struct Record
    {
        public readonly uint Id;
        private readonly uint m_y;
        private readonly uint m_z;
        private readonly uint m_w;

        public Record(uint id)
        {
            Id = id;
            m_y = 0;
            m_z = 0;
            m_w = 0;
        }

        public override string ToString() => $"{Id} {m_y} {m_z} {m_w}";
    }
}
