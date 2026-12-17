using System;
using System.Runtime.InteropServices;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.RHI;
using Diligent.RHI.Null;
using Xunit;

namespace Diligent.Render.Tests;

/// The material table: each material's constants in rows of their own in one buffer, uploaded when
/// they change and not otherwise, their rows taken again once given back.
public sealed class MaterialTableTests
{
    [Fact]
    public void ConstantsKeepTheirConstantBuffersRowsAShortLastOnePaddedWithZeros()
    {
        using Bed bed = new Bed();
        Assert.Equal(0u, MaterialTable.RowsFor(0));
        Assert.Equal(1u, MaterialTable.RowsFor(16));
        Assert.Equal(2u, MaterialTable.RowsFor(24));
        uint other = bed.Table.Allocate(1);
        uint first = bed.Table.Allocate(2);
        Assert.NotEqual(other, first);
        bed.Table.Write(first, Bytes([1, 2, 3, 4, 5, 6]));
        Assert.Equal(1.0f, bed.Table.Row(first).X);
        Assert.Equal(4.0f, bed.Table.Row(first).W);
        Assert.Equal(6.0f, bed.Table.Row(first + 1).Y);
        Assert.Equal(0.0f, bed.Table.Row(first + 1).Z);
        Assert.Equal(0.0f, bed.Table.Row(other).X);
        Assert.Equal(MaterialTable.NoRow, bed.Table.Allocate(0));
    }

    [Fact]
    public void OnlyRowsThatChangedAreUploadedAndAFrameWithoutOneRecordsNothing()
    {
        using Bed bed = new Bed();
        uint a = bed.Table.Allocate(4);
        uint b = bed.Table.Allocate(4);
        float[] constants = new float[16];
        constants[0] = 1.0f;
        bed.Table.Write(a, Bytes(constants));
        bed.Table.Write(b, Bytes(constants));
        Assert.Equal(8ul * MaterialTable.RowBytes, bed.Upload().Bytes);
        Assert.True(bed.Table.Buffer.IsValid);

        // The same constants again change nothing.
        bed.Table.Write(a, Bytes(constants));
        InstanceTableFrameStats rest = bed.Upload();
        Assert.Equal(0u, rest.Written);
        Assert.Equal(0u, rest.Copies);
        Assert.Equal(0u, rest.Transitions);

        // One value of one material: its row alone, once, however often it was written.
        constants[5] = 2.0f;
        bed.Table.Write(b, Bytes(constants));
        constants[5] = 3.0f;
        bed.Table.Write(b, Bytes(constants));
        InstanceTableFrameStats edited = bed.Upload();
        Assert.Equal(1u, edited.Written);
        Assert.Equal((ulong)MaterialTable.RowBytes, edited.Bytes);
        Assert.Equal(3.0f, bed.Table.Row(b + 1).Y);
        Assert.Equal(0.0f, bed.Table.Row(a + 1).Y);
    }

    [Fact]
    public void RowsGivenBackAreTakenAgainByTheSameLengthZeroedAndNoOther()
    {
        using Bed bed = new Bed();
        uint a = bed.Table.Allocate(2);
        uint b = bed.Table.Allocate(2);
        bed.Table.Write(a, Bytes([1, 2, 3, 4, 5, 6, 7, 8]));
        _ = bed.Upload();
        bed.Table.Free(a, 2);
        bed.Table.Free(MaterialTable.NoRow, 2); // none to give back

        uint longer = bed.Table.Allocate(3);
        Assert.NotEqual(a, longer);
        Assert.NotEqual(b, longer);
        uint rows = bed.Table.RowCount;
        Assert.Equal(a, bed.Table.Allocate(2));
        Assert.Equal(rows, bed.Table.RowCount);
        Assert.Equal(0.0f, bed.Table.Row(a).X);
        Assert.Equal(5u, bed.Upload().Written); // the three new rows and the two taken again
    }

    [Fact]
    public void OutgrownTheBufferIsMadeAgainAndFilledWhole()
    {
        using Bed bed = new Bed();
        Assert.Equal(0u, bed.Table.Allocate(4));
        _ = bed.Upload();
        uint generation = bed.Table.Generation;
        while (bed.Table.RowCount <= InstanceTable.InitialSlots)
        {
            _ = bed.Table.Allocate(4);
        }

        InstanceTableFrameStats grown = bed.Upload();
        Assert.True(grown.Grew);
        Assert.Equal(generation + 1, bed.Table.Generation);
        Assert.Equal((ulong)bed.Table.RowCount * MaterialTable.RowBytes, grown.Bytes);
    }

    private static ReadOnlySpan<byte> Bytes(float[] values) =>
        MemoryMarshal.AsBytes(values.AsSpan());

    /// A Null device and the table; Upload records one frame's copy.
    private sealed class Bed : IDisposable
    {
        private readonly IBackend m_backend = NullRhi.CreateBackend();
        private readonly NullDevice m_device;
        private uint m_frame;

        public Bed()
        {
            m_device = (NullDevice)m_backend.EnumerateAdapters()[0]
                .CreateDevice(new DeviceDesc()).Value;
            Table = new MaterialTable(m_device, 2);
        }

        public MaterialTable Table { get; }

        public InstanceTableFrameStats Upload()
        {
            Table.Upload(new CopyingEncoder(m_device), m_frame++ % 2);
            return Table.FrameStats;
        }

        public void Dispose()
        {
            Table.Dispose();
            m_device.Destroy();
            m_backend.Destroy();
        }
    }

    /// A drawn material's constants are in the renderer's table, nothing goes up again while
    /// nothing changes, and a material let go gives its rows to the next one drawn.
    [Fact]
    public void ADrawnMaterialsConstantsAreInTheTableAndGoWithTheMaterial()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(256, 256);
        using MeshRenderer? renderer = fixture.MakeMeshRenderer();
        if (renderer == null)
        {
            return;
        }

        RendererRegistry registry = new RendererRegistry();
        registry.Register(renderer);
        using RenderFrame frame = new RenderFrame(fixture.Device!, registry, 2);
        StaticMesh cube = Primitives.Cube(1.0f);
        uint frameIndex = 0;
        void Draw(params Material[] materials)
        {
            using ExtractedScene scene = new ExtractedScene();
            foreach (Material material in materials)
            {
                MeshRenderData data = scene.Add<MeshRenderData>();
                data.Mesh = cube;
                data.Material = material;
                data.SortBatchKey = SortKeys.BatchKey(data.Mesh, data.Material);
                data.Category = RenderCategories.Opaque;
            }

            frame.Begin(fixture.Encoder, frameIndex++ % 2);
            _ = frame.AddView(scene, RenderFrameFixture.LookingAtTheOrigin(12.0f),
                new ViewSettings(), fixture.ColorView, TextureFormat.BGRA8Unorm, 256, 256);
            frame.End();
        }

        // Roughness is the second scalar after the colour (forward.ps.hlsl): the second row's y.
        MaterialTable table = renderer.Materials;
        bool Holds(float roughness)
        {
            for (uint row = 0; row < table.RowCount; row++)
            {
                if (table.Row(row).Y == roughness)
                {
                    return true;
                }
            }

            return false;
        }

        Material first = MaterialPresets.CreatePbr("first", 0.0f, 0.25f);
        Material second = MaterialPresets.CreatePbr("second", 0.0f, 0.75f);
        Draw(first, second);
        Assert.True(Holds(0.25f));
        Assert.True(Holds(0.75f));
        uint rows = table.RowCount;
        Assert.Equal(2 * MaterialTable.RowsFor((int)first.UniformDataSize), rows);

        // Neither has textures of its own.
        Assert.Equal(1, fixture.Materials!.TextureGroupCount);

        Draw(first, second);
        Assert.Equal(0u, table.FrameStats.Written);

        // The second is let go once nothing has drawn it for long enough.
        for (int i = 0; i < 260; i++)
        {
            Draw(first);
        }

        Material third = MaterialPresets.CreatePbr("third", 0.0f, 0.5f);
        Draw(first, third);
        Assert.True(Holds(0.25f));
        Assert.True(Holds(0.5f));
        Assert.False(Holds(0.75f));
        Assert.Equal(rows, table.RowCount);
    }

    /// A material's row and the fade share a lane without touching.
    [Fact]
    public void ARowAndAFadeShareALaneWithoutTouching()
    {
        const uint RowMask = MeshTableDrawOffsets.MaxRows - 1;

        // Solid stays exactly nought.
        Assert.Equal(5u, MeshTableDrawOffsets.Pack(5, 0.0f));
        uint last = MeshTableDrawOffsets.Pack(RowMask, 1.0f);
        Assert.Equal(RowMask, last & RowMask);
        Assert.Equal(MeshTableDrawOffsets.FadeSteps, last >> MeshTableDrawOffsets.RowBits);
        uint half = MeshTableDrawOffsets.Pack(7, 0.5f);
        Assert.Equal(7u, half & RowMask);
        Assert.InRange((half >> MeshTableDrawOffsets.RowBits)
            / (float)MeshTableDrawOffsets.FadeSteps, 0.499f, 0.501f);
    }
}
