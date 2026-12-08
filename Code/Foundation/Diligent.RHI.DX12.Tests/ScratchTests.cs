using System;
using Windows.Win32.Graphics.Direct3D12;
using Windows.Win32.Graphics.Dxgi.Common;
using Xunit;

namespace Diligent.RHI.DX12.Tests;

/// The arena and the alignment it measures.
///
/// DxScratch exists because D3D12 takes several descriptions as TREES OF POINTERS that must all
/// be alive and at fixed addresses until a create call returns, which `scope` gave the Beef and
/// C# gives nothing. Its AlignOf is load bearing twice over: the arena aligns what it hands out
/// by it, and DxMeshPipeline's subobject stream is parsed by D3D12 at exactly those offsets, so
/// a wrong alignment shifts every later subobject and the runtime reads it as another type.
public sealed unsafe class ScratchTests
{
    /// AlignOf answers what the runtime actually lays a type out at.
    ///
    /// C# has no `alignof`, so it is MEASURED: a struct of a byte then T is laid out at T's
    /// alignment, and the padding between them is that alignment. These are the types the
    /// subobject stream carries, and DXGI_SAMPLE_DESC is why the obvious shortcut will not do:
    /// it is 8 bytes of two uints, so guessing from the SIZE gives 8 where the truth is 4.
    [Fact]
    public void AlignOfMeasuresWhatTheRuntimeActuallyUses()
    {
        Assert.Equal(1, DxScratch.AlignOf<byte>());
        Assert.Equal(4, DxScratch.AlignOf<uint>());
        Assert.Equal(8, DxScratch.AlignOf<ulong>());
        Assert.Equal(8, DxScratch.AlignOf<nint>());

        // An enumeration is its backing type's alignment.
        Assert.Equal(4, DxScratch.AlignOf<DXGI_FORMAT>());

        // Two uints: 8 bytes long and 4 byte aligned, which is the case a size based guess
        // gets wrong.
        Assert.Equal(8, sizeof(DXGI_SAMPLE_DESC));
        Assert.Equal(4, DxScratch.AlignOf<DXGI_SAMPLE_DESC>());

        // Anything holding a pointer is 8 aligned, which is every description the stream
        // carries by reference.
        Assert.Equal(8, DxScratch.AlignOf<D3D12_SHADER_BYTECODE>());

        // And the structures the stream carries by value.
        Assert.Equal(4, DxScratch.AlignOf<D3D12_RT_FORMAT_ARRAY>());
        Assert.True(DxScratch.AlignOf<D3D12_BLEND_DESC>() >= 4);
        Assert.True(DxScratch.AlignOf<D3D12_RASTERIZER_DESC>() >= 4);
        Assert.True(DxScratch.AlignOf<D3D12_DEPTH_STENCIL_DESC>() >= 1);
    }

    /// The arena hands out ALIGNED, ZEROED memory and keeps every pointer good until it is
    /// disposed, which is the whole of its contract.
    [Fact]
    public void TheArenaHandsOutAlignedZeroedMemoryThatStaysPut()
    {
        using DxScratch scratch = new DxScratch(4096);

        // A byte first, so the next allocation has to be realigned rather than merely
        // following on.
        byte* one = scratch.Alloc<byte>();
        Assert.True(one != null);
        Assert.Equal(0, *one);

        ulong* wide = scratch.Alloc<ulong>(4);
        Assert.True(wide != null);
        Assert.True(((ulong)(nint)wide % 8) == 0, "aligned for its type");
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(0UL, wide[i]);
        }

        // Written through, and still readable after further allocations: a bump allocator
        // never moves what it has handed out, which is the reason it exists.
        for (int i = 0; i < 4; i++)
        {
            wide[i] = (ulong)(i + 1);
        }

        D3D12_EXPORT_DESC* exports = scratch.Alloc<D3D12_EXPORT_DESC>(8);
        Assert.True(exports != null);
        Assert.True((nint)exports > (nint)wide, "it bumps forward");

        for (int i = 0; i < 4; i++)
        {
            Assert.Equal((ulong)(i + 1), wide[i]);
        }

        // A zero count is nothing rather than a one element allocation.
        Assert.True(scratch.Alloc<uint>(0) == null);
        Assert.True(scratch.Alloc<uint>(-1) == null);
    }

    /// A request the arena cannot fit answers null rather than overrunning it, which is what
    /// every caller's size estimate is checked against.
    [Fact]
    public void ARequestTooBigForTheArenaAnswersNull()
    {
        using DxScratch scratch = new DxScratch(64);

        Assert.True(scratch.Alloc<byte>(64) != null, "exactly full is still a fit");
        Assert.True(scratch.Alloc<byte>(1) == null, "and one more is not");

        using DxScratch tiny = new DxScratch(8);
        Assert.True(tiny.Alloc<ulong>(2) == null);
    }

    /// An export name goes in as null terminated UTF-16, which is what D3D12 reads it as.
    ///
    /// A C# string IS UTF-16, so this is a copy and a terminator where the Beef widened a
    /// character at a time into a list it then had to keep alive.
    [Fact]
    public void AWideNameIsCopiedWithItsTerminator()
    {
        using DxScratch scratch = new DxScratch(1024);

        char* name = scratch.AllocWide("HitGroup3");
        Assert.True(name != null);
        Assert.Equal("HitGroup3", new string(name));
        Assert.Equal('\0', name[9]);

        // Two names do not disturb each other, which is what matters when a state object
        // points at a dozen of them at once.
        char* second = scratch.AllocWide("rayGenMain");
        Assert.Equal("HitGroup3", new string(name));
        Assert.Equal("rayGenMain", new string(second));

        // An empty name is still a valid terminated string.
        char* empty = scratch.AllocWide(string.Empty);
        Assert.True(empty != null);
        Assert.Equal(string.Empty, new string(empty));
    }

    /// Bytecode is COPIED into the arena, so the pointer survives the pin that read it: a
    /// subobject points at it long after the `fixed` block would have ended.
    [Fact]
    public void BytecodeIsCopiedRatherThanAliased()
    {
        using DxScratch scratch = new DxScratch(1024);

        byte[] source = [1, 2, 3, 4, 250, 251];
        byte* copied = scratch.AllocBytes(source);
        Assert.True(copied != null);

        for (int i = 0; i < source.Length; i++)
        {
            Assert.Equal(source[i], copied[i]);
        }

        // Changing the source afterwards does NOT change the copy, which is the point.
        source[0] = 99;
        Assert.Equal(1, copied[0]);

        // An empty span is nothing to copy.
        Assert.True(scratch.AllocBytes(default) == null);
    }

    /// Disposing twice is safe, which the `using` in every caller relies on when an early
    /// return and the block's own end both run.
    [Fact]
    public void DisposingTwiceIsSafe()
    {
        DxScratch scratch = new DxScratch(128);
        Assert.True(scratch.Alloc<uint>(4) != null);

        scratch.Dispose();
        scratch.Dispose();

        // And it hands out nothing afterwards rather than a pointer into freed memory.
        Assert.True(scratch.Alloc<uint>(1) == null);
    }
}
