using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Cgltf;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Models;
using Diligent.Models.IO;

using static Cgltf.CgltfNative;
using static Diligent.Core.Math;

namespace Diligent.Model.GLTF;

/// Loads glTF and GLB files through cgltf.
///
/// Holds the parsed document until the next load or until it is disposed, because cgltf's
/// accessors point into it and the conversion below reads through them.
///
/// DISPOSABLE where the Beef had a destructor: the document is unmanaged, and a finalizer is the
/// wrong thread to free it from.
public sealed unsafe partial class GltfLoader : IModelLoader, IDisposable
{
    private cgltf_data* m_data;
    private string m_basePath = string.Empty;

    public void Dispose() => FreeData();

    /// The Beef wrote `@extension` because `extension` is one of its keywords; C# has no such
    /// reservation here.
    public bool SupportsExtension(ReadOnlySpan<char> extension)
        => extension.Equals(".gltf", StringComparison.OrdinalIgnoreCase)
        || extension.Equals(".glb", StringComparison.OrdinalIgnoreCase);

    public ModelLoadResult Load(string path, Diligent.Models.Model model)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(model);

        FreeData();

        // External images and .bin buffers are named relative to the file, so the directory has to
        // be kept for the rest of the load.
        m_basePath = new string(Path.Parent(path));

        cgltf_options options = default;

        // A .glb whose bytes we hand over ourselves does not always auto detect, so the type is
        // stated when the extension says so.
        if (path.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
        {
            options.type = cgltf_file_type.cgltf_file_type_glb;
        }

        // Zero lets cgltf size the JSON token pool with a counting pass. A fixed cap fails on
        // larger documents with an unhelpful invalid_json, which is exactly the sort of failure
        // that gets blamed on the exporter.
        options.json_token_count = 0;

        // The file is read here rather than by cgltf, because its own fopen fails on some path
        // shapes on Windows.
        List<byte> bytes = [];
        if (FileSystem.ReadFile(path, bytes).IsError)
        {
            return ModelLoadResult.FileNotFound;
        }

        byte[] buffer = bytes.ToArray();
        fixed (byte* first = buffer)
        {
            cgltf_data* parsed = null;
            if (cgltf_parse(&options, first, (nuint)buffer.Length, &parsed)
                != cgltf_result.cgltf_result_success)
            {
                m_data = null;
                return ModelLoadResult.ParseError;
            }

            m_data = parsed;
        }

        // Pulls in external .bin files. A GLB carries its buffers inside itself, and this is a
        // no-op for one.
        if (!LoadBuffers(&options, path))
        {
            return ModelLoadResult.InvalidData;
        }

        // Validation is what holds every accessor and buffer view inside its buffer: the readers
        // below go through them unchecked, so a file that fails it would be read past its end.
        if (cgltf_validate(m_data) != cgltf_result.cgltf_result_success)
        {
            return ModelLoadResult.InvalidData;
        }

        // glTF is Y up by specification, so there is nothing to detect.
        model.OriginalUpAxis = CoordinateAxis.PositiveY;

        LoadMaterials(model);
        LoadTextures(model);
        LoadMeshes(model);
        LoadNodes(model);
        LoadSkins(model);
        LoadAnimations(model);

        model.BuildBoneHierarchy();
        model.CalculateBounds();

        return ModelLoadResult.Ok;
    }

    /// cgltf takes the path as a NUL terminated C string, which the Beef got by scoping a String.
    private bool LoadBuffers(cgltf_options* options, string path)
    {
        byte[] pathZ = new byte[System.Text.Encoding.UTF8.GetByteCount(path) + 1];
        _ = System.Text.Encoding.UTF8.GetBytes(path, pathZ);
        fixed (byte* pathBytes = pathZ)
        {
            return cgltf_load_buffers(options, m_data, pathBytes)
                == cgltf_result.cgltf_result_success;
        }
    }

    private void FreeData()
    {
        if (m_data is not null)
        {
            cgltf_free(m_data);
            m_data = null;
        }
    }

    // ---------------------------------------------------------------- helpers

    /// glTF stores its colour factors linear (the glTF specification); the engine's authored
    /// colours are sRGB, so a factor is encoded as it is read and the material keeps its look.
    private static Float4 SrgbFactor(float r, float g, float b, float a)
    {
        Color c = ToSrgb(new Color(r, g, b, a));
        return new Float4(c.R, c.G, c.B, c.A);
    }

    /// One element of an animation sampler's output as a keyframe value. One keyframe type carries
    /// every path, with the unused components left at zero, so a channel is a flat array whatever
    /// it animates.
    private static Float4 ReadKeyElement(cgltf_accessor* output, AnimationPath path, nuint element)
    {
        Float4 value = Float4.Zero;
        switch (path)
        {
            case AnimationPath.Translation:
            case AnimationPath.Scale:
            {
                float* v3 = stackalloc float[3] { 0, 0, 0 };
                _ = cgltf_accessor_read_float(output, element, v3, 3);
                value = new Float4(v3[0], v3[1], v3[2], 0);
                break;
            }

            case AnimationPath.Rotation:
            {
                float* v4 = stackalloc float[4] { 0, 0, 0, 0 };
                _ = cgltf_accessor_read_float(output, element, v4, 4);
                value = new Float4(v4[0], v4[1], v4[2], v4[3]);
                break;
            }

            case AnimationPath.Weights:
            {
                float weight = 0;
                _ = cgltf_accessor_read_float(output, element, &weight, 1);
                value.X = weight;
                break;
            }

            default:
                break;
        }

        return value;
    }

    /// cgltf hands back UTF-8 bytes. The Beef's strings are UTF-8 too, so its AppendCString
    /// copied them; a C# string is UTF-16, so this one DECODES, and through the UTF-8 encoder
    /// rather than `new string(sbyte*)`, which would read them in the machine's ANSI codepage.
    private static string FromCString(byte* text)
        => (text is null)
            ? string.Empty
            : System.Text.Encoding.UTF8.GetString(
                MemoryMarshal.CreateReadOnlySpanFromNullTerminated(text));
}
