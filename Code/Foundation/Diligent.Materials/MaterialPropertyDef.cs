using System;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Materials;

/// One declared property: its name, its kind, and where its bytes sit.
///
/// The Beef's Name was a VIEW into the owning material's own name storage, so it lived exactly as
/// long as the material did and "copying a def out of a material and outliving it leaves a
/// dangling view". A C# string is a reference the collector keeps alive, so a def copied out of a
/// material is simply still valid and the warning has nothing to warn about.
public struct MaterialPropertyDef
{
    public string Name;
    public MaterialPropertyType Type;

    /// The ordinal in the material's binding space.
    public uint Binding;

    /// Byte offset into the uniform buffer. Meaningless for a texture or a sampler.
    public uint Offset;

    public uint Size;

    public MaterialPropertyDef()
    {
        Name = string.Empty;
        Type = MaterialPropertyType.Float;
    }

    public readonly bool IsTexture =>
        (Type == MaterialPropertyType.Texture2D) || (Type == MaterialPropertyType.TextureCube);

    public readonly bool IsSampler => Type == MaterialPropertyType.Sampler;

    /// Everything that carries uniform data, which is everything that is not a bound object.
    public readonly bool IsUniform => !IsTexture && !IsSampler;

    /// An authored colour, decoded on its way to the GPU (MaterialUniforms.EncodeForGpu).
    public readonly bool IsColor =>
        (Type == MaterialPropertyType.Color) || (Type == MaterialPropertyType.ColorHdr);

    /// The PACKED size of a uniform kind, and zero for a texture or a sampler, which carry no
    /// uniform data at all.
    public static uint SizeOf(MaterialPropertyType type) =>
        type switch
        {
            MaterialPropertyType.Float or MaterialPropertyType.Int => 4,
            MaterialPropertyType.Float2 or MaterialPropertyType.Int2 => 8,
            MaterialPropertyType.Float3 or MaterialPropertyType.Int3 => 12,
            MaterialPropertyType.Float4 or MaterialPropertyType.Int4
                or MaterialPropertyType.Color or MaterialPropertyType.ColorHdr => 16,
            MaterialPropertyType.Matrix4x4 => 64,
            _ => 0,
        };
}

/// Which of a material's properties an instance has overridden.
///
/// A 128 bit set rather than a list, because the question asked of it is "is this one overridden"
/// on every property of every instance the renderer touches, and that wants to be a shift and a
/// test.
///
/// A property past 128 cannot be recorded and reads as NOT overridden, so it falls back to the
/// material's default. A material with that many properties is a different problem.
public struct PropertyOverrideMask
{
    public ulong Low;
    public ulong High;

    public void Set(int index)
    {
        if (index < 64)
        {
            Low |= 1UL << index;
        }
        else if (index < 128)
        {
            High |= 1UL << (index - 64);
        }
    }

    public void Clear(int index)
    {
        if (index < 64)
        {
            Low &= ~(1UL << index);
        }
        else if (index < 128)
        {
            High &= ~(1UL << (index - 64));
        }
    }

    public readonly bool IsSet(int index)
    {
        if (index < 0)
        {
            return false;
        }

        if (index < 64)
        {
            return (Low & (1UL << index)) != 0;
        }

        if (index < 128)
        {
            return (High & (1UL << (index - 64))) != 0;
        }

        return false;
    }

    public void Reset()
    {
        Low = 0;
        High = 0;
    }

    public readonly bool HasAny => (Low != 0) || (High != 0);
}

/// Where a material's colours meet the GPU.
public static class MaterialUniforms
{
    /// The uniform bytes a shader receives: the authored bytes as they are, except each colour
    /// property, which is authored sRGB and decoded to linear here (a ColorHdr's rgb also scaled
    /// by its intensity, its w set to one). The one place a material's colours meet the GPU, like
    /// the hardware decode of an sRGB texture.
    ///
    /// Over any declared set: a material's properties, or one of its effect groups'. The
    /// convenience overload taking a Material is beside Material itself.
    ///
    /// The Beef took a raw `uint8*` for the destination and promised it held at least as many
    /// bytes as the source. A span carries its own length, so the promise is checked rather than
    /// documented.
    public static void EncodeForGpu(ReadOnlySpan<MaterialPropertyDef> properties,
        ReadOnlySpan<byte> authored, Span<byte> gpu)
    {
        authored.CopyTo(gpu);

        foreach (MaterialPropertyDef def in properties)
        {
            if (!def.IsColor || (((int)def.Offset + Float4Size) > authored.Length))
            {
                continue;
            }

            Float4 c = MemoryMarshal.Read<Float4>(authored[(int)def.Offset..]);
            Color linear = Core.Math.ToLinear(new Color(c.X, c.Y, c.Z, c.W));
            Float4 result = (def.Type == MaterialPropertyType.ColorHdr)
                ? new Float4(linear.R * c.W, linear.G * c.W, linear.B * c.W, 1.0f)
                : new Float4(linear.R, linear.G, linear.B, linear.A);
            MemoryMarshal.Write(gpu[(int)def.Offset..], in result);
        }
    }

    private static readonly int Float4Size = Marshal.SizeOf<Float4>();
}
