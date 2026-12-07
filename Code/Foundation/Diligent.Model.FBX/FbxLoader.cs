using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Models;
using Diligent.Models.IO;
using Ufbx;

using static Diligent.Core.Math;
using static Ufbx.UfbxNative;

namespace Diligent.Model.FBX;

/// Loads FBX and OBJ files through ufbx.
///
/// Unlike glTF, an FBX carries whatever axes and units the tool that wrote it used, and its
/// geometry is not triangulated and not indexed the way a GPU wants. So the load asks ufbx to
/// convert on the way in and then rebuilds the geometry: triangulate, deduplicate, and index.
///
/// DISPOSABLE where the Beef had a destructor: the scene is unmanaged, and a finalizer is the
/// wrong thread to free it from.
public sealed unsafe partial class FbxLoader : IModelLoader, IDisposable
{
    /// How far up to look for a texture the recorded path does not find. Bounded, because an
    /// unbounded walk of a deep tree costs a stat per level per texture.
    private const int ParentSearchDepth = 5;

    /// Thirty hertz. Fine enough for the character motion FBX usually carries, and coarse enough
    /// that a long take does not become tens of thousands of keys per bone.
    private const double AnimationSampleRate = 30.0;

    private const int MaxConsideredWeights = 16;

    /// ufbx addresses everything by a per type id. These carry those ids across to the indices the
    /// model uses, because the two are not the same numbering: a mesh ufbx could not load is
    /// skipped, and every index after it would otherwise be wrong.
    private readonly Dictionary<uint, int> m_nodeToBone = [];
    private readonly Dictionary<uint, int> m_materialToIndex = [];
    private readonly Dictionary<uint, int> m_textureToIndex = [];
    private readonly Dictionary<uint, int> m_meshToIndex = [];
    private readonly Dictionary<uint, int> m_skinToIndex = [];

    private ufbx_scene* m_scene;
    private string m_basePath = string.Empty;

    public void Dispose() => FreeScene();

    /// OBJ as well as FBX: ufbx reads both, and a caller that has one has usually got the other
    /// beside it. The Beef wrote `@extension` because `extension` is one of its keywords.
    public bool SupportsExtension(ReadOnlySpan<char> extension)
        => extension.Equals(".fbx", StringComparison.OrdinalIgnoreCase)
        || extension.Equals(".obj", StringComparison.OrdinalIgnoreCase);

    public ModelLoadResult Load(string path, Diligent.Models.Model model)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(model);

        FreeScene();
        ClearMaps();

        m_basePath = new string(Path.Parent(path));

        ufbx_load_opts options = default;

        // Converted on the way IN rather than afterwards: ufbx rewrites the geometry into the
        // target space itself, which is exact, where transforming a loaded mesh afterwards would
        // have to fix up normals and tangents separately.
        options.target_axes = ufbx_axes_right_handed_y_up;
        options.target_unit_meters = 1.0;
        options.space_conversion = ufbx_space_conversion.UFBX_SPACE_CONVERSION_MODIFY_GEOMETRY;

        // No fallback node: a geometry transform becomes part of the mesh rather than an extra
        // bone in the hierarchy, which would not survive the round trip through a skeleton that
        // has to match an animation.
        options.geometry_transform_handling = ufbx_geometry_transform_handling
            .UFBX_GEOMETRY_TRANSFORM_HANDLING_MODIFY_GEOMETRY_NO_FALLBACK;
        options.generate_missing_normals = 1;

        // Drops the near zero weights an exporter leaves behind, which would otherwise take up
        // slots in the four the vertex has room for.
        options.clean_skin_weights = 1;
        options.use_blender_pbr_material = 1;

        // Reads the files the model POINTS AT: an OBJ's .mtl above all. Without it a material
        // arrives with its name and nothing else, so every OBJ loads untextured and untinted while
        // still looking like it worked.
        options.load_external_files = 1;

        // A MISSING sidecar is not an error: the file still describes geometry, and failing the
        // whole load over an absent .mtl would refuse models that render fine.
        options.ignore_missing_external_files = 1;

        // Find the .mtl beside the OBJ by filename when the file does not say where it is, which
        // is the common case for exported models.
        options.obj_search_mtl_by_filename = 1;

        ufbx_error error = default;
        byte[] pathZ = new byte[System.Text.Encoding.UTF8.GetByteCount(path) + 1];
        _ = System.Text.Encoding.UTF8.GetBytes(path, pathZ);
        fixed (byte* pathBytes = pathZ)
        {
            m_scene = ufbx_load_file(pathBytes, &options, &error);
        }

        if (m_scene is null)
        {
            return error.type switch
            {
                ufbx_error_type.UFBX_ERROR_FILE_NOT_FOUND => ModelLoadResult.FileNotFound,
                ufbx_error_type.UFBX_ERROR_UNSUPPORTED_VERSION =>
                    ModelLoadResult.UnsupportedFormat,
                _ => ModelLoadResult.ParseError,
            };
        }

        // The conversion above has already made it Y up, so there is nothing to detect.
        model.OriginalUpAxis = CoordinateAxis.PositiveY;

        LoadMaterials(model);
        LoadTextures(model);
        DetectAlphaFromTextures(model);
        LoadMeshes(model);
        LoadNodes(model);
        LoadSkins(model);
        LoadAnimations(model);

        model.BuildBoneHierarchy();
        model.CalculateBounds();

        return ModelLoadResult.Ok;
    }

    private void FreeScene()
    {
        if (m_scene is not null)
        {
            ufbx_free_scene(m_scene);
            m_scene = null;
        }
    }

    private void ClearMaps()
    {
        m_nodeToBone.Clear();
        m_materialToIndex.Clear();
        m_textureToIndex.Clear();
        m_meshToIndex.Clear();
        m_skinToIndex.Clear();
    }

    // ---------------------------------------------------------------- helpers

    /// FBX (and OBJ) colours are the DCC's scene linear values (Blender writes its linear base
    /// colour; a model exported as both FBX and glTF carries the same numbers in each). The
    /// engine's authored colours are sRGB, so they are encoded as they are read, like glTF's.
    private static Float4 SrgbColor(double r, double g, double b, double a)
    {
        Color c = ToSrgb(new Color((float)r, (float)g, (float)b, (float)a));
        return new Float4(c.R, c.G, c.B, c.A);
    }

    /// ufbx strings carry a length and are not null terminated, so the length is what to trust.
    ///
    /// The Beef's strings were UTF-8 like ufbx's, so its AppendUfbx copied bytes; a C# string is
    /// UTF-16, so this DECODES.
    private static string FromUfbx(ufbx_string text)
        => ((text.data is null) || (text.length == 0))
            ? string.Empty
            : System.Text.Encoding.UTF8.GetString(text.data, (int)text.length);

    /// Whether a held value is away from the default pose's.
    private static bool HeldAway(ufbx_vec3 held, ufbx_vec3 rest)
        => (System.Math.Abs(held.x - rest.x) > 1e-5)
        || (System.Math.Abs(held.y - rest.y) > 1e-5)
        || (System.Math.Abs(held.z - rest.z) > 1e-5);

    /// Whether a held rotation is turned away from the default pose's (either sign the same turn).
    private static bool TurnedAway(ufbx_quat held, ufbx_quat rest)
        => System.Math.Abs((held.x * rest.x) + (held.y * rest.y) + (held.z * rest.z)
            + (held.w * rest.w)) < 1.0 - 1e-7;

    /// ufbx attributes are indirect: an index buffer into a value buffer, so a value shared by
    /// several corners is stored once.
    private static ufbx_vec3 ReadVec3(ufbx_vertex_vec3 attribute, int index)
        => attribute.values.data[attribute.indices.data[index]];

    private static ufbx_vec2 ReadVec2(ufbx_vertex_vec2 attribute, int index)
        => attribute.values.data[attribute.indices.data[index]];

    private static ufbx_vec4 ReadVec4(ufbx_vertex_vec4 attribute, int index)
        => attribute.values.data[attribute.indices.data[index]];

    /// ufbx's three by four, transposed into the row vector convention.
    ///
    /// ufbx names its elements column first, so its column becomes a row here, and the translation
    /// lands in the last row. That is the same transpose the glTF loader does by copying a column
    /// major array straight into row major storage.
    private static Float4x4 ConvertMatrix(ufbx_matrix m) => new Float4x4(
        (float)m.m00, (float)m.m10, (float)m.m20, 0,
        (float)m.m01, (float)m.m11, (float)m.m21, 0,
        (float)m.m02, (float)m.m12, (float)m.m22, 0,
        (float)m.m03, (float)m.m13, (float)m.m23, 1);
}
