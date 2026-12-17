using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Render;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Render.Tests;

/// A caller asks a probe to capture with Capture(); the request count rides the extracted probe
/// to the probe system, which recaptures on a count it has not seen.
public sealed class ReflectionProbeCaptureTests
{
    [Fact]
    public void ACaptureRequestReachesTheExtractedProbe()
    {
        using Scene scene = new Scene("probe-capture");
        ReflectionProbeComponentManager probes =
            scene.AddSystem<ReflectionProbeComponentManager>();
        EntityHandle entity = scene.CreateEntity("probe");
        probes.Add(entity).Update = ProbeUpdateMode.Manual;
        scene.UpdateTransforms();

        using ExtractedScene before = new ExtractedScene();
        RenderExtract.ExtractReflectionProbesInto(scene, before);
        Assert.Equal(1, before.ReflectionProbes.Length);
        uint requested = before.ReflectionProbes[0].CaptureRequest;

        probes.Edit(entity).Capture();
        using ExtractedScene after = new ExtractedScene();
        RenderExtract.ExtractReflectionProbesInto(scene, after);
        Assert.Equal(1, after.ReflectionProbes.Length);
        Assert.NotEqual(requested, after.ReflectionProbes[0].CaptureRequest);
    }

    /// A version 1 probe stored a per-probe resolution between intensity and priority; version 2
    /// has none. It loads through the manager, which accepts version 1 as well as the current
    /// one, and the fields after the resolution land where they belong, with nothing past them
    /// read.
    [Fact]
    public void AVersionOneProbeReadsItsResolutionDropped()
    {
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            VersionedPayload.Begin(writer, TypeId.Of("reflection_probe"), 1);
            writer.Key("halfExtents");
            Float3 halfExtents = new Float3(3.0f, 2.0f, 4.0f);
            Serialize(writer, ref halfExtents);
            float blendDistance = 0.5f;
            SerializeValue(writer, "blendDistance", ref blendDistance);
            float intensity = 1.5f;
            SerializeValue(writer, "intensity", ref intensity);
            uint resolution = 256;
            SerializeValue(writer, "resolution", ref resolution);
            uint priority = 7;
            SerializeValue(writer, "priority", ref priority);
            uint update = (uint)ProbeUpdateMode.Manual;
            SerializeValue(writer, "update", ref update);
            bool parallax = false;
            SerializeValue(writer, "parallax", ref parallax);
            bool enabled = true;
            SerializeValue(writer, "enabled", ref enabled);
            VersionedPayload.End(writer);
            uint written = 77;
            SerializeValue(writer, "trailing", ref written);
            Assert.True(writer.IsOk);
        }

        using Scene scene = new Scene("probe-v1");
        ReflectionProbeComponentManager probes =
            scene.AddSystem<ReflectionProbeComponentManager>();
        EntityHandle entity = scene.CreateEntity("probe");
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        probes.ReadComponent(reader, entity);
        uint trailing = 0;
        SerializeValue(reader, "trailing", ref trailing);

        // A version 1 record loads.
        Assert.True(reader.IsOk);
        ref readonly ReflectionProbeComponent probe = ref probes.Get(entity);
        Assert.False(Unsafe.IsNullRef(in probe));
        Assert.Equal(4.0f, probe.HalfExtents.Z);
        Assert.Equal(1.5f, probe.Intensity);
        Assert.Equal(7u, probe.Priority);
        Assert.Equal(ProbeUpdateMode.Manual, probe.Update);
        Assert.False(probe.Parallax);

        // Nothing past the version 1 fields was consumed.
        Assert.Equal(77u, trailing);
    }
}
