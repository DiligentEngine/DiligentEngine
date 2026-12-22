using System;
using System.Collections.Generic;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Scenes;

namespace Diligent.Engine.Behavior;

/// A networked entity's behaviours keep their replicated properties the same on every peer: the
/// host writes their live values and a peer writes them back in, through the property's own setter
/// when the instance runs and as an override for an instance made later. A behaviour is matched by
/// its SLOT and its CLASS, so a value never reaches a different class.
///
/// The bytes, the manager's own format: a count, then each entry as { u32 slot, u64 class name
/// hash, u64 property hash, the value by its kind }.
internal static class BehaviorReplication
{
    public static bool Write(BehaviorComponentManager components, EntityHandle entity,
        List<byte> outState)
    {
        ArgumentNullException.ThrowIfNull(components);
        ArgumentNullException.ThrowIfNull(outState);

        outState.Clear();
        if (!components.Has(entity))
        {
            return false;
        }

        List<AttachedBehavior>? attached = components.Get(entity).Behaviors;
        if (attached == null)
        {
            return false;
        }

        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);
        uint count = 0;

        // Patched below, once the entries are counted.
        _ = writer.Write(count);
        for (int slot = 0; slot < attached.Count; slot++)
        {
            AttachedBehavior behavior = attached[slot];
            BehaviorClass? behaviorClass = ClassOf(components, behavior);
            if (behaviorClass == null)
            {
                continue;
            }

            ulong classHash = Hashing.HashText(behaviorClass.ClassName);
            foreach (BehaviorPropertyBinding binding in Replicated(behavior))
            {
                _ = writer.Write((uint)slot);
                _ = writer.Write(classHash);
                _ = writer.Write(binding.Hash);
                BehaviorValueIo.Write(writer, binding.Read(), components.Scene);
                count++;
            }

            // An instance that has not been made yet has no declarations to read, so the author's
            // values stand in: that is what a peer would apply anyway.
            if (behavior.Instance == null)
            {
                foreach (BehaviorPropertyDescriptor property in behaviorClass.Properties)
                {
                    if (!property.Replicated)
                    {
                        continue;
                    }

                    BehaviorPropertyOverride? over = behavior.FindOverride(property.Hash);
                    _ = writer.Write((uint)slot);
                    _ = writer.Write(classHash);
                    _ = writer.Write(property.Hash);
                    BehaviorValueIo.Write(writer, (over != null) ? over.Value : property.Default,
                        components.Scene);
                    count++;
                }
            }
        }

        if (count == 0)
        {
            return false;
        }

        ReadOnlySpan<byte> bytes = stream.Bytes;
        outState.AddRange(bytes);

        // The count, now that it is known, over the placeholder at the front.
        Span<byte> patched = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(outState);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(patched, count);
        return writer.IsOk;
    }

    public static void Read(BehaviorComponentManager components, EntityHandle entity,
        ReadOnlySpan<byte> state)
    {
        ArgumentNullException.ThrowIfNull(components);

        if (!components.Has(entity))
        {
            return;
        }

        List<AttachedBehavior>? attached = components.Get(entity).Behaviors;
        if (attached == null)
        {
            return;
        }

        MemoryStream stream = new MemoryStream();
        _ = stream.Write(state);
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        BinaryReader reader = new BinaryReader(stream);
        if (!reader.Read(out uint count))
        {
            return;
        }

        for (uint i = 0; i < count; i++)
        {
            if (!reader.Read(out uint slot) || !reader.Read(out ulong classHash)
                || !reader.Read(out ulong propertyHash)
                || !BehaviorValueIo.Read(reader, components.Scene, out BehaviorValue value))
            {
                return;
            }

            if (slot >= (uint)attached.Count)
            {
                continue;
            }

            AttachedBehavior behavior = attached[(int)slot];
            BehaviorClass? behaviorClass = ClassOf(components, behavior);

            // The slot holds another class on this peer: the value is not for it.
            if ((behaviorClass == null)
                || (Hashing.HashText(behaviorClass.ClassName) != classHash))
            {
                continue;
            }

            if (behavior.Instance != null)
            {
                BehaviorPropertyBinding? binding =
                    behavior.Instance.Properties.FindByHash(propertyHash);
                if ((binding != null) && binding.Replicated)
                {
                    binding.Write(value);
                    continue;
                }
            }

            // No instance yet, or it does not expose the property: kept as an override, so an
            // instance made later starts at the value the host sent.
            behavior.SetOverride(propertyHash, value);
        }
    }

    /// The replicated bindings of a live instance, in declaration order.
    private static IEnumerable<BehaviorPropertyBinding> Replicated(AttachedBehavior behavior)
    {
        if (behavior.Instance == null)
        {
            yield break;
        }

        foreach (BehaviorPropertyBinding binding in behavior.Instance.Properties.Bindings)
        {
            if (binding.Replicated)
            {
                yield return binding;
            }
        }
    }

    /// The class a behaviour's instance was built from, or with no instance yet the one its name
    /// finds on the scene's host.
    private static BehaviorClass? ClassOf(BehaviorComponentManager components,
        AttachedBehavior behavior) =>
        behavior.BoundClass ?? components.System?.Host?.FindClass(behavior.BehaviorClass);
}
