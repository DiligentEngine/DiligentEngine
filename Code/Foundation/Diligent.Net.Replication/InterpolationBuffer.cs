using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Diligent.Core;

namespace Diligent.Net.Replication;

/// A per entity, per component timeline of received replicated states, sampled at a DELAYED render
/// time so low rate updates play back smoothly.
///
/// Delay agnostic: the caller passes the render time, being now minus its chosen interpolation
/// delay. Record on network receive; Sample each frame to write the interpolated fields onto the
/// live component. Genre neutral.
///
/// A SAMPLE IS A BOXED COPY of the component, where the Beef kept a flat byte copy and read the
/// fields back out at their offsets. There are no offsets here, so a sample is the box and the
/// fields come out through their FieldInfo. The box must not be shared with the live component:
/// `GetComponentBoxed` hands out a fresh copy each call, which is what Record is given.
public sealed class InterpolationBuffer
{
    private readonly Dictionary<uint, Dictionary<uint, List<TimedState>>> m_entities = [];

    /// How far back samples are kept. Older ones are pruned, except that the last two always
    /// survive: without a pair there is nothing to bracket a render time with.
    private double m_historyMs = 1000.0;

    public int TrackedEntities => m_entities.Count;

    public void SetHistoryMs(double milliseconds) => m_historyMs = milliseconds;

    /// Snapshots a component's state at timestampMs. The box is KEPT, so the caller hands over one
    /// nothing else writes to.
    public void Record(NetworkId id, uint componentTypeHash, double timestampMs, object? state)
    {
        if (state == null)
        {
            return;
        }

        if (!m_entities.TryGetValue(id.Value, out Dictionary<uint, List<TimedState>>? timelines))
        {
            timelines = [];
            m_entities[id.Value] = timelines;
        }

        if (!timelines.TryGetValue(componentTypeHash, out List<TimedState>? timeline))
        {
            timeline = [];
            timelines[componentTypeHash] = timeline;
        }

        timeline.Add(new TimedState(timestampMs, state));

        double cutoff = timestampMs - m_historyMs;
        while ((timeline.Count > 2) && (timeline[0].Time < cutoff))
        {
            timeline.RemoveAt(0);
        }
    }

    /// Writes the fields interpolated at renderTimeMs onto the boxed component. False when no
    /// samples exist; the caller stores the box back.
    ///
    /// Outside the buffered window the value CLAMPS to the earliest or latest sample. There is no
    /// extrapolation: a guess past the last known state is a position the server never had, and
    /// correcting it later is a visible snap.
    [RequiresUnreferencedCode("Writes a component's fields by reflection; see open question 6.")]
    public bool Sample(NetworkId id, uint componentTypeHash, double renderTimeMs, Type? type,
        object? destination)
    {
        if ((type == null) || (destination == null))
        {
            return false;
        }

        if (!m_entities.TryGetValue(id.Value, out Dictionary<uint, List<TimedState>>? timelines))
        {
            return false;
        }

        if (!timelines.TryGetValue(componentTypeHash, out List<TimedState>? samples)
            || (samples.Count == 0))
        {
            return false;
        }

        // The first sample at or after the render time.
        int after = samples.Count;
        for (int i = 0; i < samples.Count; i++)
        {
            if (samples[i].Time >= renderTimeMs)
            {
                after = i;
                break;
            }
        }

        TimedState a;
        TimedState b;
        float t = 0.0f;
        if (after == 0)
        {
            // Before the window: the earliest sample.
            a = samples[0];
            b = a;
        }
        else if (after >= samples.Count)
        {
            // After the window: the latest.
            a = samples[^1];
            b = a;
        }
        else
        {
            a = samples[after - 1];
            b = samples[after];
            double span = b.Time - a.Time;
            t = (span > 1e-9) ? (float)((renderTimeMs - a.Time) / span) : 0.0f;
        }

        foreach (FieldInfo field in ReplicatedLayout.Fields(type))
        {
            object? from = field.GetValue(a.State);
            object? to = field.GetValue(b.State);
            if ((from == null) || (to == null))
            {
                continue;
            }

            field.SetValue(destination, FieldInterpolation.Lerp(field.FieldType, from, to, t));
        }

        return true;
    }

    /// Drops every timeline: another scene, whose ids name other entities.
    public void Clear() => m_entities.Clear();

    /// Drops an entity's timelines, on despawn or disconnect.
    public void Forget(NetworkId id) => m_entities.Remove(id.Value);

    /// One received state and when it was captured. Named for what it is rather than `Sample`,
    /// which is the method that reads these.
    private sealed class TimedState
    {
        public TimedState(double time, object state)
        {
            Time = time;
            State = state;
        }

        public double Time { get; }

        public object State { get; }
    }
}

/// The small shared wire helpers: the component type tag, the prefab Guid, the entity record
/// flags, and the baseline key hash.
public static class ReplicationWire
{
    /// Entity record flags, shared by the snapshot and delta payloads.
    public const byte FlagRemoved = 1 << 0;

    /// First delivery to this peer: a prefab Guid follows.
    public const byte FlagSpawn = 1 << 1;

    /// Length prefixed UTF-8, for the component's SerializationTypeId.
    public static void WriteString(BitWriter writer, string text)
    {
        ArgumentNullException.ThrowIfNull(writer);

        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(text);
        writer.WriteVarU32((uint)bytes.Length);
        writer.WriteBytes(bytes);
    }

    public static string ReadString(BitReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        // Checked against the packet before the buffer is sized from it.
        uint count = reader.ReadByteCount();
        if ((count == 0) || !reader.Ok)
        {
            return string.Empty;
        }

        byte[] bytes = new byte[count];
        reader.ReadBytes(bytes);
        return System.Text.Encoding.UTF8.GetString(bytes);
    }

    /// The 16 raw bytes. The Beef said "not two u64 halves, because Beef's Guid does not expose
    /// them"; C#'s does not either, and TryWriteBytes is the framework's own way to the same
    /// sixteen.
    public static void WriteGuid(BitWriter writer, Guid value)
    {
        ArgumentNullException.ThrowIfNull(writer);

        Span<byte> bytes = stackalloc byte[16];
        _ = value.TryWriteBytes(bytes);
        writer.WriteBytes(bytes);
    }

    public static Guid ReadGuid(BitReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        Span<byte> bytes = stackalloc byte[16];
        reader.ReadBytes(bytes);
        return new Guid(bytes);
    }

    /// FNV-1a over the component's on disk type id: the delta baseline key.
    public static uint HashTypeId(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        uint hash = 2166136261;
        foreach (char c in text)
        {
            // Unchecked, because FNV overflows by design.
            hash ^= (byte)c;
            hash = unchecked(hash * 16777619);
        }

        return hash;
    }

    /// A stable NetworkId derived from an entity's authored Guid. Both peers load the SAME scene,
    /// so they compute the SAME id for the same entity with no hand authored ids. Never nought,
    /// which stays "unassigned".
    public static NetworkId DeterministicNetworkId(Guid id)
    {
        Span<byte> bytes = stackalloc byte[16];
        _ = id.TryWriteBytes(bytes);
        ulong low = BitConverter.ToUInt64(bytes[..8]);
        ulong high = BitConverter.ToUInt64(bytes[8..]);
        ulong hash = low ^ unchecked(high * 0x9E3779B97F4A7C15);
        hash ^= hash >> 32;
        uint value = (uint)hash;
        return new NetworkId((value == 0) ? 1 : value);
    }
}

/// Wiring the replication components into a scene, and the transform bridge between them and the
/// entity system.
public static class ReplicationScene
{
    /// THE net manager set for a scene, injected by the network subsystem at runtime and by
    /// headless scene consumers alike.
    public static void AddNetworkSceneManagers(Scenes.Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        _ = scene.AddSystem<NetworkComponentManager>();
        _ = scene.AddSystem<NetworkedTransformComponentManager>();
    }

    /// Server: copy each entity's live LOCAL transform INTO its NetworkedTransform, so the capture
    /// that follows sends the authoritative pose. Call before CaptureDelta or CaptureSnapshot.
    public static void CaptureEntityTransforms(Scenes.Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        NetworkedTransformComponentManager? manager =
            scene.GetSystem<NetworkedTransformComponentManager>();
        manager?.ForEachEdit((ref NetworkedTransform component, Scenes.EntityHandle entity) =>
        {
            // An effectively inactive entity's replicated state FREEZES. It stays in snapshots,
            // because existence and identity are not simulation, and the flag itself is not
            // replicated.
            if (!scene.IsEffectivelyActive(entity))
            {
                return;
            }

            Transform transform = scene.GetLocalTransform(entity);
            component.Position = transform.Position;
            component.Rotation = transform.Rotation;
            component.Scale = transform.Scale;
        });
    }

    /// Client: write each NetworkedTransform, already interpolated by SampleInterpolation, BACK
    /// onto its entity's LOCAL transform, so the visual follows the replicated pose.
    public static void ApplyEntityTransforms(Scenes.Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        NetworkedTransformComponentManager? manager =
            scene.GetSystem<NetworkedTransformComponentManager>();
        manager?.ForEach((ref NetworkedTransform component, Scenes.EntityHandle entity) =>
        {
            // Frozen locally too: the flag is scene data on both sides.
            if (!scene.IsEffectivelyActive(entity))
            {
                return;
            }

            scene.SetLocalTransform(entity,
                new Transform(component.Position, component.Rotation, component.Scale));
        });
    }
}
