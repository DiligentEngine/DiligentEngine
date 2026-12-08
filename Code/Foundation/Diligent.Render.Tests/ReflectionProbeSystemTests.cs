using System;
using Diligent.Core;
using Diligent.RHI;
using Xunit;

namespace Diligent.Render.Tests;

/// The probe system's per scene record ranges and its capture queue.
public sealed class ReflectionProbeSystemTests
{
    private static ReflectionProbe Probe(ulong key, Float3 center)
    {
        ReflectionProbe probe = new ReflectionProbe
        {
            Key = key,
            Center = center,
        };

        return probe;
    }

    /// A frame can render several scenes, and each scene's probes land as a CONTIGUOUS RANGE
    /// in one record buffer. Assigning must not reset, or only the last scene's probes would
    /// be visible at all.
    [Fact]
    public void EachScenesProbesGetTheirOwnRange()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        if (!fixture.Ready)
        {
            return;
        }

        using ReflectionProbeSystem probes = new ReflectionProbeSystem(fixture.Device!,
            fixture.Shaders!);
        Assert.True(probes.Initialize().IsOk);

        using ExtractedScene sceneA = new ExtractedScene();
        using ExtractedScene sceneB = new ExtractedScene();

        ReflectionProbe[] listA = [Probe(1, new Float3(0, 1, 0))];
        ReflectionProbe[] listB =
        [
            Probe(2, new Float3(5, 1, 0)),
            Probe(3, new Float3(9, 1, 0)),
        ];

        listB[1].HalfExtents = new Float3(2, 3, 4);
        listB[1].BlendDistance = 0.5f;
        listB[1].Intensity = 0.75f;
        listB[1].Priority = 7;
        listB[1].Parallax = false;

        probes.BeginFrame();
        _ = probes.Assign(sceneA, listA);
        _ = probes.Assign(sceneB, listB);

        // The SAME scene through a second view is a no op, not a second range.
        _ = probes.Assign(sceneA, listA);

        Assert.Equal(3u, probes.ActiveCount);
        Assert.Equal(0u, probes.RangeFor(sceneA).Base);
        Assert.Equal(1u, probes.RangeFor(sceneA).Count);
        Assert.Equal(1u, probes.RangeFor(sceneB).Base);
        Assert.Equal(2u, probes.RangeFor(sceneB).Count);

        using ExtractedScene unknown = new ExtractedScene();
        Assert.Equal(0u, probes.RangeFor(unknown).Count);

        // Each record holds its probe by name, as lighting.hlsli reads it (the box from the
        // centre and the half extents; the slice is the probe's slot in the array).
        Assert.Equal(3, probes.CpuProbes.Length);
        GpuProbe record = probes.CpuProbes[2];
        Assert.Equal(9.0f, record.Center.X);
        Assert.Equal(0.75f, record.Intensity);
        Assert.Equal(7.0f, record.BoxMin.X);
        Assert.Equal(-4.0f, record.BoxMin.Z);
        Assert.Equal(4.0f, record.BoxMax.Y);
        Assert.Equal(0.5f, record.BlendDistance);
        Assert.Equal(7.0f, record.Priority);
        Assert.Equal(0.0f, record.Parallax);

        // The default box projects.
        Assert.Equal(1.0f, probes.CpuProbes[1].Parallax);
        Assert.True(record.MipCount > 0.0f);

        // Each probe its own cube.
        Assert.NotEqual(record.Slice, probes.CpuProbes[1].Slice);
    }

    /// A capture renders the probe's OWNING scene: a probe in one scene must never bake
    /// another's geometry.
    [Fact]
    public void ACaptureCarriesItsOwnScene()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        if (!fixture.Ready)
        {
            return;
        }

        using ReflectionProbeSystem probes = new ReflectionProbeSystem(fixture.Device!,
            fixture.Shaders!);
        Assert.True(probes.Initialize().IsOk);

        using ExtractedScene sceneA = new ExtractedScene();
        using ExtractedScene sceneB = new ExtractedScene();

        ReflectionProbe[] listA = [Probe(1, new Float3(0, 1, 0))];
        ReflectionProbe[] listB =
        [
            Probe(2, new Float3(5, 1, 0)),
            Probe(3, new Float3(9, 1, 0)),
        ];

        probes.BeginFrame();
        _ = probes.Assign(sceneA, listA);
        _ = probes.Assign(sceneB, listB);

        Assert.Equal(3, probes.Captures.Length);
        foreach (ProbeCaptureTask task in probes.Captures)
        {
            Assert.Same((task.Slot == 0) ? sceneA : sceneB, task.Scene);
        }
    }

    /// A static probe is captured once: from the next frame on it asks for no capture. A
    /// capture run again in each startup frame made every game's first seconds crawl on a
    /// phone.
    [Fact]
    public void AStaticProbeIsCapturedOnce()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        if (!fixture.Ready)
        {
            return;
        }

        IDevice device = fixture.Device!;
        using ReflectionProbeSystem probes = new ReflectionProbeSystem(device,
            fixture.Shaders!);
        Assert.True(probes.Initialize().IsOk);

        using ExtractedScene sceneA = new ExtractedScene();
        using ExtractedScene sceneB = new ExtractedScene();
        ReflectionProbe[] listA = [Probe(1, new Float3(0, 1, 0))];
        ReflectionProbe[] listB =
        [
            Probe(2, new Float3(5, 1, 0)),
            Probe(3, new Float3(9, 1, 0)),
        ];

        probes.BeginFrame();
        _ = probes.Assign(sceneA, listA);
        _ = probes.Assign(sceneB, listB);

        Assert.Equal(3, probes.Captures.Length);
        foreach (ProbeCaptureTask task in probes.Captures)
        {
            probes.MarkCaptured(task.Slot);
        }

        probes.BeginFrame();
        _ = probes.Assign(sceneA, listA);
        _ = probes.Assign(sceneB, listB);
        Assert.True(probes.Captures.IsEmpty);

        // And the ranges came back identical, the layout being rebuilt the same way.
        Assert.Equal(1u, probes.RangeFor(sceneB).Base);

        // A capture request (a Manual probe's Capture()) recaptures that probe once, then it
        // is quiet again: Manual captured only at the start, with no way to ask again.
        listA[0].Update = ProbeUpdateMode.Manual;
        listA[0].CaptureRequest++;
        probes.BeginFrame();
        _ = probes.Assign(sceneA, listA);
        _ = probes.Assign(sceneB, listB);
        Assert.Equal(1, probes.Captures.Length);
        Assert.Same(sceneA, probes.Captures[0].Scene);
        probes.MarkCaptured(probes.Captures[0].Slot);
        probes.BeginFrame();
        _ = probes.Assign(sceneA, listA);
        _ = probes.Assign(sceneB, listB);
        Assert.True(probes.Captures.IsEmpty);

        // Another resolution (a quality level's environment tier): the next frame remakes both
        // arrays at it, destroying the old ones (the device keeps them while frames in flight
        // sample them), and every probe is captured again, once.
        TextureViewHandle oldPrefilter = probes.PrefilterArrayView;
        TextureViewHandle oldCaptured = probes.CapturedSampleView;
        Assert.Equal(128u, device.Describe(device.TextureOf(probes.PrefilterArrayView))!
            .Value.Width);
        probes.SetResolution(64);
        probes.BeginFrame();
        _ = probes.Assign(sceneA, listA);
        _ = probes.Assign(sceneB, listB);
        Assert.Equal(64u, device.Describe(device.TextureOf(probes.PrefilterArrayView))!
            .Value.Width);
        Assert.Equal(64u, device.Describe(device.TextureOf(probes.CapturedSampleView))!
            .Value.Width);
        Assert.Equal(64u, probes.Resolution);

        // The old arrays and their views are gone.
        Assert.False(device.IsLive(oldPrefilter));
        Assert.False(device.IsLive(oldCaptured));
        Assert.Equal(3, probes.Captures.Length);
        foreach (ProbeCaptureTask task in probes.Captures)
        {
            probes.MarkCaptured(task.Slot);
        }

        probes.BeginFrame();
        _ = probes.Assign(sceneA, listA);
        _ = probes.Assign(sceneB, listB);
        Assert.True(probes.Captures.IsEmpty);
    }

    /// A probe keeps its SLICE from frame to frame, keyed on its own tag, which is what lets a
    /// static one be captured once and cached.
    [Fact]
    public void AProbeKeepsItsSliceAcrossFrames()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        if (!fixture.Ready)
        {
            return;
        }

        using ReflectionProbeSystem probes = new ReflectionProbeSystem(fixture.Device!,
            fixture.Shaders!);
        Assert.True(probes.Initialize().IsOk);

        using ExtractedScene scene = new ExtractedScene();
        ReflectionProbe[] list =
        [
            Probe(7, new Float3(0, 1, 0)),
            Probe(9, new Float3(4, 1, 0)),
        ];

        probes.BeginFrame();
        _ = probes.Assign(scene, list);
        float sliceA = probes.CpuProbes[0].Slice;
        float sliceB = probes.CpuProbes[1].Slice;

        // A second frame, with the probes given in the OTHER order.
        ReflectionProbe[] swapped = [list[1], list[0]];
        probes.BeginFrame();
        _ = probes.Assign(scene, swapped);

        // The slices follow the KEYS rather than the order they were handed over.
        Assert.Equal(sliceB, probes.CpuProbes[0].Slice);
        Assert.Equal(sliceA, probes.CpuProbes[1].Slice);
    }

    /// A slot goes back when its probe is gone. Slots were claimed for good, so once MaxProbes
    /// keys had ever been seen (probes deleted and added in the editor, levels loaded one after
    /// another) every new probe was dropped.
    [Fact]
    public void TheSlotOfAProbeGoneGoesToTheNextProbe()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        if (!fixture.Ready)
        {
            return;
        }

        using ReflectionProbeSystem probes = new ReflectionProbeSystem(fixture.Device!,
            fixture.Shaders!);
        Assert.True(probes.Initialize().IsOk);

        const uint Max = ReflectionProbeSystem.MaxProbes;
        using ExtractedScene level = new ExtractedScene();
        ReflectionProbe[] first = new ReflectionProbe[Max];
        for (uint i = 0; i < Max; i++)
        {
            first[i] = Probe(100 + i, new Float3(i, 1, 0));
        }

        probes.BeginFrame();
        _ = probes.Assign(level, first);
        Assert.Equal(Max, probes.ActiveCount);
        foreach (ProbeCaptureTask task in probes.Captures)
        {
            probes.MarkCaptured(task.Slot);
        }

        // While every slot holds a probe of this frame, one more has nowhere to go.
        using ExtractedScene other = new ExtractedScene();
        ReflectionProbe[] extra = [Probe(999, new Float3(0, 0, 0))];
        probes.BeginFrame();
        _ = probes.Assign(level, first);
        _ = probes.Assign(other, extra);
        Assert.Equal(0u, probes.RangeFor(other).Count);

        // The probe in slot 3 is deleted: the next frame's new probe takes its slot and
        // captures into it; the others keep theirs and are not captured again.
        float freedSlice = probes.CpuProbes[3].Slice;
        first[3].Key = 500;
        probes.BeginFrame();
        _ = probes.Assign(level, first);
        Assert.Equal(Max, probes.ActiveCount);
        Assert.Equal(freedSlice, probes.CpuProbes[3].Slice);
        Assert.Equal(1, probes.Captures.Length);
        Assert.Equal(freedSlice, probes.Captures[0].Slot);
        probes.MarkCaptured(probes.Captures[0].Slot);

        // A scene that stops drawing gives its slots up in the order its probes were last seen.
        probes.BeginFrame();
        _ = probes.Assign(level, first.AsSpan(0, (int)Max - 1));
        probes.BeginFrame();
        _ = probes.Assign(other, extra);
        Assert.Equal(1u, probes.ActiveCount);
        Assert.Equal(Max - 1, probes.CpuProbes[0].Slice);
        Assert.Equal(1, probes.Captures.Length);
    }
}
