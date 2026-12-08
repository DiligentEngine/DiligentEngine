using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Profiling;
using Xunit;

namespace Diligent.Render.Tests;

/// The bytes a frame writes for the GPU: the rings are mapped memory the device's counters never
/// see, so the mesh renderer publishes them as profiler counters for a measurement to read.
///
/// It joins the shared collection: the global profiler is PROCESS WIDE, and a frame's record
/// takes the LAST value set for a counter, so a renderer finishing a frame in another class
/// while this one is armed would publish its own bytes over these.
[Collection(SharedGlobals.Name)]
public sealed class FrameBytesTests
{
    [Fact]
    public void AFramePublishesTheBytesItWroteForTheGpuWhileTheProfilerRecords()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        if (!fixture.Ready)
        {
            return;
        }

        using MeshRenderer renderer = new MeshRenderer(fixture.Device!, fixture.Shaders!,
            fixture.PsoCache!, fixture.Materials!, 2);
        if (renderer.Initialize().IsError)
        {
            return;
        }

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MaterialPresets.CreatePbr("lit", new Float4(1, 1, 1, 1), 0.0f, 0.5f);
        using ExtractedScene scene = new ExtractedScene();
        MeshRenderData rd = scene.Add<MeshRenderData>();
        rd.WorldRadius = 1.0f;
        rd.Mesh = cube;
        rd.Material = material;
        rd.RendererId = renderer.RendererId;
        rd.Category = RenderCategories.Opaque;
        DrawItem item = new DrawItem(0, rd);
        DrawItem[] items = [item];
        ExtractedScene[] scenes = [scene];

        bool installed = !GlobalProfiler.Has;
        if (installed)
        {
            GlobalProfiler.Init(new Profiler());
        }

        Profiler profiler = GlobalProfiler.Current!;
        profiler.Arm();
        try
        {
            profiler.BeginFrame();
            renderer.PrepareFrame(1, 0);
            renderer.UploadSkinning(scenes, fixture.Encoder);
            List<ResolvedDraw> draws = [];
            renderer.Resolve(new RenderRecordContext(), items, draws);
            renderer.FinishFrame();
            profiler.EndFrame();

            FrameRecord? frame = profiler.LatestFrame;
            Assert.NotNull(frame);

            // One lone mesh: one instance record (copied into the table) and its draw offsets,
            // and no bones.
            Assert.Equal(Unsafe.SizeOf<MeshInstanceData>(), Counter(profiler, frame,
                "mesh.instances bytes"));
            Assert.Equal(Unsafe.SizeOf<MeshDrawOffsets>(), Counter(profiler, frame,
                "mesh.offsets bytes"));
            Assert.Equal(0.0, Counter(profiler, frame, "mesh.bones bytes"));

            // The view's block.
            Assert.True(Counter(profiler, frame, "mesh.views bytes") > 0.0);

            // The instance upload is named, each of its parts inside it, so a measurement can
            // weigh them.
            int outer = Depth(profiler, frame, "mesh.instances");
            Assert.True(outer >= 0);
            Assert.Equal(outer + 1, Depth(profiler, frame, "mesh.instances.claim"));
            Assert.Equal(outer + 1, Depth(profiler, frame, "mesh.instances.refresh"));
            Assert.Equal(outer + 1, Depth(profiler, frame, "mesh.instances.mark"));
            Assert.Equal(outer + 1, Depth(profiler, frame, "mesh.instances.end"));
            Assert.Equal(outer + 1, Depth(profiler, frame, "mesh.instances.upload"));
        }
        finally
        {
            profiler.Disarm();
            if (installed)
            {
                GlobalProfiler.Shutdown();
            }
        }
    }

    private static double Counter(Profiler profiler, FrameRecord frame, string name)
    {
        foreach (CounterValue value in frame.Counters)
        {
            if (profiler.Counters[(int)value.Counter].Name == name)
            {
                return value.Value;
            }
        }

        return -1.0;
    }

    private static int Depth(Profiler profiler, FrameRecord frame, string name)
    {
        foreach (ThreadFrame thread in frame.Threads)
        {
            foreach (ScopeEvent scopeEvent in thread.Scopes)
            {
                if (profiler.NameOf(scopeEvent.Name) == name)
                {
                    return (int)scopeEvent.Depth;
                }
            }
        }

        return -1;
    }
}
