using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Materials.Resource;
using Diligent.Shaders;
using Diligent.Shaders.Resource;

namespace Diligent.Materials.Pipeline;

/// A material laid out by a custom shader's property table, a material's values carried onto another
/// layout of it, and a material moved to another shader. The cook lays a material out so; the editor
/// previews one so and keeps its values when it moves to another shader.
public static class MaterialShaderLayout
{
    /// Puts a material on a custom shader (`shaderId`, whose cooked `shader` is given): laid out by
    /// the shader's table, every value whose name, type and size still fit kept. What the material
    /// page's Shader row does, so a saved material is in its shader's layout (a cook re-lays it
    /// anyway, but a material left in another layout warns on every cook).
    public static void SetShader(MaterialSource source, Guid shaderId, ShaderSource shader)
    {
        ArgumentNullException.ThrowIfNull(source);

        source.ShaderId = shaderId;
        MaterialSource laid = new MaterialSource();
        LayOut(source, shader, laid);
        Assign(source, laid);
    }

    /// Puts a material back on a built-in shader (PBR, Unlit or Phong): the built-in's own layout
    /// (what Create > Materials makes), the material's values and render state carried onto it.
    public static void SetBuiltInShader(MaterialSource source, BuiltinShading shading)
    {
        ArgumentNullException.ThrowIfNull(source);

        Material built = MaterialPresets.CreateBuiltin(shading, source.Name);
        MaterialSource to = new MaterialSource();
        MaterialSource.FromMaterial(built, default, to);
        to.Name = source.Name;
        to.BlendMode = source.BlendMode;
        to.DepthMode = source.DepthMode;
        to.CullMode = source.CullMode;
        to.VertexLayout = source.VertexLayout;
        to.SamplerU = source.SamplerU;
        to.SamplerV = source.SamplerV;
        CarryValues(source, to);
        KeepDeclaredEffects(source, to, MaterialPresets.BuiltinShadingOf(shading).VertexVariants);
        Assign(source, to);
    }

    /// Keeps the effect groups of `from` whose effect `declared` (the new shader's vertex variants)
    /// still declares, values and all, as `to`'s; drops the rest with a warning. A material moved
    /// between two shaders that both declare WIND keeps its wind; one moved to a shader that does
    /// not, loses it. A shader that declares an effect the material has no group for gets none here:
    /// the factory adds it at the effect's defaults when it has the shader system.
    public static void KeepDeclaredEffects(MaterialSource from, MaterialSource to,
        ShaderFlags declared)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);

        to.Effects.Clear();
        foreach (MaterialEffectGroupSource group in from.Effects)
        {
            if (declared.HasFlag((ShaderFlags)group.Flag))
            {
                MaterialEffectGroupSource copy = new MaterialEffectGroupSource
                {
                    Name = group.Name,
                    Flag = group.Flag,
                    GateIndex = group.GateIndex,
                    UniformSize = group.UniformSize,
                };
                copy.PropertyNames.AddRange(group.PropertyNames);
                copy.PropertyTypes.AddRange(group.PropertyTypes);
                copy.PropertyOffsets.AddRange(group.PropertyOffsets);
                copy.PropertySizes.AddRange(group.PropertySizes);
                copy.Values.AddRange(group.Values);
                to.Effects.Add(copy);
            }
            else
            {
                string material = from.Name;
                string shader = to.ShaderName;
                string effect = group.Name;
                GlobalLogger.Log(LogLevel.Warning,
                    $"Materials: material '{material}': shader '{shader}' does not declare the {effect} effect - its group is dropped");
            }
        }
    }

    /// Replaces `to` with `from`, every field: its serialization is the complete list of what a
    /// MaterialSource holds.
    public static void Assign(MaterialSource to, MaterialSource from)
    {
        ArgumentNullException.ThrowIfNull(to);
        ArgumentNullException.ThrowIfNull(from);

        MemoryStream stream = new MemoryStream();
        {
            BinarySerializer write = new BinarySerializer(stream, SerializeMode.Write);
            ((ISerializable)from).Serialize(write);
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer read = new BinarySerializer(stream, SerializeMode.Read);
        ((ISerializable)to).Serialize(read);
    }

    /// A material on a custom shader, laid out by the shader's property table: each property in the
    /// shader's order and at its offset, at the shader's default, then the authored material's
    /// values carried over (CarryValues).
    public static void LayOut(MaterialSource authored, ShaderSource shader,
        MaterialSource outProduct)
    {
        ArgumentNullException.ThrowIfNull(authored);
        ArgumentNullException.ThrowIfNull(shader);
        ArgumentNullException.ThrowIfNull(outProduct);

        // Name, shader reference, render state and samplers come from the authored material.
        outProduct.Name = authored.Name;
        outProduct.ShaderId = authored.ShaderId;
        outProduct.ShaderName = shader.Name;
        outProduct.ShaderFlags = authored.ShaderFlags;
        outProduct.BlendMode = authored.BlendMode;
        outProduct.DepthMode = authored.DepthMode;
        outProduct.CullMode = authored.CullMode;
        outProduct.VertexLayout = authored.VertexLayout;
        outProduct.SamplerU = authored.SamplerU;
        outProduct.SamplerV = authored.SamplerV;
        outProduct.PropertyNames.Clear();
        outProduct.PropertyTypes.Clear();
        outProduct.PropertyBindings.Clear();
        outProduct.PropertyOffsets.Clear();
        outProduct.PropertySizes.Clear();
        outProduct.UniformDefaults.Clear();
        for (uint i = 0; i < shader.UniformSize; i++)
        {
            outProduct.UniformDefaults.Add(0);
        }

        List<ShaderProperty> table = [];
        shader.GetProperties(table);
        for (int i = 0; i < table.Count; i++)
        {
            ShaderProperty property = table[i];
            outProduct.PropertyNames.Add(property.Name);
            outProduct.PropertyTypes.Add((byte)MaterialPropertyTypes.Of(property.Type));
            outProduct.PropertyBindings.Add((uint)i);
            outProduct.PropertyOffsets.Add(property.Offset);
            outProduct.PropertySizes.Add(property.Size);
            if (property.Size != 0)
            {
                WriteDefault(property, outProduct.UniformDefaults, (int)property.Offset);
            }
        }

        CarryValues(authored, outProduct);
        KeepDeclaredEffects(authored, outProduct, (ShaderFlags)shader.VertexVariantMask);
    }

    /// Carries a material's values onto another layout of it (`to`: its properties, offsets and
    /// defaults in place, no texture bound): each uniform whose name, type and size match keeps its
    /// value, each texture binding whose slot `to` still has as a texture keeps its texture, and the
    /// rest of `to` keeps its defaults. What does not carry is dropped with a warning.
    public static void CarryValues(MaterialSource from, MaterialSource to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);

        to.TextureSlots.Clear();
        to.TextureIds.Clear();
        for (int i = 0; i < to.PropertyNames.Count; i++)
        {
            string name = to.PropertyNames[i];
            byte type = (i < to.PropertyTypes.Count) ? to.PropertyTypes[i] : (byte)0;
            uint size = (i < to.PropertySizes.Count) ? to.PropertySizes[i] : 0;
            if (size == 0)
            {
                MaterialPropertyType kind = (MaterialPropertyType)type;
                int slot = IndexOf(from.TextureSlots, name);
                if (((kind == MaterialPropertyType.Texture2D)
                        || (kind == MaterialPropertyType.TextureCube))
                    && (slot >= 0) && (slot < from.TextureIds.Count))
                {
                    to.TextureSlots.Add(name);
                    to.TextureIds.Add(from.TextureIds[slot]);
                }

                continue;
            }

            int index = IndexOf(from.PropertyNames, name);
            if (index < 0)
            {
                continue;
            }

            bool sameKind = (index < from.PropertyTypes.Count)
                && (index < from.PropertyOffsets.Count) && (index < from.PropertySizes.Count)
                && (from.PropertyTypes[index] == type) && (from.PropertySizes[index] == size);
            int at = (i < to.PropertyOffsets.Count) ? (int)to.PropertyOffsets[i] : 0;
            if (sameKind
                && ((int)(from.PropertyOffsets[index] + size) <= from.UniformDefaults.Count)
                && (at + (int)size <= to.UniformDefaults.Count))
            {
                int source = (int)from.PropertyOffsets[index];
                for (int b = 0; b < (int)size; b++)
                {
                    to.UniformDefaults[at + b] = from.UniformDefaults[source + b];
                }
            }
        }

        foreach (string name in from.PropertyNames)
        {
            if (IndexOf(to.PropertyNames, name) < 0)
            {
                string material = from.Name;
                string shader = to.ShaderName;
                GlobalLogger.Log(LogLevel.Warning,
                    $"Materials: material '{material}': '{name}' is not a property of shader '{shader}' - dropped");
            }
        }

        foreach (string slot in from.TextureSlots)
        {
            if (IndexOf(to.TextureSlots, slot) < 0)
            {
                string material = from.Name;
                string shader = to.ShaderName;
                GlobalLogger.Log(LogLevel.Warning,
                    $"Materials: material '{material}': shader '{shader}' has no texture '{slot}' - its binding is dropped");
            }
        }
    }

    private static int IndexOf(List<string> names, string name)
    {
        for (int i = 0; i < names.Count; i++)
        {
            if (names[i] == name)
            {
                return i;
            }
        }

        return -1;
    }

    /// The shader's default for a uniform, written as the shader reads it (an int as an int).
    private static void WriteDefault(ShaderProperty property, List<byte> into, int at)
    {
        if (property.Type == ShaderPropertyType.Int)
        {
            Span<byte> integer = stackalloc byte[sizeof(int)];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(integer,
                (int)property.Value.X);
            Copy(integer, into, at);
            return;
        }

        Span<byte> values = stackalloc byte[4 * sizeof(float)];
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(values, property.Value.X);
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(values[4..],
            property.Value.Y);
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(values[8..],
            property.Value.Z);
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(values[12..],
            property.Value.W);
        Copy(values[..(int)property.Size], into, at);
    }

    private static void Copy(ReadOnlySpan<byte> bytes, List<byte> into, int at)
    {
        for (int i = 0; i < bytes.Length; i++)
        {
            into[at + i] = bytes[i];
        }
    }
}
