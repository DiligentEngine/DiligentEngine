using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Materials;
using Diligent.Materials.Resource;

namespace Diligent.Editor.Materials;

/// The material page's edits on a MaterialSource, kept off the page so they run headless: the
/// packed uniform defaults by property name (an `Effect.Property` name reaching the effect group's
/// values instead), the texture slot table, and the binary snapshot the undo command carries.
///
/// The Beef read and wrote these through `void*` and `MemCpy`; here each accessor takes or gives
/// the value's own bytes as a span, and the packed blob is reached through
/// `CollectionsMarshal.AsSpan`, as the port's other packed readers do.
public static class MaterialSourceEdit
{
    /// Copies the named property's default out of the packed blob into `outValue`; false,
    /// `outValue` untouched, when the property is absent or the blob too short.
    public static bool ReadUniform(MaterialSource source, string name, Span<byte> outValue)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(name);

        Span<byte> values = EffectValue(source, name, outValue.Length);
        if (!values.IsEmpty)
        {
            values.CopyTo(outValue);
            return true;
        }

        if (Material.SplitEffectPropertyName(name, out _, out _))
        {
            // No such group, or parameter: never a shader property of that name.
            return false;
        }

        int index = IndexOf(source, name);
        if (index < 0)
        {
            return false;
        }

        int offset = (index < source.PropertyOffsets.Count) ? (int)source.PropertyOffsets[index] : 0;
        if ((offset + outValue.Length) > source.UniformDefaults.Count)
        {
            return false;
        }

        CollectionsMarshal.AsSpan(source.UniformDefaults).Slice(offset, outValue.Length)
            .CopyTo(outValue);
        return true;
    }

    public static bool WriteUniform(MaterialSource source, string name, ReadOnlySpan<byte> value)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(name);

        Span<byte> values = EffectValue(source, name, value.Length);
        if (!values.IsEmpty)
        {
            value.CopyTo(values);
            return true;
        }

        if (Material.SplitEffectPropertyName(name, out _, out _))
        {
            return false;
        }

        int index = IndexOf(source, name);
        if (index < 0)
        {
            return false;
        }

        int offset = (index < source.PropertyOffsets.Count) ? (int)source.PropertyOffsets[index] : 0;
        if ((offset + value.Length) > source.UniformDefaults.Count)
        {
            return false;
        }

        value.CopyTo(CollectionsMarshal.AsSpan(source.UniformDefaults).Slice(offset, value.Length));
        return true;
    }

    public static float ReadFloat(MaterialSource source, string name, float fallback = 0.0f)
    {
        float value = fallback;
        _ = ReadUniform(source, name, MemoryMarshal.AsBytes(new Span<float>(ref value)));
        return value;
    }

    public static Float4 ReadFloat4(MaterialSource source, string name) =>
        ReadFloat4(source, name, new Float4(1, 1, 1, 1));

    public static Float4 ReadFloat4(MaterialSource source, string name, Float4 fallback)
    {
        Float4 value = fallback;
        _ = ReadUniform(source, name, MemoryMarshal.AsBytes(new Span<Float4>(ref value)));
        return value;
    }

    public static bool WriteFloat(MaterialSource source, string name, float value) =>
        WriteUniform(source, name, MemoryMarshal.AsBytes(new Span<float>(ref value)));

    public static bool WriteFloat4(MaterialSource source, string name, Float4 value) =>
        WriteUniform(source, name, MemoryMarshal.AsBytes(new Span<Float4>(ref value)));

    /// The texture bound to `slot`, nil when the slot is unbound.
    public static Guid TextureFor(MaterialSource source, string slot)
    {
        ArgumentNullException.ThrowIfNull(source);

        for (int i = 0; (i < source.TextureSlots.Count) && (i < source.TextureIds.Count); i++)
        {
            if (source.TextureSlots[i] == slot)
            {
                return source.TextureIds[i];
            }
        }

        return Guid.Empty;
    }

    /// Binds `id` to `slot`, adding the slot when it is new; a nil id unbinds it, dropping the slot
    /// entirely so the source stays the sparse table the cook expects.
    public static void SetTexture(MaterialSource source, string slot, Guid id)
    {
        ArgumentNullException.ThrowIfNull(source);

        for (int i = 0; i < source.TextureSlots.Count; i++)
        {
            if (source.TextureSlots[i] != slot)
            {
                continue;
            }

            if (id == Guid.Empty)
            {
                source.TextureSlots.RemoveAt(i);
                if (i < source.TextureIds.Count)
                {
                    source.TextureIds.RemoveAt(i);
                }
            }
            else if (i < source.TextureIds.Count)
            {
                source.TextureIds[i] = id;
            }
            else
            {
                source.TextureIds.Add(id);
            }

            return;
        }

        if (id == Guid.Empty)
        {
            return;
        }

        source.TextureSlots.Add(slot);
        source.TextureIds.Add(id);
    }

    /// The whole source as its binary form, what an undo step keeps.
    public static void Snapshot(MaterialSource source, List<byte> outBlob)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(outBlob);

        outBlob.Clear();
        Diligent.Core.IO.MemoryStream stream = new Diligent.Core.IO.MemoryStream();
        BinarySerializer ar = new BinarySerializer(stream, SerializeMode.Write);
        ((ISerializable)source).Serialize(ar);
        outBlob.AddRange(stream.Bytes);
    }

    /// Restores a snapshot over `source`.
    public static void Apply(MaterialSource source, ReadOnlySpan<byte> blob)
    {
        ArgumentNullException.ThrowIfNull(source);

        Diligent.Core.IO.MemoryStream stream = new Diligent.Core.IO.MemoryStream();
        _ = stream.Write(blob);
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer ar = new BinarySerializer(stream, SerializeMode.Read);
        ((ISerializable)source).Serialize(ar);
    }

    /// Where the parameter `Effect.Property` names sits in its group's values, when the group holds
    /// `bytes` of it; empty for any other name.
    private static Span<byte> EffectValue(MaterialSource source, string name, int bytes)
    {
        if (!Material.SplitEffectPropertyName(name, out string effect, out string parameter))
        {
            return Span<byte>.Empty;
        }

        foreach (MaterialEffectGroupSource group in source.Effects)
        {
            if (group.Name != effect)
            {
                continue;
            }

            for (int i = 0; (i < group.PropertyNames.Count) && (i < group.PropertyOffsets.Count);
                i++)
            {
                if ((group.PropertyNames[i] == parameter)
                    && (((int)group.PropertyOffsets[i] + bytes) <= group.Values.Count))
                {
                    return CollectionsMarshal.AsSpan(group.Values)
                        .Slice((int)group.PropertyOffsets[i], bytes);
                }
            }

            return Span<byte>.Empty;
        }

        return Span<byte>.Empty;
    }

    private static int IndexOf(MaterialSource source, string name)
    {
        for (int i = 0; i < source.PropertyNames.Count; i++)
        {
            if (source.PropertyNames[i] == name)
            {
                return i;
            }
        }

        return -1;
    }
}
