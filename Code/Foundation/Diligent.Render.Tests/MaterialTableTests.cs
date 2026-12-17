using System;
using System.Runtime.InteropServices;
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
}
