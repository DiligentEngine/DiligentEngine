using System;
using Diligent.Core;
using Xunit;

namespace Diligent.Render.Tests;

/// The frame arena, and the snapshot over it.
public sealed class FrameArenaTests
{
    [Fact]
    public unsafe void AllocationsAreDistinctAndAligned()
    {
        using FrameArena arena = new FrameArena();

        void* first = arena.Allocate(64, 16);
        void* second = arena.Allocate(64, 16);

        Assert.True(first != null);
        Assert.True(second != null);
        Assert.True(first != second);
        Assert.Equal(0, (nint)first % 16);
        Assert.Equal(0, (nint)second % 16);
        Assert.Equal(1, arena.ChunkCount);
    }

    /// A reset REWINDS rather than freeing, so the next frame allocates out of the chunks the last
    /// one already paid for.
    [Fact]
    public unsafe void ResettingKeepsTheChunks()
    {
        using FrameArena arena = new FrameArena();
        void* first = arena.Allocate(64, 16);
        int chunks = arena.ChunkCount;

        arena.Reset();

        Assert.Equal(chunks, arena.ChunkCount);
        Assert.True(arena.Allocate(64, 16) == first, "and the cursor went back to the start");
    }

    /// An allocation LARGER than a chunk gets a chunk of its own rather than failing.
    [Fact]
    public unsafe void AnOversizedAllocationGetsItsOwnChunk()
    {
        using FrameArena arena = new FrameArena(1024);

        void* big = arena.Allocate(4096, 16);
        Assert.True(big != null);
        Assert.True(arena.ChunkCount >= 1);
    }

    [Fact]
    public unsafe void RunningOutOfAChunkAddsAnother()
    {
        using FrameArena arena = new FrameArena(256);

        for (int i = 0; i < 8; i++)
        {
            Assert.True(arena.Allocate(64, 16) != null);
        }

        Assert.True(arena.ChunkCount > 1);
    }

    [Fact]
    public unsafe void NothingIsAllocatedForNothing()
    {
        using FrameArena arena = new FrameArena();
        Assert.True(arena.Allocate(0, 16) == null);
    }

    /// Render data starts at its DEFAULTS. The Beef made each item in the arena and zeroed the
    /// bytes, because a bump allocator otherwise hands over whatever the last frame left there;
    /// a C# item is an ordinary object whose field initialisers run, which is what this asserts
    /// either way.
    [Fact]
    public void ArenaAllocatedDataStartsAtItsDefaults()
    {
        using ExtractedScene scene = new ExtractedScene();

        MeshRenderData mesh = scene.Add<MeshRenderData>();
        Assert.NotNull(mesh);
        Assert.Equal(RenderCategories.Opaque, mesh.Category);
        Assert.Equal(0, mesh.RendererId);
        Assert.Null(mesh.Mesh);
        Assert.Equal(-1, mesh.ForceLod);
        Assert.Equal(0.0f, mesh.LodBias);
        Assert.Equal(Float4x4.Identity(), mesh.World);
    }

    [Fact]
    public void AddedItemsAreRegisteredInTheSnapshot()
    {
        using ExtractedScene scene = new ExtractedScene();

        MeshRenderData first = scene.Add<MeshRenderData>();
        SpriteRenderData second = scene.Add<SpriteRenderData>();

        Assert.Equal(2, scene.Size);
        Assert.False(scene.IsEmpty);
        Assert.Same(first, scene.Items[0]);
        Assert.Same(second, scene.Items[1]);
    }

    /// A reset empties the snapshot without freeing the arena, which is what makes the next frame's
    /// extraction allocation free.
    [Fact]
    public void ResettingEmptiesTheSnapshot()
    {
        using ExtractedScene scene = new ExtractedScene();
        _ = scene.Add<MeshRenderData>();
        scene.AddLight(new GpuLight());
        scene.AddDecal(new DecalInstance());
        scene.AddReflectionProbe(new ReflectionProbe());
        scene.AddLocalShadowCaster(new LocalShadowCaster());

        scene.Reset();

        Assert.True(scene.IsEmpty);
        Assert.True(scene.Lights.IsEmpty);
        Assert.True(scene.Decals.IsEmpty);
        Assert.True(scene.ReflectionProbes.IsEmpty);
        Assert.True(scene.LocalShadowCasters.IsEmpty);
    }

    /// An array copied into the arena is the SNAPSHOT'S, so a producer's own storage can go away
    /// without taking the frame's data with it.
    [Fact]
    public unsafe void ArraysAreCopiedIntoTheArena()
    {
        using ExtractedScene scene = new ExtractedScene();

        Float4x4[] source =
        [
            Float4x4.Identity(),
            Float4x4.Translation(new Float3(1, 2, 3)),
            Float4x4.Identity(),
        ];

        Span<Float4x4> copied = scene.AddArray<Float4x4>(source);

        Assert.Equal(3, copied.Length);
        fixed (Float4x4* origin = source)
        {
            fixed (Float4x4* landed = copied)
            {
                Assert.True(landed != origin, "a copy, not the caller's memory");
            }
        }

        Assert.Equal(source[1], copied[1]);

        // Overwriting the source leaves the snapshot alone, which is the whole point.
        source[1] = Float4x4.Identity();
        Assert.NotEqual(Float4x4.Identity(), copied[1]);
    }

    [Fact]
    public void CopyingNothingAnswersAnEmptySpan()
    {
        using ExtractedScene scene = new ExtractedScene();
        Assert.True(scene.AddArray<Float4x4>(default).IsEmpty);
    }

    /// Externally allocated data is ADOPTED rather than copied, which is how a parallel extraction
    /// merges its workers' arenas.
    [Fact]
    public void ExternalDataIsAdopted()
    {
        using ExtractedScene scene = new ExtractedScene();
        MeshRenderData external = new MeshRenderData();

        scene.AddExternal(external);
        Assert.Equal(1, scene.Size);
        Assert.Same(external, scene.Items[0]);

        scene.AddExternal(null);
        Assert.Equal(1, scene.Size);
    }

    [Fact]
    public void TheEnvironmentRoundTrips()
    {
        using ExtractedScene scene = new ExtractedScene();

        scene.SetAmbient(new Float3(0.1f, 0.2f, 0.3f));
        Assert.Equal(new Float3(0.1f, 0.2f, 0.3f), scene.Ambient);

        SkySnapshot sky = new SkySnapshot
        {
            Mode = SkyMode.Cubemap,
            Intensity = 2.0f,
        };
        scene.SetSky(sky);
        Assert.Equal(SkyMode.Cubemap, scene.Sky.Mode);
        Assert.Equal(2.0f, scene.Sky.Intensity);

        scene.SetDirectionalShadow(new DirectionalShadow
        {
            Direction = new Float3(0, -1, 0),
            Valid = true,
        });
        Assert.True(scene.DirectionalShadowData.Valid);
    }

    /// The Beef measured an array copy by `strideof(T)` rather than `sizeof(T)`: its `sizeof` left
    /// a struct's tail padding out, so a copy measured by it fell short by one element's padding
    /// and the last entry's trailing bytes came back as whatever the arena last held.
    ///
    /// C# has only one size for a struct and it IS the stride, so the trap cannot be reproduced
    /// here. What is still worth pinning is the OUTCOME the Beef case was protecting: every
    /// element, the last one included, keeps its trailing byte.
    [Fact]
    public void AnArrayCopyKeepsEveryElementsTrailingBytes()
    {
        Assert.Equal(8, System.Runtime.CompilerServices.Unsafe.SizeOf<Padded>());

        Padded[] source = new Padded[4];
        for (int i = 0; i < 4; i++)
        {
            source[i].Value = i;
            source[i].Flag = 1;
        }

        using ExtractedScene scene = new ExtractedScene();
        Span<Padded> copy = scene.AddArray<Padded>(source);
        Assert.Equal(4, copy.Length);
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(i, copy[i].Value);
            Assert.Equal(1, copy[i].Flag);
        }
    }

    /// A struct whose payload falls short of its stride: four bytes and a trailing byte, so the
    /// stride is eight.
    private struct Padded
    {
        public int Value;
        public byte Flag;
    }
}
