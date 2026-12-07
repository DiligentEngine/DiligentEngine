using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Models;

/// The standard vertex an importer produces for a static model: 52 bytes.
///
/// Sequential layout because the size and field order are a layout contract, and the runtime is
/// free to reorder struct fields for packing otherwise. Tangent.W carries the TBN handedness.
[StructLayout(LayoutKind.Sequential)]
public struct ModelVertex
{
    /// 12 bytes.
    public Float3 Position;

    /// 12 bytes.
    public Float3 Normal;

    /// 8 bytes.
    public Float2 TexCoord;

    /// 4 bytes, packed RGBA.
    public uint Color;

    /// 16 bytes: xyz tangent, w handedness. 52 in all.
    public Float4 Tangent;

    public ModelVertex(Float3 position, Float3 normal, Float2 texCoord)
        : this(position, normal, texCoord, 0xFFFFFFFF, new Float4(1, 0, 0, 1))
    {
    }

    public ModelVertex(Float3 position, Float3 normal, Float2 texCoord, uint color,
        Float4 tangent)
    {
        Position = position;
        Normal = normal;
        TexCoord = texCoord;
        Color = color;
        Tangent = tangent;
    }

    /// The Beef's `.()`: a white, +Y facing vertex at the origin with a +X tangent.
    ///
    /// `default` is NOT this. It would be transparent black with a zero normal and tangent, which
    /// no shader can light. The Beef's constructor also had defaulted colour and tangent
    /// arguments, which C# cannot express for a Float4, so the three argument form stands in.
    public static ModelVertex Create() => new ModelVertex(Float3.Zero, Float3.UnitY, Float2.Zero);
}

/// The vertex an importer produces for an animated model: 76 bytes.
///
/// The static half is laid out exactly as ModelVertex, with the joints and weights on the end.
/// Sequential layout for the same reason: this is a layout, not a record.
[StructLayout(LayoutKind.Sequential)]
public struct SkinnedModelVertex
{
    /// 12 bytes.
    public Float3 Position;

    /// 12 bytes.
    public Float3 Normal;

    /// 8 bytes.
    public Float2 TexCoord;

    /// 4 bytes.
    public uint Color;

    /// 16 bytes.
    public Float4 Tangent;

    /// 8 bytes: up to four bone indices.
    ///
    /// The Beef's `uint16[4]` was a value array held inline. A `ushort[]` would put a REFERENCE in
    /// the struct and break both the 76 byte size and the upload, so Core's inline array stands in.
    public Buffer4<ushort> Joints;

    /// 16 bytes, 76 in all.
    public Float4 Weights;

    public SkinnedModelVertex(Float3 position, Float3 normal, Float2 texCoord, uint color,
        Float4 tangent, Buffer4<ushort> joints, Float4 weights)
    {
        Position = position;
        Normal = normal;
        TexCoord = texCoord;
        Color = color;
        Tangent = tangent;
        Joints = joints;
        Weights = weights;
    }

    /// The Beef's `.()`: unskinned, all weight on joint zero.
    ///
    /// `default` is NOT this: its weights are all zero, so the vertex collapses to the origin
    /// under any palette rather than following its first joint.
    public static SkinnedModelVertex Create() => new SkinnedModelVertex(Float3.Zero,
        Float3.UnitY, Float2.Zero, 0xFFFFFFFF, new Float4(1, 0, 0, 1), default,
        new Float4(1, 0, 0, 0));
}

/// One element of a vertex layout: what it means, how it is stored, and where it sits.
public struct VertexElement
{
    public VertexSemantic Semantic;
    public VertexElementFormat Format;
    public int Offset;

    /// Distinguishes several of the same semantic, such as a second UV channel.
    public int SemanticIndex;

    public VertexElement(VertexSemantic semantic, VertexElementFormat format, int offset,
        int semanticIndex = 0)
    {
        Semantic = semantic;
        Format = format;
        Offset = offset;
        SemanticIndex = semanticIndex;
    }

    public readonly int Size => Format switch
    {
        VertexElementFormat.Float => 4,
        VertexElementFormat.Float2 => 8,
        VertexElementFormat.Float3 => 12,
        VertexElementFormat.Float4 => 16,
        VertexElementFormat.Byte4 => 4,
        VertexElementFormat.UShort2 => 4,
        VertexElementFormat.UShort4 => 8,

        // The Beef's switch was exhaustive over the enum with no default, so nothing outside it
        // could arise. C# gives no such guarantee, and a silent repeat of one arm would be a
        // wrong size rather than no answer.
        _ => 0,
    };

    /// The Beef's `.()`: a Float3 position at offset nought.
    public static VertexElement Create() =>
        new VertexElement(VertexSemantic.Position, VertexElementFormat.Float3, 0);
}

/// Sampler settings a model's textures refer to by index.
public struct TextureSampler
{
    public TextureWrap WrapS;
    public TextureWrap WrapT;
    public TextureMinFilter MinFilter;
    public TextureMagFilter MagFilter;

    /// The Beef's `.()`: repeating, trilinear.
    ///
    /// `default` is NOT this: MinFilter would be Nearest rather than LinearMipmapLinear, so a
    /// model whose sampler was defaulted would sample its textures unfiltered.
    public static TextureSampler Create() => new TextureSampler
    {
        WrapS = TextureWrap.Repeat,
        WrapT = TextureWrap.Repeat,
        MinFilter = TextureMinFilter.LinearMipmapLinear,
        MagFilter = TextureMagFilter.Linear,
    };
}

/// A range of a mesh's index buffer drawn with one material.
public struct ModelMeshPart
{
    public int IndexStart;
    public int IndexCount;

    /// Index into the model's materials, or -1 for none.
    public int MaterialIndex;

    public ModelMeshPart(int indexStart, int indexCount, int materialIndex = -1)
    {
        IndexStart = indexStart;
        IndexCount = indexCount;
        MaterialIndex = materialIndex;
    }

    /// The Beef's `.()`: an empty range with no material.
    ///
    /// `default` is NOT this: MaterialIndex would be 0, naming the model's FIRST material rather
    /// than none at all.
    public static ModelMeshPart Create() => new ModelMeshPart(0, 0, -1);
}

/// One keyframe: a time and a value whose meaning comes from the channel's path.
///
/// A single Float4 for every path, which is what lets one channel type drive translation,
/// rotation, scale and a weight without a variant per kind: xyz for a vector, xyzw for a
/// quaternion, x alone for a weight.
public struct AnimationKeyframe
{
    public float Time;
    public Float4 Value;

    /// A cubic spline's tangents (per second, as glTF stores them); zero otherwise.
    public Float4 InTangent;

    public Float4 OutTangent;

    public AnimationKeyframe(float time, Float4 value)
        : this(time, value, Float4.Zero, Float4.Zero)
    {
    }

    public AnimationKeyframe(float time, Float4 value, Float4 inTangent, Float4 outTangent)
    {
        Time = time;
        Value = value;
        InTangent = inTangent;
        OutTangent = outTangent;
    }
}
