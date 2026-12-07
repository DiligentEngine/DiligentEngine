using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Cgltf;

/*
 * cgltf - a single file glTF 2.0 parser.
 *
 * Source: https://github.com/jkuhlmann/cgltf
 * License: MIT (cgltf/LICENSE)
 *
 * cgltf is a C API already, so this binds it directly. It is almost all STRUCT LAYOUT: the
 * parser hands back one `cgltf_data` and everything else is read by walking it, so a field out
 * of place is not an error anywhere, it is a mesh with the wrong material or a transform read out
 * of a weights pointer.
 *
 * So the layouts below mirror cgltf.h field for field and in order, PRIVATE FIELDS INCLUDED: the
 * Beef left a few of them private, which is fine for reading but means nothing checks them, and
 * they are public here because a reader of this file should see the whole layout.
 *
 * `cgltf_size` is `size_t`, so `nuint`. `cgltf_bool` is a C int, so `int` and not `bool`:
 * marshalling it as `bool` would be one byte against the four the struct holds and would shift
 * every field after it.
 */

// ---- the inline arrays -------------------------------------------------------------------
//
// Beef's `cgltf_float[N]` is inline storage, and C#'s counterpart is an `[InlineArray]`, one
// type per width. Same reasoning as the matrices in Core/Math, recorded in the divergences: the
// bytes stay contiguous and `matrix[i]` reads as the Beef wrote it.

[InlineArray(2)]
public struct CgltfFloat2
{
    private float m_element0;
}

[InlineArray(3)]
public struct CgltfFloat3
{
    private float m_element0;
}

[InlineArray(4)]
public struct CgltfFloat4
{
    private float m_element0;
}

[InlineArray(16)]
public struct CgltfFloat16
{
    private float m_element0;
}

// ---- enums -------------------------------------------------------------------------------

public enum cgltf_file_type
{
    cgltf_file_type_invalid,
    cgltf_file_type_gltf,
    cgltf_file_type_glb,
    cgltf_file_type_max_enum,
}

public enum cgltf_result
{
    cgltf_result_success,
    cgltf_result_data_too_short,
    cgltf_result_unknown_format,
    cgltf_result_invalid_json,
    cgltf_result_invalid_gltf,
    cgltf_result_invalid_options,
    cgltf_result_file_not_found,
    cgltf_result_io_error,
    cgltf_result_out_of_memory,
    cgltf_result_legacy_gltf,
    cgltf_result_max_enum,
}

public enum cgltf_buffer_view_type
{
    cgltf_buffer_view_type_invalid,
    cgltf_buffer_view_type_indices,
    cgltf_buffer_view_type_vertices,
    cgltf_buffer_view_type_max_enum,
}

public enum cgltf_attribute_type
{
    cgltf_attribute_type_invalid,
    cgltf_attribute_type_position,
    cgltf_attribute_type_normal,
    cgltf_attribute_type_tangent,
    cgltf_attribute_type_texcoord,
    cgltf_attribute_type_color,
    cgltf_attribute_type_joints,
    cgltf_attribute_type_weights,
    cgltf_attribute_type_custom,
    cgltf_attribute_type_max_enum,
}

public enum cgltf_component_type
{
    cgltf_component_type_invalid,

    /// BYTE
    cgltf_component_type_r_8,

    /// UNSIGNED_BYTE
    cgltf_component_type_r_8u,

    /// SHORT
    cgltf_component_type_r_16,

    /// UNSIGNED_SHORT
    cgltf_component_type_r_16u,

    /// UNSIGNED_INT
    cgltf_component_type_r_32u,

    /// FLOAT
    cgltf_component_type_r_32f,
    cgltf_component_type_max_enum,
}

public enum cgltf_type
{
    cgltf_type_invalid,
    cgltf_type_scalar,
    cgltf_type_vec2,
    cgltf_type_vec3,
    cgltf_type_vec4,
    cgltf_type_mat2,
    cgltf_type_mat3,
    cgltf_type_mat4,
    cgltf_type_max_enum,
}

public enum cgltf_primitive_type
{
    cgltf_primitive_type_invalid,
    cgltf_primitive_type_points,
    cgltf_primitive_type_lines,
    cgltf_primitive_type_line_loop,
    cgltf_primitive_type_line_strip,
    cgltf_primitive_type_triangles,
    cgltf_primitive_type_triangle_strip,
    cgltf_primitive_type_triangle_fan,
    cgltf_primitive_type_max_enum,
}

public enum cgltf_alpha_mode
{
    cgltf_alpha_mode_opaque,
    cgltf_alpha_mode_mask,
    cgltf_alpha_mode_blend,
    cgltf_alpha_mode_max_enum,
}

public enum cgltf_animation_path_type
{
    cgltf_animation_path_type_invalid,
    cgltf_animation_path_type_translation,
    cgltf_animation_path_type_rotation,
    cgltf_animation_path_type_scale,
    cgltf_animation_path_type_weights,
    cgltf_animation_path_type_max_enum,
}

public enum cgltf_interpolation_type
{
    cgltf_interpolation_type_linear,
    cgltf_interpolation_type_step,
    cgltf_interpolation_type_cubic_spline,
    cgltf_interpolation_type_max_enum,
}

public enum cgltf_camera_type
{
    cgltf_camera_type_invalid,
    cgltf_camera_type_perspective,
    cgltf_camera_type_orthographic,
    cgltf_camera_type_max_enum,
}

public enum cgltf_light_type
{
    cgltf_light_type_invalid,
    cgltf_light_type_directional,
    cgltf_light_type_point,
    cgltf_light_type_spot,
    cgltf_light_type_max_enum,
}

public enum cgltf_data_free_method
{
    cgltf_data_free_method_none,
    cgltf_data_free_method_file_release,
    cgltf_data_free_method_memory_free,
    cgltf_data_free_method_max_enum,
}

public enum cgltf_meshopt_compression_mode
{
    cgltf_meshopt_compression_mode_invalid,
    cgltf_meshopt_compression_mode_attributes,
    cgltf_meshopt_compression_mode_triangles,
    cgltf_meshopt_compression_mode_indices,
    cgltf_meshopt_compression_mode_max_enum,
}

public enum cgltf_meshopt_compression_filter
{
    cgltf_meshopt_compression_filter_none,
    cgltf_meshopt_compression_filter_octahedral,
    cgltf_meshopt_compression_filter_quaternion,
    cgltf_meshopt_compression_filter_exponential,
    cgltf_meshopt_compression_filter_max_enum,
}

/// The GL constants, which is why these have explicit values rather than running from nought.
public enum cgltf_filter_type
{
    cgltf_filter_type_undefined = 0,
    cgltf_filter_type_nearest = 9728,
    cgltf_filter_type_linear = 9729,
    cgltf_filter_type_nearest_mipmap_nearest = 9984,
    cgltf_filter_type_linear_mipmap_nearest = 9985,
    cgltf_filter_type_nearest_mipmap_linear = 9986,
    cgltf_filter_type_linear_mipmap_linear = 9987,
}

public enum cgltf_wrap_mode
{
    cgltf_wrap_mode_clamp_to_edge = 33071,
    cgltf_wrap_mode_mirrored_repeat = 33648,
    cgltf_wrap_mode_repeat = 10497,
}

// ---- options -----------------------------------------------------------------------------

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_memory_options
{
    public delegate* unmanaged[Cdecl]<void*, nuint, void*> alloc_func;
    public delegate* unmanaged[Cdecl]<void*, void*, void> free_func;
    public void* user_data;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_file_options
{
    public delegate* unmanaged[Cdecl]<cgltf_memory_options*, cgltf_file_options*, byte*, nuint*,
        void**, cgltf_result> read;

    public delegate* unmanaged[Cdecl]<cgltf_memory_options*, cgltf_file_options*, void*, nuint,
        void> release;

    public void* user_data;
}

[StructLayout(LayoutKind.Sequential)]
public struct cgltf_options
{
    /// invalid == auto detect
    public cgltf_file_type type;

    /// 0 == auto
    public nuint json_token_count;
    public cgltf_memory_options memory;
    public cgltf_file_options file;
}

// ---- the document ------------------------------------------------------------------------

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_extras
{
    /// Deprecated and will be removed in the future; use `data` instead.
    public nuint start_offset;

    /// Deprecated and will be removed in the future; use `data` instead.
    public nuint end_offset;

    public byte* data;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_extension
{
    public byte* name;
    public byte* data;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_buffer
{
    public byte* name;
    public nuint size;
    public byte* uri;

    /// Loaded by `cgltf_load_buffers`.
    public void* data;
    public cgltf_data_free_method data_free_method;
    public cgltf_extras extras;
    public nuint extensions_count;
    public cgltf_extension* extensions;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_meshopt_compression
{
    public cgltf_buffer* buffer;
    public nuint offset;
    public nuint size;
    public nuint stride;
    public nuint count;
    public cgltf_meshopt_compression_mode mode;
    public cgltf_meshopt_compression_filter filter;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_buffer_view
{
    public byte* name;
    public cgltf_buffer* buffer;
    public nuint offset;
    public nuint size;

    /// 0 == automatically determined by accessor
    public nuint stride;
    public cgltf_buffer_view_type type;

    /// Overrides `buffer->data` if present, filled by extensions.
    public void* data;
    public int has_meshopt_compression;
    public cgltf_meshopt_compression meshopt_compression;
    public cgltf_extras extras;
    public nuint extensions_count;
    public cgltf_extension* extensions;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_accessor_sparse
{
    public nuint count;
    public cgltf_buffer_view* indices_buffer_view;
    public nuint indices_byte_offset;
    public cgltf_component_type indices_component_type;
    public cgltf_buffer_view* values_buffer_view;
    public nuint values_byte_offset;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_accessor
{
    public byte* name;
    public cgltf_component_type component_type;
    public int normalized;
    public cgltf_type type;
    public nuint offset;
    public nuint count;
    public nuint stride;
    public cgltf_buffer_view* buffer_view;
    public int has_min;
    public CgltfFloat16 min;
    public int has_max;
    public CgltfFloat16 max;
    public int is_sparse;
    public cgltf_accessor_sparse sparse;
    public cgltf_extras extras;
    public nuint extensions_count;
    public cgltf_extension* extensions;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_attribute
{
    public byte* name;
    public cgltf_attribute_type type;
    public int index;
    public cgltf_accessor* data;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_image
{
    public byte* name;
    public byte* uri;
    public cgltf_buffer_view* buffer_view;
    public byte* mime_type;
    public cgltf_extras extras;
    public nuint extensions_count;
    public cgltf_extension* extensions;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_sampler
{
    public byte* name;
    public cgltf_filter_type mag_filter;
    public cgltf_filter_type min_filter;
    public cgltf_wrap_mode wrap_s;
    public cgltf_wrap_mode wrap_t;
    public cgltf_extras extras;
    public nuint extensions_count;
    public cgltf_extension* extensions;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_texture
{
    public byte* name;
    public cgltf_image* image;
    public cgltf_sampler* sampler;
    public int has_basisu;
    public cgltf_image* basisu_image;
    public int has_webp;
    public cgltf_image* webp_image;
    public cgltf_extras extras;
    public nuint extensions_count;
    public cgltf_extension* extensions;
}

[StructLayout(LayoutKind.Sequential)]
public struct cgltf_texture_transform
{
    public CgltfFloat2 offset;
    public float rotation;
    public CgltfFloat2 scale;
    public int has_texcoord;
    public int texcoord;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_texture_view
{
    public cgltf_texture* texture;
    public int texcoord;

    /// Equivalent to strength for `occlusion_texture`.
    public float scale;
    public int has_transform;
    public cgltf_texture_transform transform;
}

[StructLayout(LayoutKind.Sequential)]
public struct cgltf_pbr_metallic_roughness
{
    public cgltf_texture_view base_color_texture;
    public cgltf_texture_view metallic_roughness_texture;

    public CgltfFloat4 base_color_factor;
    public float metallic_factor;
    public float roughness_factor;
}

[StructLayout(LayoutKind.Sequential)]
public struct cgltf_pbr_specular_glossiness
{
    public cgltf_texture_view diffuse_texture;
    public cgltf_texture_view specular_glossiness_texture;

    public CgltfFloat4 diffuse_factor;
    public CgltfFloat3 specular_factor;
    public float glossiness_factor;
}

[StructLayout(LayoutKind.Sequential)]
public struct cgltf_clearcoat
{
    public cgltf_texture_view clearcoat_texture;
    public cgltf_texture_view clearcoat_roughness_texture;
    public cgltf_texture_view clearcoat_normal_texture;

    public float clearcoat_factor;
    public float clearcoat_roughness_factor;
}

[StructLayout(LayoutKind.Sequential)]
public struct cgltf_transmission
{
    public cgltf_texture_view transmission_texture;
    public float transmission_factor;
}

[StructLayout(LayoutKind.Sequential)]
public struct cgltf_ior
{
    public float ior;
}

[StructLayout(LayoutKind.Sequential)]
public struct cgltf_specular
{
    public cgltf_texture_view specular_texture;
    public cgltf_texture_view specular_color_texture;
    public CgltfFloat3 specular_color_factor;
    public float specular_factor;
}

[StructLayout(LayoutKind.Sequential)]
public struct cgltf_volume
{
    public cgltf_texture_view thickness_texture;
    public float thickness_factor;
    public CgltfFloat3 attenuation_color;
    public float attenuation_distance;
}

[StructLayout(LayoutKind.Sequential)]
public struct cgltf_sheen
{
    public cgltf_texture_view sheen_color_texture;
    public CgltfFloat3 sheen_color_factor;
    public cgltf_texture_view sheen_roughness_texture;
    public float sheen_roughness_factor;
}

[StructLayout(LayoutKind.Sequential)]
public struct cgltf_emissive_strength
{
    public float emissive_strength;
}

[StructLayout(LayoutKind.Sequential)]
public struct cgltf_iridescence
{
    public float iridescence_factor;
    public cgltf_texture_view iridescence_texture;
    public float iridescence_ior;
    public float iridescence_thickness_min;
    public float iridescence_thickness_max;
    public cgltf_texture_view iridescence_thickness_texture;
}

[StructLayout(LayoutKind.Sequential)]
public struct cgltf_diffuse_transmission
{
    public cgltf_texture_view diffuse_transmission_texture;
    public float diffuse_transmission_factor;
    public CgltfFloat3 diffuse_transmission_color_factor;
    public cgltf_texture_view diffuse_transmission_color_texture;
}

[StructLayout(LayoutKind.Sequential)]
public struct cgltf_anisotropy
{
    public float anisotropy_strength;
    public float anisotropy_rotation;
    public cgltf_texture_view anisotropy_texture;
}

[StructLayout(LayoutKind.Sequential)]
public struct cgltf_dispersion
{
    public float dispersion;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_material
{
    public byte* name;
    public int has_pbr_metallic_roughness;
    public int has_pbr_specular_glossiness;
    public int has_clearcoat;
    public int has_transmission;
    public int has_volume;
    public int has_ior;
    public int has_specular;
    public int has_sheen;
    public int has_emissive_strength;
    public int has_iridescence;
    public int has_diffuse_transmission;
    public int has_anisotropy;
    public int has_dispersion;
    public cgltf_pbr_metallic_roughness pbr_metallic_roughness;
    public cgltf_pbr_specular_glossiness pbr_specular_glossiness;
    public cgltf_clearcoat clearcoat;
    public cgltf_ior ior;
    public cgltf_specular specular;
    public cgltf_sheen sheen;
    public cgltf_transmission transmission;
    public cgltf_volume volume;
    public cgltf_emissive_strength emissive_strength;
    public cgltf_iridescence iridescence;
    public cgltf_diffuse_transmission diffuse_transmission;
    public cgltf_anisotropy anisotropy;
    public cgltf_dispersion dispersion;
    public cgltf_texture_view normal_texture;
    public cgltf_texture_view occlusion_texture;
    public cgltf_texture_view emissive_texture;
    public CgltfFloat3 emissive_factor;
    public cgltf_alpha_mode alpha_mode;
    public float alpha_cutoff;
    public int double_sided;
    public int unlit;
    public cgltf_extras extras;
    public nuint extensions_count;
    public cgltf_extension* extensions;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_material_mapping
{
    public nuint variant;
    public cgltf_material* material;
    public cgltf_extras extras;
}

/// The Beef left these three structs' fields private, which reads fine but means nothing can
/// check them. They are public here: the layout is what matters and a reader should see it.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_morph_target
{
    public cgltf_attribute* attributes;
    public nuint attributes_count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_draco_mesh_compression
{
    public cgltf_buffer_view* buffer_view;
    public cgltf_attribute* attributes;
    public nuint attributes_count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_mesh_gpu_instancing
{
    public cgltf_attribute* attributes;
    public nuint attributes_count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_primitive
{
    public cgltf_primitive_type type;
    public cgltf_accessor* indices;
    public cgltf_material* material;
    public cgltf_attribute* attributes;
    public nuint attributes_count;
    public cgltf_morph_target* targets;
    public nuint targets_count;
    public cgltf_extras extras;
    public int has_draco_mesh_compression;
    public cgltf_draco_mesh_compression draco_mesh_compression;
    public cgltf_material_mapping* mappings;
    public nuint mappings_count;
    public nuint extensions_count;
    public cgltf_extension* extensions;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_mesh
{
    public byte* name;
    public cgltf_primitive* primitives;
    public nuint primitives_count;
    public float* weights;
    public nuint weights_count;
    public byte** target_names;
    public nuint target_names_count;
    public cgltf_extras extras;
    public nuint extensions_count;
    public cgltf_extension* extensions;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_skin
{
    public byte* name;
    public cgltf_node** joints;
    public nuint joints_count;
    public cgltf_node* skeleton;
    public cgltf_accessor* inverse_bind_matrices;
    public cgltf_extras extras;
    public nuint extensions_count;
    public cgltf_extension* extensions;
}

[StructLayout(LayoutKind.Sequential)]
public struct cgltf_camera_perspective
{
    public int has_aspect_ratio;
    public float aspect_ratio;
    public float yfov;
    public int has_zfar;
    public float zfar;
    public float znear;
    public cgltf_extras extras;
}

[StructLayout(LayoutKind.Sequential)]
public struct cgltf_camera_orthographic
{
    public float xmag;
    public float ymag;
    public float zfar;
    public float znear;
    public cgltf_extras extras;
}

/// The camera's two projections share their storage: cgltf.h has an anonymous UNION of them, and
/// `type` says which one is live. The Beef wrote it as a `[Union] using struct` named `data`, and
/// this is the same thing as an explicit layout with both at offset zero. Reading the wrong arm
/// is not an error, so `type` has to be checked first.
[StructLayout(LayoutKind.Explicit)]
public struct cgltf_camera_data
{
    [FieldOffset(0)]
    public cgltf_camera_perspective perspective;

    [FieldOffset(0)]
    public cgltf_camera_orthographic orthographic;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_camera
{
    public byte* name;
    public cgltf_camera_type type;
    public cgltf_camera_data data;
    public cgltf_extras extras;
    public nuint extensions_count;
    public cgltf_extension* extensions;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_light
{
    public byte* name;
    public CgltfFloat3 color;
    public float intensity;
    public cgltf_light_type type;
    public float range;
    public float spot_inner_cone_angle;
    public float spot_outer_cone_angle;
    public cgltf_extras extras;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_node
{
    public byte* name;
    public cgltf_node* parent;
    public cgltf_node** children;
    public nuint children_count;
    public cgltf_skin* skin;
    public cgltf_mesh* mesh;
    public cgltf_camera* camera;
    public cgltf_light* light;
    public float* weights;
    public nuint weights_count;
    public int has_translation;
    public int has_rotation;
    public int has_scale;
    public int has_matrix;
    public CgltfFloat3 translation;
    public CgltfFloat4 rotation;
    public CgltfFloat3 scale;
    public CgltfFloat16 matrix;
    public cgltf_extras extras;
    public int has_mesh_gpu_instancing;
    public cgltf_mesh_gpu_instancing mesh_gpu_instancing;
    public nuint extensions_count;
    public cgltf_extension* extensions;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_scene
{
    public byte* name;
    public cgltf_node** nodes;
    public nuint nodes_count;
    public cgltf_extras extras;
    public nuint extensions_count;
    public cgltf_extension* extensions;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_animation_sampler
{
    public cgltf_accessor* input;
    public cgltf_accessor* output;
    public cgltf_interpolation_type interpolation;
    public cgltf_extras extras;
    public nuint extensions_count;
    public cgltf_extension* extensions;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_animation_channel
{
    public cgltf_animation_sampler* sampler;
    public cgltf_node* target_node;
    public cgltf_animation_path_type target_path;
    public cgltf_extras extras;
    public nuint extensions_count;
    public cgltf_extension* extensions;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_animation
{
    public byte* name;
    public cgltf_animation_sampler* samplers;
    public nuint samplers_count;
    public cgltf_animation_channel* channels;
    public nuint channels_count;
    public cgltf_extras extras;
    public nuint extensions_count;
    public cgltf_extension* extensions;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_material_variant
{
    public byte* name;
    public cgltf_extras extras;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_asset
{
    public byte* copyright;
    public byte* generator;
    public byte* version;
    public byte* min_version;
    public cgltf_extras extras;
    public nuint extensions_count;
    public cgltf_extension* extensions;
}

/// The whole document. One of these comes back from a parse and everything else is read by
/// walking it.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct cgltf_data
{
    public cgltf_file_type file_type;
    public void* file_data;
    public nuint file_size;

    public cgltf_asset asset;

    public cgltf_mesh* meshes;
    public nuint meshes_count;

    public cgltf_material* materials;
    public nuint materials_count;

    public cgltf_accessor* accessors;
    public nuint accessors_count;

    public cgltf_buffer_view* buffer_views;
    public nuint buffer_views_count;

    public cgltf_buffer* buffers;
    public nuint buffers_count;

    public cgltf_image* images;
    public nuint images_count;

    public cgltf_texture* textures;
    public nuint textures_count;

    public cgltf_sampler* samplers;
    public nuint samplers_count;

    public cgltf_skin* skins;
    public nuint skins_count;

    public cgltf_camera* cameras;
    public nuint cameras_count;

    public cgltf_light* lights;
    public nuint lights_count;

    public cgltf_node* nodes;
    public nuint nodes_count;

    public cgltf_scene* scenes;
    public nuint scenes_count;

    public cgltf_scene* scene;

    public cgltf_animation* animations;
    public nuint animations_count;

    public cgltf_material_variant* variants;
    public nuint variants_count;

    public cgltf_extras extras;

    public nuint data_extensions_count;
    public cgltf_extension* data_extensions;

    public byte** extensions_used;
    public nuint extensions_used_count;

    public byte** extensions_required;
    public nuint extensions_required_count;

    public byte* json;
    public nuint json_size;

    public void* bin;
    public nuint bin_size;

    public cgltf_memory_options memory;
    public cgltf_file_options file;
}

public static unsafe partial class CgltfNative
{
    private const string LibraryName = "cgltf";

    [LibraryImport(LibraryName)]
    public static partial cgltf_result cgltf_parse(cgltf_options* options, void* data,
        nuint size, cgltf_data** out_data);

    [LibraryImport(LibraryName)]
    public static partial cgltf_result cgltf_parse_file(cgltf_options* options, byte* path,
        cgltf_data** out_data);

    [LibraryImport(LibraryName)]
    public static partial cgltf_result cgltf_load_buffers(cgltf_options* options,
        cgltf_data* data, byte* gltf_path);

    [LibraryImport(LibraryName)]
    public static partial cgltf_result cgltf_load_buffer_base64(cgltf_options* options,
        nuint size, byte* base64, void** out_data);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_decode_string(byte* str);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_decode_uri(byte* uri);

    [LibraryImport(LibraryName)]
    public static partial cgltf_result cgltf_validate(cgltf_data* data);

    [LibraryImport(LibraryName)]
    public static partial void cgltf_free(cgltf_data* data);

    [LibraryImport(LibraryName)]
    public static partial void cgltf_node_transform_local(cgltf_node* node, float* out_matrix);

    [LibraryImport(LibraryName)]
    public static partial void cgltf_node_transform_world(cgltf_node* node, float* out_matrix);

    [LibraryImport(LibraryName)]
    public static partial byte* cgltf_buffer_view_data(cgltf_buffer_view* view);

    [LibraryImport(LibraryName)]
    public static partial cgltf_accessor* cgltf_find_accessor(cgltf_primitive* prim,
        cgltf_attribute_type type, int index);

    /// NO BOUNDS CHECK ON `index`. cgltf computes `offset + stride * index` and reads, so an
    /// index at or past the accessor's `count` is an out of bounds read of the buffer that
    /// still returns 1. The CALLER has to bound the index against `accessor->count`.
    ///
    /// `cgltf_accessor_unpack_floats` is the one call that does the bound itself: it clamps to
    /// what is available, and with a null output it answers how many floats that is.
    [LibraryImport(LibraryName)]
    public static partial int cgltf_accessor_read_float(cgltf_accessor* accessor, nuint index,
        float* @out, nuint element_size);

    /// No bounds check on `index`, as `cgltf_accessor_read_float`.
    [LibraryImport(LibraryName)]
    public static partial int cgltf_accessor_read_uint(cgltf_accessor* accessor, nuint index,
        uint* @out, nuint element_size);

    /// No bounds check on `index`, as `cgltf_accessor_read_float`.
    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_accessor_read_index(cgltf_accessor* accessor,
        nuint index);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_num_components(cgltf_type type);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_component_size(cgltf_component_type component_type);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_calc_size(cgltf_type type,
        cgltf_component_type component_type);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_accessor_unpack_floats(cgltf_accessor* accessor,
        float* @out, nuint float_count);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_accessor_unpack_indices(cgltf_accessor* accessor,
        void* @out, nuint out_component_size, nuint index_count);

    /// Deprecated and will be removed in the future; use `cgltf_extras.data` instead.
    [LibraryImport(LibraryName)]
    public static partial cgltf_result cgltf_copy_extras_json(cgltf_data* data,
        cgltf_extras* extras, byte* dest, nuint* dest_size);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_mesh_index(cgltf_data* data, cgltf_mesh* @object);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_material_index(cgltf_data* data, cgltf_material* @object);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_accessor_index(cgltf_data* data, cgltf_accessor* @object);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_buffer_view_index(cgltf_data* data,
        cgltf_buffer_view* @object);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_buffer_index(cgltf_data* data, cgltf_buffer* @object);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_image_index(cgltf_data* data, cgltf_image* @object);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_texture_index(cgltf_data* data, cgltf_texture* @object);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_sampler_index(cgltf_data* data, cgltf_sampler* @object);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_skin_index(cgltf_data* data, cgltf_skin* @object);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_camera_index(cgltf_data* data, cgltf_camera* @object);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_light_index(cgltf_data* data, cgltf_light* @object);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_node_index(cgltf_data* data, cgltf_node* @object);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_scene_index(cgltf_data* data, cgltf_scene* @object);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_animation_index(cgltf_data* data,
        cgltf_animation* @object);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_animation_sampler_index(cgltf_animation* animation,
        cgltf_animation_sampler* @object);

    [LibraryImport(LibraryName)]
    public static partial nuint cgltf_animation_channel_index(cgltf_animation* animation,
        cgltf_animation_channel* @object);
}
