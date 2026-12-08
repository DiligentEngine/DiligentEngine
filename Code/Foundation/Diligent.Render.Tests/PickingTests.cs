using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.RHI.Null;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Render.Tests;

/// GPU picking, the device free half: the entity tag layout, the rect clamp, the projection crop (a
/// pixel of the full view maps to the centre of the cropped clip space, which is why a click can
/// render a 1x1 target), the readback decode, and the pick system's request state machine on the
/// Null device: request, declared, retired on the ring's round trip, taken once; expiry when no
/// view renders; cancel.
public sealed class PickingTests
{
    private static bool Near(float a, float b, float epsilon) => Abs(a - b) <= epsilon;

    /// The pixel a world point lands on through the view projection in a w by h viewport, y down.
    private static void PixelOf(Float4x4 viewProj, Float3 world, uint w, uint h,
        out float px, out float py)
    {
        Float4 clip = new Float4(world.X, world.Y, world.Z, 1.0f) * viewProj;
        float ndcX = clip.X / clip.W;
        float ndcY = clip.Y / clip.W;
        px = ((ndcX * 0.5f) + 0.5f) * w;
        py = (0.5f - (ndcY * 0.5f)) * h;
    }

    [Fact]
    public void EntityTagPacksIndexLowGenerationHigh()
    {
        ulong tag = EntityTag.Pack(1234, 77);
        Assert.Equal(1234u, EntityTag.Index(tag));
        Assert.Equal(77u, EntityTag.Generation(tag));
        Assert.Equal(0xFFFFFFFFFFFFFFFF, EntityTag.Pack(0xFFFFFFFF, 0xFFFFFFFF));
        Assert.Equal(0u, EntityTag.Index(EntityTag.Pack(0, 5)));
        Assert.Equal(0u, EntityTag.Generation(EntityTag.Pack(9, 0)));
    }

    [Fact]
    public void ClampRectKeepsTheInsidePart()
    {
        PickRect inside = new PickRect(10, 20, 5, 6);
        Assert.True(PickSystem.ClampRect(ref inside, 100, 80));
        Assert.True((inside.X == 10) && (inside.Y == 20) && (inside.Width == 5)
            && (inside.Height == 6));

        // Over the left edge and the bottom edge.
        PickRect straddling = new PickRect(-3, 75, 10, 10);
        Assert.True(PickSystem.ClampRect(ref straddling, 100, 80));
        Assert.True((straddling.X == 0) && (straddling.Y == 75));
        Assert.True((straddling.Width == 7) && (straddling.Height == 5));

        // One past the right edge.
        PickRect outside = new PickRect(100, 0, 1, 1);
        Assert.False(PickSystem.ClampRect(ref outside, 100, 80));
        PickRect negative = new PickRect(-5, -5, 5, 5);
        Assert.False(PickSystem.ClampRect(ref negative, 100, 80));
        PickRect empty = new PickRect(10, 10, 0, 4);
        Assert.False(PickSystem.ClampRect(ref empty, 100, 80));
        PickRect noView = new PickRect(0, 0, 1, 1);
        Assert.False(PickSystem.ClampRect(ref noView, 0, 0));
    }

    [Fact]
    public void CropProjectionMapsTheRectToClipSpaceDepthUntouched()
    {
        const uint W = 640;
        const uint H = 360;
        Float4x4 view = Float4x4.LookAtRH(new Float3(0, 0, 0), new Float3(0, 0, -1),
            new Float3(0, 1, 0));
        Float4x4 proj = Float4x4.PerspectiveFovRH(1.0472f, 640.0f / 360.0f, 0.1f, 100.0f);
        Float4x4 full = view * proj;

        // A world point off centre; find its pixel in the full view.
        Float3 world = new Float3(1.3f, -0.7f, -6.0f);
        PixelOf(full, world, W, H, out float px, out float py);
        Assert.True((px > 0.0f) && (py > 0.0f) && (px < W) && (py < H));

        // Crop to the 1x1 rect of that pixel: the point lands inside the 1x1 target.
        PickRect one = new PickRect((int)px, (int)py, 1, 1);
        Float4x4 cropped = view * PickSystem.CropProjectionToRect(proj, one, W, H);
        PixelOf(cropped, world, 1, 1, out float cx, out float cy);
        Assert.True((cx >= 0.0f) && (cx < 1.0f) && (cy >= 0.0f) && (cy < 1.0f));

        // A wider rect: the point keeps its offset INSIDE the rect.
        PickRect rect = new PickRect((int)px - 7, (int)py - 3, 20, 12);
        Float4x4 croppedRect = view * PickSystem.CropProjectionToRect(proj, rect, W, H);
        PixelOf(croppedRect, world, rect.Width, rect.Height, out float rx, out float ry);
        Assert.True(Near(rx, px - rect.X, 0.01f));
        Assert.True(Near(ry, py - rect.Y, 0.01f));

        // Depth is the same: z over w through both projections agree, so the pick's own depth test
        // ranks surfaces exactly as the view would.
        Float4 clipFull = new Float4(world.X, world.Y, world.Z, 1.0f) * full;
        Float4 clipCrop = new Float4(world.X, world.Y, world.Z, 1.0f) * croppedRect;
        Assert.True(Near(clipCrop.Z / clipCrop.W, clipFull.Z / clipFull.W, 1e-5f));

        // The whole viewport as the rect is the identity crop.
        PickRect all = new PickRect(0, 0, W, H);
        Float4x4 same = PickSystem.CropProjectionToRect(proj, all, W, H);
        for (int r = 0; r < 4; r++)
        {
            for (int c = 0; c < 4; c++)
            {
                Assert.True(Near(same.M[r][c], proj.M[r][c], 1e-6f));
            }
        }
    }

    [Fact]
    public void DecodeTexelsDedupesSkipsBackgroundHonoursStride()
    {
        // 3x2 texels in 256 byte rows: (index + 1, generation) pairs.
        const uint W = 3;
        const uint H = 2;
        uint stride = PickSystem.RowStride(W);
        Assert.Equal(256u, stride);

        // 32 * 8 is 256 exactly.
        Assert.Equal(256u, PickSystem.RowStride(32));
        Assert.Equal(512u, PickSystem.RowStride(33));

        byte[] bytes = new byte[stride * H];

        void Put(uint x, uint y, uint indexPlusOne, uint gen)
        {
            Span<byte> texel = bytes.AsSpan((int)((y * stride) + (x * 8)));
            MemoryMarshal.Write(texel, indexPlusOne);
            MemoryMarshal.Write(texel[4..], gen);
        }

        // Entity 4 gen 1.
        Put(0, 0, 5, 1);

        // Background, whatever y says.
        Put(1, 0, 0, 9);

        // Entity 4 again: deduped.
        Put(2, 0, 5, 1);

        // Entity 0 gen 0.
        Put(0, 1, 1, 0);

        // Entity 4 but a DIFFERENT generation: a distinct hit.
        Put(1, 1, 5, 2);
        Put(2, 1, 0, 0);

        List<PickHit> hits = [];
        PickSystem.DecodeTexels(bytes, W, H, stride, hits);
        Assert.Equal(3, hits.Count);
        Assert.True((hits[0].EntityIndex == 4) && (hits[0].Generation == 1));
        Assert.True((hits[1].EntityIndex == 0) && (hits[1].Generation == 0));
        Assert.True((hits[2].EntityIndex == 4) && (hits[2].Generation == 2));

        // The Beef passed a null pointer here; an empty span is the same statement.
        PickSystem.DecodeTexels(default, W, H, stride, hits);
        Assert.Empty(hits);
    }

    [Fact]
    public void RequestDeclaredRetiredOnRoundTripTakenOnce()
    {
        using NullDevice device = new NullDevice();
        using PickSystem pick = new PickSystem(device);

        // Objects where the Beef took the addresses of two locals: the key is an identity.
        object viewportKey = new object();
        object otherKey = new object();

        uint id = pick.Request(viewportKey, new PickRect(10, 10, 1, 1));
        Assert.NotEqual(PickSystem.InvalidRequest, id);
        Assert.True(pick.IsPending(id));
        Assert.Equal(1u, pick.PendingCount(viewportKey));
        Assert.Equal(0u, pick.PendingCount(otherKey));
        Assert.Equal(1u, pick.PendingTotal());
        PickResult result = new PickResult();
        Assert.False(pick.TryTakeResult(id, result));

        // Frame nought: the view declares a pick pass and a copy pass in the graph.
        Diligent.RenderGraph.RenderGraph graph = new Diligent.RenderGraph.RenderGraph(device);
        graph.BeginFrame(0);
        int recorded = 0;
        PickRecordDelegate record = (pass, viewProj, rect, context) => recorded++;
        Float4x4 view = Float4x4.Identity();
        Float4x4 proj = Float4x4.PerspectiveFovRH(1.0f, 1.0f, 0.1f, 100.0f);
        pick.BeginFrame(0);

        // A view with ANOTHER key answers nothing.
        Assert.Equal(0u, pick.DeclarePasses(graph, otherKey, view, proj, 100, 100,
            TextureFormat.Depth32Float, 0, record, null));
        Assert.Equal(1u, pick.PendingCount(viewportKey));
        Assert.Equal(1u, pick.DeclarePasses(graph, viewportKey, view, proj, 100, 100,
            TextureFormat.Depth32Float, 0, record, null));

        // Declared, not executed: the graph never ran.
        Assert.Equal(0, recorded);

        // No longer waiting for a render.
        Assert.Equal(0u, pick.PendingCount(viewportKey));

        // But not answered yet either.
        Assert.True(pick.IsPending(id));

        // The id pass and the readback copy.
        Assert.True(graph.PassCount >= 2);
        graph.EndFrame();

        // Frame one, the other ring slot: still in flight. Frame nought again: retired and decoded,
        // the Null device's buffer mapping to zeros, so no hits, and rendered.
        pick.BeginFrame(1);
        Assert.True(pick.IsPending(id));
        Assert.False(pick.TryTakeResult(id, result));
        pick.BeginFrame(0);
        Assert.False(pick.IsPending(id));
        Assert.True(pick.TryTakeResult(id, result));
        Assert.Equal(id, result.Id);
        Assert.True(result.Rendered);
        Assert.Empty(result.Hits);

        // Taken once.
        Assert.False(pick.TryTakeResult(id, result));
        Assert.False(pick.IsPending(id));
        device.WaitIdle();
    }

    [Fact]
    public void OutsideRectAnswersAtOnceExpiryCancel()
    {
        using NullDevice device = new NullDevice();
        using PickSystem pick = new PickSystem(device);
        object viewportKey = new object();
        Diligent.RenderGraph.RenderGraph graph = new Diligent.RenderGraph.RenderGraph(device);
        PickRecordDelegate record = (pass, viewProj, rect, context) => { };
        Float4x4 view = Float4x4.Identity();
        Float4x4 proj = Float4x4.PerspectiveFovRH(1.0f, 1.0f, 0.1f, 100.0f);
        PickResult result = new PickResult();

        // Outside: no pass, ready immediately, rendered, the view having considered it.
        uint outside = pick.Request(viewportKey, new PickRect(500, 500, 1, 1));
        graph.BeginFrame(0);
        pick.BeginFrame(0);
        Assert.Equal(0u, pick.DeclarePasses(graph, viewportKey, view, proj, 100, 100,
            TextureFormat.Depth32Float, 0, record, null));
        graph.EndFrame();
        Assert.True(pick.TryTakeResult(outside, result));
        Assert.True(result.Rendered);
        Assert.Empty(result.Hits);

        // Expiry: a request whose view never renders completes as NOT rendered after the window.
        uint orphan = pick.Request(viewportKey, new PickRect(1, 1, 1, 1));
        for (uint f = 0; f <= PickSystem.ExpireFrames; f++)
        {
            Assert.False(pick.TryTakeResult(orphan, result));
            pick.BeginFrame(f % 2);
        }

        Assert.True(pick.TryTakeResult(orphan, result));
        Assert.False(result.Rendered);
        Assert.Empty(result.Hits);

        // Cancel: a waiting request vanishes; the ids never answer.
        uint a = pick.Request(viewportKey, new PickRect(1, 1, 1, 1));
        uint b = pick.Request(viewportKey, new PickRect(2, 2, 3, 3));
        Assert.Equal(2u, pick.PendingCount(viewportKey));
        pick.Cancel(viewportKey);
        Assert.Equal(0u, pick.PendingCount(viewportKey));
        Assert.False(pick.IsPending(a));
        Assert.False(pick.IsPending(b));
        Assert.False(pick.TryTakeResult(a, result));
        Assert.False(pick.TryTakeResult(b, result));

        // Cancel of an in flight readback: it still retires, its result discarded.
        uint c = pick.Request(viewportKey, new PickRect(1, 1, 1, 1));
        graph.BeginFrame(0);
        pick.BeginFrame(0);
        Assert.Equal(1u, pick.DeclarePasses(graph, viewportKey, view, proj, 100, 100,
            TextureFormat.Depth32Float, 0, record, null));
        graph.EndFrame();
        pick.Cancel(viewportKey);
        Assert.False(pick.IsPending(c));
        pick.BeginFrame(1);
        pick.BeginFrame(0);
        Assert.False(pick.TryTakeResult(c, result));
        Assert.Equal(0u, pick.PendingTotal());
        device.WaitIdle();
    }
}
