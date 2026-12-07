// GENERATED from ../ufbx-Beef/src/ufbx.bf by generate.py beside this project, which
// checks on its way out that every Beef declaration arrived (`generate.py --audit`
// re-runs that check and writes nothing). Do NOT edit by hand: fix the generator and
// run it again, so the next ufbx bump is one command rather than a hand patch.
//
// ufbx - a single file FBX loader.
//
// Source: https://github.com/ufbx/ufbx
// License: MIT (ufbx/LICENSE)
//
// ufbx_real IS DOUBLE, and that is the fact to know before reading anything else here.
// ufbx.h defaults UFBX_REAL_TYPE to double, and nothing in this dependency's build
// defines UFBX_REAL_IS_FLOAT, so every position, normal and matrix in this file is
// doubles. Taking it for float would halve the size of most structs in the file.
//
// A bare `bool` is ONE byte, so it maps to `byte`: C#'s bool is not blittable and
// marshals as a four byte Win32 BOOL, which would shift every field after one.
//
// The Beef's typealiases are substituted inline, because a C# `global using` is per
// assembly and a project referencing this one cannot see it:
//
//   ufbx_alloc_fn    delegate* unmanaged[Cdecl]<void*, nuint, void*>
//   ufbx_close_fn    delegate* unmanaged[Cdecl]<void*, void>
//   ufbx_close_memory_fn delegate* unmanaged[Cdecl]<void*, void*, nuint, void>
//   ufbx_free_allocator_fn delegate* unmanaged[Cdecl]<void*, void>
//   ufbx_free_fn     delegate* unmanaged[Cdecl]<void*, void*, nuint, void>
//   ufbx_open_file_context nuint
//   ufbx_open_file_fn delegate* unmanaged[Cdecl]<void*, ufbx_stream*, byte*, nuint, ufbx_open_file_info*, byte>
//   ufbx_progress_fn delegate* unmanaged[Cdecl]<void*, ufbx_progress*, ufbx_progress_result>
//   ufbx_read_fn     delegate* unmanaged[Cdecl]<void*, void*, nuint, nuint>
//   ufbx_real        double
//   ufbx_realloc_fn  delegate* unmanaged[Cdecl]<void*, void*, nuint, nuint, void*>
//   ufbx_size_fn     delegate* unmanaged[Cdecl]<void*, ulong>
//   ufbx_skip_fn     delegate* unmanaged[Cdecl]<void*, nuint, byte>
//   ufbx_thread_pool_context nuint
//   ufbx_thread_pool_free_fn delegate* unmanaged[Cdecl]<void*, nuint, void>
//   ufbx_thread_pool_init_fn delegate* unmanaged[Cdecl]<void*, nuint, ufbx_thread_pool_info*, byte>
//   ufbx_thread_pool_run_fn delegate* unmanaged[Cdecl]<void*, nuint, uint, uint, uint, void>
//   ufbx_thread_pool_wait_fn delegate* unmanaged[Cdecl]<void*, nuint, uint, uint, void>

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Ufbx;

public static class UfbxConstants
{
    public const uint UFBX_NO_INDEX = ~0u;

    public const uint UFBX_ERROR_STACK_MAX_DEPTH = 8;

    public const uint UFBX_ERROR_INFO_LENGTH = 256;

    public const uint UFBX_PANIC_MESSAGE_LENGTH = 256;

    public const uint UFBX_ELEMENT_TYPE_COUNT = 42;

    public const uint UFBX_MATERIAL_FBX_MAP_COUNT = 20;

    public const uint UFBX_MATERIAL_PBR_MAP_COUNT = 56;

    public const uint UFBX_MATERIAL_FEATURE_COUNT = 23;

    public const uint UFBX_WARNING_TYPE_COUNT = 15;
}

// ---- inline arrays -----------------------------------------------------------------
//
// Beef's `T[N]` field is inline storage, and C#'s counterpart is an [InlineArray], one
// type per width. Same reasoning as the matrices in Core/Math, in the divergences.

[InlineArray(3)]
public struct Inlineboolx3
{
    private byte m_element0;
}

[InlineArray(15)]
public struct Inlineboolx15
{
    private byte m_element0;
}

[InlineArray(256)]
public struct Inlinechar8x256
{
    private byte m_element0;
}

[InlineArray(3)]
/// 3 pointers to ufbx_anim_curve*, as nint because C# will not make an inline array of
/// a pointer type. Cast an element to ufbx_anim_curve* to use it.
public struct Inlineufbx_anim_curvePtrx3
{
    private nint m_element0;
}

[InlineArray(8)]
public struct Inlineufbx_error_framex8
{
    private ufbx_error_frame m_element0;
}

[InlineArray(4)]
public struct Inlineufbx_realx4
{
    private double m_element0;
}

[InlineArray(2)]
public struct Inlineuint32x2
{
    private uint m_element0;
}

[InlineArray(4)]
public struct Inlineuint32x4
{
    private uint m_element0;
}

[InlineArray(1024)]
public struct Inlineuint64x1024
{
    private ulong m_element0;
}

// ---- enums -------------------------------------------------------------------------

public enum ufbx_rotation_order : int
{
    UFBX_ROTATION_ORDER_XYZ,
    UFBX_ROTATION_ORDER_XZY,
    UFBX_ROTATION_ORDER_YZX,
    UFBX_ROTATION_ORDER_YXZ,
    UFBX_ROTATION_ORDER_ZXY,
    UFBX_ROTATION_ORDER_ZYX,
    UFBX_ROTATION_ORDER_SPHERIC,
}

public enum ufbx_dom_value_type : int
{
    UFBX_DOM_VALUE_NUMBER,
    UFBX_DOM_VALUE_STRING,
    UFBX_DOM_VALUE_BLOB,
    UFBX_DOM_VALUE_ARRAY_I32,
    UFBX_DOM_VALUE_ARRAY_I64,
    UFBX_DOM_VALUE_ARRAY_F32,
    UFBX_DOM_VALUE_ARRAY_F64,
    UFBX_DOM_VALUE_ARRAY_BLOB,
    UFBX_DOM_VALUE_ARRAY_IGNORED,
}

public enum ufbx_prop_type : int
{
    UFBX_PROP_UNKNOWN,
    UFBX_PROP_BOOLEAN,
    UFBX_PROP_INTEGER,
    UFBX_PROP_NUMBER,
    UFBX_PROP_VECTOR,
    UFBX_PROP_COLOR,
    UFBX_PROP_COLOR_WITH_ALPHA,
    UFBX_PROP_STRING,
    UFBX_PROP_DATE_TIME,
    UFBX_PROP_TRANSLATION,
    UFBX_PROP_ROTATION,
    UFBX_PROP_SCALING,
    UFBX_PROP_DISTANCE,
    UFBX_PROP_COMPOUND,
    UFBX_PROP_BLOB,
    UFBX_PROP_REFERENCE,
}

public enum ufbx_prop_flags : uint
{
    UFBX_PROP_FLAG_ANIMATABLE = 0x1,
    UFBX_PROP_FLAG_USER_DEFINED = 0x2,
    UFBX_PROP_FLAG_HIDDEN = 0x4,
    UFBX_PROP_FLAG_LOCK_X = 0x10,
    UFBX_PROP_FLAG_LOCK_Y = 0x20,
    UFBX_PROP_FLAG_LOCK_Z = 0x40,
    UFBX_PROP_FLAG_LOCK_W = 0x80,
    UFBX_PROP_FLAG_MUTE_X = 0x100,
    UFBX_PROP_FLAG_MUTE_Y = 0x200,
    UFBX_PROP_FLAG_MUTE_Z = 0x400,
    UFBX_PROP_FLAG_MUTE_W = 0x800,
    UFBX_PROP_FLAG_SYNTHETIC = 0x1000,
    UFBX_PROP_FLAG_ANIMATED = 0x2000,
    UFBX_PROP_FLAG_NOT_FOUND = 0x4000,
    UFBX_PROP_FLAG_CONNECTED = 0x8000,
    UFBX_PROP_FLAG_NO_VALUE = 0x10000,
    UFBX_PROP_FLAG_OVERRIDDEN = 0x20000,
    UFBX_PROP_FLAG_VALUE_REAL = 0x100000,
    UFBX_PROP_FLAG_VALUE_VEC2 = 0x200000,
    UFBX_PROP_FLAG_VALUE_VEC3 = 0x400000,
    UFBX_PROP_FLAG_VALUE_VEC4 = 0x800000,
    UFBX_PROP_FLAG_VALUE_INT = 0x01000000,
    UFBX_PROP_FLAG_VALUE_STR = 0x02000000,
    UFBX_PROP_FLAG_VALUE_BLOB = 0x04000000,
}

public enum ufbx_element_type : int
{
    UFBX_ELEMENT_UNKNOWN,
    UFBX_ELEMENT_NODE,
    UFBX_ELEMENT_MESH,
    UFBX_ELEMENT_LIGHT,
    UFBX_ELEMENT_CAMERA,
    UFBX_ELEMENT_BONE,
    UFBX_ELEMENT_EMPTY,
    UFBX_ELEMENT_LINE_CURVE,
    UFBX_ELEMENT_NURBS_CURVE,
    UFBX_ELEMENT_NURBS_SURFACE,
    UFBX_ELEMENT_NURBS_TRIM_SURFACE,
    UFBX_ELEMENT_NURBS_TRIM_BOUNDARY,
    UFBX_ELEMENT_PROCEDURAL_GEOMETRY,
    UFBX_ELEMENT_STEREO_CAMERA,
    UFBX_ELEMENT_CAMERA_SWITCHER,
    UFBX_ELEMENT_MARKER,
    UFBX_ELEMENT_LOD_GROUP,
    UFBX_ELEMENT_SKIN_DEFORMER,
    UFBX_ELEMENT_SKIN_CLUSTER,
    UFBX_ELEMENT_BLEND_DEFORMER,
    UFBX_ELEMENT_BLEND_CHANNEL,
    UFBX_ELEMENT_BLEND_SHAPE,
    UFBX_ELEMENT_CACHE_DEFORMER,
    UFBX_ELEMENT_CACHE_FILE,
    UFBX_ELEMENT_MATERIAL,
    UFBX_ELEMENT_TEXTURE,
    UFBX_ELEMENT_VIDEO,
    UFBX_ELEMENT_SHADER,
    UFBX_ELEMENT_SHADER_BINDING,
    UFBX_ELEMENT_ANIM_STACK,
    UFBX_ELEMENT_ANIM_LAYER,
    UFBX_ELEMENT_ANIM_VALUE,
    UFBX_ELEMENT_ANIM_CURVE,
    UFBX_ELEMENT_DISPLAY_LAYER,
    UFBX_ELEMENT_SELECTION_SET,
    UFBX_ELEMENT_SELECTION_NODE,
    UFBX_ELEMENT_CHARACTER,
    UFBX_ELEMENT_CONSTRAINT,
    UFBX_ELEMENT_AUDIO_LAYER,
    UFBX_ELEMENT_AUDIO_CLIP,
    UFBX_ELEMENT_POSE,
    UFBX_ELEMENT_METADATA_OBJECT,
    UFBX_ELEMENT_TYPE_FIRST_ATTRIB = UFBX_ELEMENT_MESH,
    UFBX_ELEMENT_TYPE_LAST_ATTRIB = UFBX_ELEMENT_LOD_GROUP,
}

public enum ufbx_inherit_mode : int
{
    UFBX_INHERIT_MODE_NORMAL,
    UFBX_INHERIT_MODE_IGNORE_PARENT_SCALE,
    UFBX_INHERIT_MODE_COMPONENTWISE_SCALE,
}

public enum ufbx_mirror_axis : int
{
    UFBX_MIRROR_AXIS_NONE,
    UFBX_MIRROR_AXIS_X,
    UFBX_MIRROR_AXIS_Y,
    UFBX_MIRROR_AXIS_Z,
}

public enum ufbx_light_type : int
{
    UFBX_LIGHT_POINT,
    UFBX_LIGHT_DIRECTIONAL,
    UFBX_LIGHT_SPOT,
    UFBX_LIGHT_AREA,
    UFBX_LIGHT_VOLUME,
}

public enum ufbx_light_decay : int
{
    UFBX_LIGHT_DECAY_NONE,
    UFBX_LIGHT_DECAY_LINEAR,
    UFBX_LIGHT_DECAY_QUADRATIC,
    UFBX_LIGHT_DECAY_CUBIC,
}

public enum ufbx_light_area_shape : int
{
    UFBX_LIGHT_AREA_SHAPE_RECTANGLE,
    UFBX_LIGHT_AREA_SHAPE_SPHERE,
}

public enum ufbx_projection_mode : int
{
    UFBX_PROJECTION_MODE_PERSPECTIVE,
    UFBX_PROJECTION_MODE_ORTHOGRAPHIC,
}

public enum ufbx_aspect_mode : int
{
    UFBX_ASPECT_MODE_WINDOW_SIZE,
    UFBX_ASPECT_MODE_FIXED_RATIO,
    UFBX_ASPECT_MODE_FIXED_RESOLUTION,
    UFBX_ASPECT_MODE_FIXED_WIDTH,
    UFBX_ASPECT_MODE_FIXED_HEIGHT,
}

public enum ufbx_aperture_mode : int
{
    UFBX_APERTURE_MODE_HORIZONTAL_AND_VERTICAL,
    UFBX_APERTURE_MODE_HORIZONTAL,
    UFBX_APERTURE_MODE_VERTICAL,
    UFBX_APERTURE_MODE_FOCAL_LENGTH,
}

public enum ufbx_gate_fit : int
{
    UFBX_GATE_FIT_NONE,
    UFBX_GATE_FIT_VERTICAL,
    UFBX_GATE_FIT_HORIZONTAL,
    UFBX_GATE_FIT_FILL,
    UFBX_GATE_FIT_OVERSCAN,
    UFBX_GATE_FIT_STRETCH,
}

public enum ufbx_aperture_format : int
{
    UFBX_APERTURE_FORMAT_CUSTOM,
    UFBX_APERTURE_FORMAT_16MM_THEATRICAL,
    UFBX_APERTURE_FORMAT_SUPER_16MM,
    UFBX_APERTURE_FORMAT_35MM_ACADEMY,
    UFBX_APERTURE_FORMAT_35MM_TV_PROJECTION,
    UFBX_APERTURE_FORMAT_35MM_FULL_APERTURE,
    UFBX_APERTURE_FORMAT_35MM_185_PROJECTION,
    UFBX_APERTURE_FORMAT_35MM_ANAMORPHIC,
    UFBX_APERTURE_FORMAT_70MM_PROJECTION,
    UFBX_APERTURE_FORMAT_VISTAVISION,
    UFBX_APERTURE_FORMAT_DYNAVISION,
    UFBX_APERTURE_FORMAT_IMAX,
}

public enum ufbx_coordinate_axis : int
{
    UFBX_COORDINATE_AXIS_POSITIVE_X,
    UFBX_COORDINATE_AXIS_NEGATIVE_X,
    UFBX_COORDINATE_AXIS_POSITIVE_Y,
    UFBX_COORDINATE_AXIS_NEGATIVE_Y,
    UFBX_COORDINATE_AXIS_POSITIVE_Z,
    UFBX_COORDINATE_AXIS_NEGATIVE_Z,
    UFBX_COORDINATE_AXIS_UNKNOWN,
}

public enum ufbx_nurbs_topology : int
{
    UFBX_NURBS_TOPOLOGY_OPEN,
    UFBX_NURBS_TOPOLOGY_PERIODIC,
    UFBX_NURBS_TOPOLOGY_CLOSED,
}

public enum ufbx_marker_type : int
{
    UFBX_MARKER_UNKNOWN,
    UFBX_MARKER_FK_EFFECTOR,
    UFBX_MARKER_IK_EFFECTOR,
}

public enum ufbx_lod_display : int
{
    UFBX_LOD_DISPLAY_USE_LOD,
    UFBX_LOD_DISPLAY_SHOW,
    UFBX_LOD_DISPLAY_HIDE,
}

public enum ufbx_subdivision_display_mode : int
{
    UFBX_SUBDIVISION_DISPLAY_DISABLED,
    UFBX_SUBDIVISION_DISPLAY_HULL,
    UFBX_SUBDIVISION_DISPLAY_HULL_AND_SMOOTH,
    UFBX_SUBDIVISION_DISPLAY_SMOOTH,
}

public enum ufbx_subdivision_boundary : int
{
    UFBX_SUBDIVISION_BOUNDARY_DEFAULT,
    UFBX_SUBDIVISION_BOUNDARY_LEGACY,
    UFBX_SUBDIVISION_BOUNDARY_SHARP_CORNERS,
    UFBX_SUBDIVISION_BOUNDARY_SHARP_NONE,
    UFBX_SUBDIVISION_BOUNDARY_SHARP_BOUNDARY,
    UFBX_SUBDIVISION_BOUNDARY_SHARP_INTERIOR,
}

public enum ufbx_skinning_method : int
{
    UFBX_SKINNING_METHOD_LINEAR,
    UFBX_SKINNING_METHOD_RIGID,
    UFBX_SKINNING_METHOD_DUAL_QUATERNION,
    UFBX_SKINNING_METHOD_BLENDED_DQ_LINEAR,
}

public enum ufbx_cache_file_format : int
{
    UFBX_CACHE_FILE_FORMAT_UNKNOWN,
    UFBX_CACHE_FILE_FORMAT_PC2,
    UFBX_CACHE_FILE_FORMAT_MC,
}

public enum ufbx_cache_data_format : int
{
    UFBX_CACHE_DATA_FORMAT_UNKNOWN,
    UFBX_CACHE_DATA_FORMAT_REAL_FLOAT,
    UFBX_CACHE_DATA_FORMAT_VEC3_FLOAT,
    UFBX_CACHE_DATA_FORMAT_REAL_DOUBLE,
    UFBX_CACHE_DATA_FORMAT_VEC3_DOUBLE,
}

public enum ufbx_cache_data_encoding : int
{
    UFBX_CACHE_DATA_ENCODING_UNKNOWN,
    UFBX_CACHE_DATA_ENCODING_LITTLE_ENDIAN,
    UFBX_CACHE_DATA_ENCODING_BIG_ENDIAN,
}

public enum ufbx_cache_interpretation : int
{
    UFBX_CACHE_INTERPRETATION_UNKNOWN,
    UFBX_CACHE_INTERPRETATION_POINTS,
    UFBX_CACHE_INTERPRETATION_VERTEX_POSITION,
    UFBX_CACHE_INTERPRETATION_VERTEX_NORMAL,
}

public enum ufbx_shader_type : int
{
    UFBX_SHADER_UNKNOWN,
    UFBX_SHADER_FBX_LAMBERT,
    UFBX_SHADER_FBX_PHONG,
    UFBX_SHADER_OSL_STANDARD_SURFACE,
    UFBX_SHADER_ARNOLD_STANDARD_SURFACE,
    UFBX_SHADER_3DS_MAX_PHYSICAL_MATERIAL,
    UFBX_SHADER_3DS_MAX_PBR_METAL_ROUGH,
    UFBX_SHADER_3DS_MAX_PBR_SPEC_GLOSS,
    UFBX_SHADER_GLTF_MATERIAL,
    UFBX_SHADER_OPENPBR_MATERIAL,
    UFBX_SHADER_SHADERFX_GRAPH,
    UFBX_SHADER_BLENDER_PHONG,
    UFBX_SHADER_WAVEFRONT_MTL,
}

public enum ufbx_material_fbx_map : int
{
    UFBX_MATERIAL_FBX_DIFFUSE_FACTOR,
    UFBX_MATERIAL_FBX_DIFFUSE_COLOR,
    UFBX_MATERIAL_FBX_SPECULAR_FACTOR,
    UFBX_MATERIAL_FBX_SPECULAR_COLOR,
    UFBX_MATERIAL_FBX_SPECULAR_EXPONENT,
    UFBX_MATERIAL_FBX_REFLECTION_FACTOR,
    UFBX_MATERIAL_FBX_REFLECTION_COLOR,
    UFBX_MATERIAL_FBX_TRANSPARENCY_FACTOR,
    UFBX_MATERIAL_FBX_TRANSPARENCY_COLOR,
    UFBX_MATERIAL_FBX_EMISSION_FACTOR,
    UFBX_MATERIAL_FBX_EMISSION_COLOR,
    UFBX_MATERIAL_FBX_AMBIENT_FACTOR,
    UFBX_MATERIAL_FBX_AMBIENT_COLOR,
    UFBX_MATERIAL_FBX_NORMAL_MAP,
    UFBX_MATERIAL_FBX_BUMP,
    UFBX_MATERIAL_FBX_BUMP_FACTOR,
    UFBX_MATERIAL_FBX_DISPLACEMENT_FACTOR,
    UFBX_MATERIAL_FBX_DISPLACEMENT,
    UFBX_MATERIAL_FBX_VECTOR_DISPLACEMENT_FACTOR,
    UFBX_MATERIAL_FBX_VECTOR_DISPLACEMENT,
}

public enum ufbx_material_pbr_map : int
{
    UFBX_MATERIAL_PBR_BASE_FACTOR,
    UFBX_MATERIAL_PBR_BASE_COLOR,
    UFBX_MATERIAL_PBR_ROUGHNESS,
    UFBX_MATERIAL_PBR_METALNESS,
    UFBX_MATERIAL_PBR_DIFFUSE_ROUGHNESS,
    UFBX_MATERIAL_PBR_SPECULAR_FACTOR,
    UFBX_MATERIAL_PBR_SPECULAR_COLOR,
    UFBX_MATERIAL_PBR_SPECULAR_IOR,
    UFBX_MATERIAL_PBR_SPECULAR_ANISOTROPY,
    UFBX_MATERIAL_PBR_SPECULAR_ROTATION,
    UFBX_MATERIAL_PBR_TRANSMISSION_FACTOR,
    UFBX_MATERIAL_PBR_TRANSMISSION_COLOR,
    UFBX_MATERIAL_PBR_TRANSMISSION_DEPTH,
    UFBX_MATERIAL_PBR_TRANSMISSION_SCATTER,
    UFBX_MATERIAL_PBR_TRANSMISSION_SCATTER_ANISOTROPY,
    UFBX_MATERIAL_PBR_TRANSMISSION_DISPERSION,
    UFBX_MATERIAL_PBR_TRANSMISSION_ROUGHNESS,
    UFBX_MATERIAL_PBR_TRANSMISSION_EXTRA_ROUGHNESS,
    UFBX_MATERIAL_PBR_TRANSMISSION_PRIORITY,
    UFBX_MATERIAL_PBR_TRANSMISSION_ENABLE_IN_AOV,
    UFBX_MATERIAL_PBR_SUBSURFACE_FACTOR,
    UFBX_MATERIAL_PBR_SUBSURFACE_COLOR,
    UFBX_MATERIAL_PBR_SUBSURFACE_RADIUS,
    UFBX_MATERIAL_PBR_SUBSURFACE_SCALE,
    UFBX_MATERIAL_PBR_SUBSURFACE_ANISOTROPY,
    UFBX_MATERIAL_PBR_SUBSURFACE_TINT_COLOR,
    UFBX_MATERIAL_PBR_SUBSURFACE_TYPE,
    UFBX_MATERIAL_PBR_SHEEN_FACTOR,
    UFBX_MATERIAL_PBR_SHEEN_COLOR,
    UFBX_MATERIAL_PBR_SHEEN_ROUGHNESS,
    UFBX_MATERIAL_PBR_COAT_FACTOR,
    UFBX_MATERIAL_PBR_COAT_COLOR,
    UFBX_MATERIAL_PBR_COAT_ROUGHNESS,
    UFBX_MATERIAL_PBR_COAT_IOR,
    UFBX_MATERIAL_PBR_COAT_ANISOTROPY,
    UFBX_MATERIAL_PBR_COAT_ROTATION,
    UFBX_MATERIAL_PBR_COAT_NORMAL,
    UFBX_MATERIAL_PBR_COAT_AFFECT_BASE_COLOR,
    UFBX_MATERIAL_PBR_COAT_AFFECT_BASE_ROUGHNESS,
    UFBX_MATERIAL_PBR_THIN_FILM_FACTOR,
    UFBX_MATERIAL_PBR_THIN_FILM_THICKNESS,
    UFBX_MATERIAL_PBR_THIN_FILM_IOR,
    UFBX_MATERIAL_PBR_EMISSION_FACTOR,
    UFBX_MATERIAL_PBR_EMISSION_COLOR,
    UFBX_MATERIAL_PBR_OPACITY,
    UFBX_MATERIAL_PBR_INDIRECT_DIFFUSE,
    UFBX_MATERIAL_PBR_INDIRECT_SPECULAR,
    UFBX_MATERIAL_PBR_NORMAL_MAP,
    UFBX_MATERIAL_PBR_TANGENT_MAP,
    UFBX_MATERIAL_PBR_DISPLACEMENT_MAP,
    UFBX_MATERIAL_PBR_MATTE_FACTOR,
    UFBX_MATERIAL_PBR_MATTE_COLOR,
    UFBX_MATERIAL_PBR_AMBIENT_OCCLUSION,
    UFBX_MATERIAL_PBR_GLOSSINESS,
    UFBX_MATERIAL_PBR_COAT_GLOSSINESS,
    UFBX_MATERIAL_PBR_TRANSMISSION_GLOSSINESS,
}

public enum ufbx_material_feature : int
{
    UFBX_MATERIAL_FEATURE_PBR,
    UFBX_MATERIAL_FEATURE_METALNESS,
    UFBX_MATERIAL_FEATURE_DIFFUSE,
    UFBX_MATERIAL_FEATURE_SPECULAR,
    UFBX_MATERIAL_FEATURE_EMISSION,
    UFBX_MATERIAL_FEATURE_TRANSMISSION,
    UFBX_MATERIAL_FEATURE_COAT,
    UFBX_MATERIAL_FEATURE_SHEEN,
    UFBX_MATERIAL_FEATURE_OPACITY,
    UFBX_MATERIAL_FEATURE_AMBIENT_OCCLUSION,
    UFBX_MATERIAL_FEATURE_MATTE,
    UFBX_MATERIAL_FEATURE_UNLIT,
    UFBX_MATERIAL_FEATURE_IOR,
    UFBX_MATERIAL_FEATURE_DIFFUSE_ROUGHNESS,
    UFBX_MATERIAL_FEATURE_TRANSMISSION_ROUGHNESS,
    UFBX_MATERIAL_FEATURE_THIN_WALLED,
    UFBX_MATERIAL_FEATURE_CAUSTICS,
    UFBX_MATERIAL_FEATURE_EXIT_TO_BACKGROUND,
    UFBX_MATERIAL_FEATURE_INTERNAL_REFLECTIONS,
    UFBX_MATERIAL_FEATURE_DOUBLE_SIDED,
    UFBX_MATERIAL_FEATURE_ROUGHNESS_AS_GLOSSINESS,
    UFBX_MATERIAL_FEATURE_COAT_ROUGHNESS_AS_GLOSSINESS,
    UFBX_MATERIAL_FEATURE_TRANSMISSION_ROUGHNESS_AS_GLOSSINESS,
}

public enum ufbx_texture_type : int
{
    UFBX_TEXTURE_FILE,
    UFBX_TEXTURE_LAYERED,
    UFBX_TEXTURE_PROCEDURAL,
    UFBX_TEXTURE_SHADER,
}

public enum ufbx_blend_mode : int
{
    UFBX_BLEND_TRANSLUCENT,
    UFBX_BLEND_ADDITIVE,
    UFBX_BLEND_MULTIPLY,
    UFBX_BLEND_MULTIPLY_2X,
    UFBX_BLEND_OVER,
    UFBX_BLEND_REPLACE,
    UFBX_BLEND_DISSOLVE,
    UFBX_BLEND_DARKEN,
    UFBX_BLEND_COLOR_BURN,
    UFBX_BLEND_LINEAR_BURN,
    UFBX_BLEND_DARKER_COLOR,
    UFBX_BLEND_LIGHTEN,
    UFBX_BLEND_SCREEN,
    UFBX_BLEND_COLOR_DODGE,
    UFBX_BLEND_LINEAR_DODGE,
    UFBX_BLEND_LIGHTER_COLOR,
    UFBX_BLEND_SOFT_LIGHT,
    UFBX_BLEND_HARD_LIGHT,
    UFBX_BLEND_VIVID_LIGHT,
    UFBX_BLEND_LINEAR_LIGHT,
    UFBX_BLEND_PIN_LIGHT,
    UFBX_BLEND_HARD_MIX,
    UFBX_BLEND_DIFFERENCE,
    UFBX_BLEND_EXCLUSION,
    UFBX_BLEND_SUBTRACT,
    UFBX_BLEND_DIVIDE,
    UFBX_BLEND_HUE,
    UFBX_BLEND_SATURATION,
    UFBX_BLEND_COLOR,
    UFBX_BLEND_LUMINOSITY,
    UFBX_BLEND_OVERLAY,
}

public enum ufbx_wrap_mode : int
{
    UFBX_WRAP_REPEAT,
    UFBX_WRAP_CLAMP,
}

public enum ufbx_shader_texture_type : int
{
    UFBX_SHADER_TEXTURE_UNKNOWN,
    UFBX_SHADER_TEXTURE_SELECT_OUTPUT,
    UFBX_SHADER_TEXTURE_OSL,
}

public enum ufbx_interpolation : int
{
    UFBX_INTERPOLATION_CONSTANT_PREV,
    UFBX_INTERPOLATION_CONSTANT_NEXT,
    UFBX_INTERPOLATION_LINEAR,
    UFBX_INTERPOLATION_CUBIC,
}

public enum ufbx_extrapolation_mode : int
{
    UFBX_EXTRAPOLATION_CONSTANT,
    UFBX_EXTRAPOLATION_REPEAT,
    UFBX_EXTRAPOLATION_MIRROR,
    UFBX_EXTRAPOLATION_SLOPE,
    UFBX_EXTRAPOLATION_REPEAT_RELATIVE,
}

public enum ufbx_constraint_type : int
{
    UFBX_CONSTRAINT_UNKNOWN,
    UFBX_CONSTRAINT_AIM,
    UFBX_CONSTRAINT_PARENT,
    UFBX_CONSTRAINT_POSITION,
    UFBX_CONSTRAINT_ROTATION,
    UFBX_CONSTRAINT_SCALE,
    UFBX_CONSTRAINT_SINGLE_CHAIN_IK,
}

public enum ufbx_constraint_aim_up_type : int
{
    UFBX_CONSTRAINT_AIM_UP_SCENE,
    UFBX_CONSTRAINT_AIM_UP_TO_NODE,
    UFBX_CONSTRAINT_AIM_UP_ALIGN_NODE,
    UFBX_CONSTRAINT_AIM_UP_VECTOR,
    UFBX_CONSTRAINT_AIM_UP_NONE,
}

public enum ufbx_constraint_ik_pole_type : int
{
    UFBX_CONSTRAINT_IK_POLE_VECTOR,
    UFBX_CONSTRAINT_IK_POLE_NODE,
}

public enum ufbx_exporter : int
{
    UFBX_EXPORTER_UNKNOWN,
    UFBX_EXPORTER_FBX_SDK,
    UFBX_EXPORTER_BLENDER_BINARY,
    UFBX_EXPORTER_BLENDER_ASCII,
    UFBX_EXPORTER_MOTION_BUILDER,
}

public enum ufbx_file_format : int
{
    UFBX_FILE_FORMAT_UNKNOWN,
    UFBX_FILE_FORMAT_FBX,
    UFBX_FILE_FORMAT_OBJ,
    UFBX_FILE_FORMAT_MTL,
}

public enum ufbx_warning_type : int
{
    UFBX_WARNING_MISSING_EXTERNAL_FILE,
    UFBX_WARNING_IMPLICIT_MTL,
    UFBX_WARNING_TRUNCATED_ARRAY,
    UFBX_WARNING_MISSING_GEOMETRY_DATA,
    UFBX_WARNING_DUPLICATE_CONNECTION,
    UFBX_WARNING_BAD_VERTEX_W_ATTRIBUTE,
    UFBX_WARNING_MISSING_POLYGON_MAPPING,
    UFBX_WARNING_UNSUPPORTED_VERSION,
    UFBX_WARNING_INDEX_CLAMPED,
    UFBX_WARNING_BAD_UNICODE,
    UFBX_WARNING_BAD_BASE64_CONTENT,
    UFBX_WARNING_BAD_ELEMENT_CONNECTED_TO_ROOT,
    UFBX_WARNING_DUPLICATE_OBJECT_ID,
    UFBX_WARNING_EMPTY_FACE_REMOVED,
    UFBX_WARNING_UNKNOWN_OBJ_DIRECTIVE,
    UFBX_WARNING_TYPE_FIRST_DEDUPLICATED = UFBX_WARNING_INDEX_CLAMPED,
}

public enum ufbx_thumbnail_format : int
{
    UFBX_THUMBNAIL_FORMAT_UNKNOWN,
    UFBX_THUMBNAIL_FORMAT_RGB_24,
    UFBX_THUMBNAIL_FORMAT_RGBA_32,
}

public enum ufbx_space_conversion : int
{
    UFBX_SPACE_CONVERSION_TRANSFORM_ROOT,
    UFBX_SPACE_CONVERSION_ADJUST_TRANSFORMS,
    UFBX_SPACE_CONVERSION_MODIFY_GEOMETRY,
}

public enum ufbx_geometry_transform_handling : int
{
    UFBX_GEOMETRY_TRANSFORM_HANDLING_PRESERVE,
    UFBX_GEOMETRY_TRANSFORM_HANDLING_HELPER_NODES,
    UFBX_GEOMETRY_TRANSFORM_HANDLING_MODIFY_GEOMETRY,
    UFBX_GEOMETRY_TRANSFORM_HANDLING_MODIFY_GEOMETRY_NO_FALLBACK,
}

public enum ufbx_inherit_mode_handling : int
{
    UFBX_INHERIT_MODE_HANDLING_PRESERVE,
    UFBX_INHERIT_MODE_HANDLING_HELPER_NODES,
    UFBX_INHERIT_MODE_HANDLING_COMPENSATE,
    UFBX_INHERIT_MODE_HANDLING_COMPENSATE_NO_FALLBACK,
    UFBX_INHERIT_MODE_HANDLING_IGNORE,
}

public enum ufbx_pivot_handling : int
{
    UFBX_PIVOT_HANDLING_RETAIN,
    UFBX_PIVOT_HANDLING_ADJUST_TO_PIVOT,
    UFBX_PIVOT_HANDLING_ADJUST_TO_ROTATION_PIVOT,
}

public enum ufbx_time_mode : int
{
    UFBX_TIME_MODE_DEFAULT,
    UFBX_TIME_MODE_120_FPS,
    UFBX_TIME_MODE_100_FPS,
    UFBX_TIME_MODE_60_FPS,
    UFBX_TIME_MODE_50_FPS,
    UFBX_TIME_MODE_48_FPS,
    UFBX_TIME_MODE_30_FPS,
    UFBX_TIME_MODE_30_FPS_DROP,
    UFBX_TIME_MODE_NTSC_DROP_FRAME,
    UFBX_TIME_MODE_NTSC_FULL_FRAME,
    UFBX_TIME_MODE_PAL,
    UFBX_TIME_MODE_24_FPS,
    UFBX_TIME_MODE_1000_FPS,
    UFBX_TIME_MODE_FILM_FULL_FRAME,
    UFBX_TIME_MODE_CUSTOM,
    UFBX_TIME_MODE_96_FPS,
    UFBX_TIME_MODE_72_FPS,
    UFBX_TIME_MODE_59_94_FPS,
}

public enum ufbx_time_protocol : int
{
    UFBX_TIME_PROTOCOL_SMPTE,
    UFBX_TIME_PROTOCOL_FRAME_COUNT,
    UFBX_TIME_PROTOCOL_DEFAULT,
}

public enum ufbx_snap_mode : int
{
    UFBX_SNAP_MODE_NONE,
    UFBX_SNAP_MODE_SNAP,
    UFBX_SNAP_MODE_PLAY,
    UFBX_SNAP_MODE_SNAP_AND_PLAY,
}

public enum ufbx_topo_flags : uint
{
    UFBX_TOPO_NON_MANIFOLD = 0x1,
}

public enum ufbx_open_file_type : int
{
    UFBX_OPEN_FILE_MAIN_MODEL,
    UFBX_OPEN_FILE_GEOMETRY_CACHE,
    UFBX_OPEN_FILE_OBJ_MTL,
}

public enum ufbx_error_type : int
{
    UFBX_ERROR_NONE,
    UFBX_ERROR_UNKNOWN,
    UFBX_ERROR_FILE_NOT_FOUND,
    UFBX_ERROR_EMPTY_FILE,
    UFBX_ERROR_EXTERNAL_FILE_NOT_FOUND,
    UFBX_ERROR_OUT_OF_MEMORY,
    UFBX_ERROR_MEMORY_LIMIT,
    UFBX_ERROR_ALLOCATION_LIMIT,
    UFBX_ERROR_TRUNCATED_FILE,
    UFBX_ERROR_IO,
    UFBX_ERROR_CANCELLED,
    UFBX_ERROR_UNRECOGNIZED_FILE_FORMAT,
    UFBX_ERROR_UNINITIALIZED_OPTIONS,
    UFBX_ERROR_ZERO_VERTEX_SIZE,
    UFBX_ERROR_TRUNCATED_VERTEX_STREAM,
    UFBX_ERROR_INVALID_UTF8,
    UFBX_ERROR_FEATURE_DISABLED,
    UFBX_ERROR_BAD_NURBS,
    UFBX_ERROR_BAD_INDEX,
    UFBX_ERROR_NODE_DEPTH_LIMIT,
    UFBX_ERROR_THREADED_ASCII_PARSE,
    UFBX_ERROR_UNSAFE_OPTIONS,
    UFBX_ERROR_DUPLICATE_OVERRIDE,
    UFBX_ERROR_UNSUPPORTED_VERSION,
}

public enum ufbx_progress_result : int
{
    UFBX_PROGRESS_CONTINUE = 0x100,
    UFBX_PROGRESS_CANCEL = 0x200,
}

public enum ufbx_index_error_handling : int
{
    UFBX_INDEX_ERROR_HANDLING_CLAMP,
    UFBX_INDEX_ERROR_HANDLING_NO_INDEX,
    UFBX_INDEX_ERROR_HANDLING_ABORT_LOADING,
    UFBX_INDEX_ERROR_HANDLING_UNSAFE_IGNORE,
}

public enum ufbx_unicode_error_handling : int
{
    UFBX_UNICODE_ERROR_HANDLING_REPLACEMENT_CHARACTER,
    UFBX_UNICODE_ERROR_HANDLING_UNDERSCORE,
    UFBX_UNICODE_ERROR_HANDLING_QUESTION_MARK,
    UFBX_UNICODE_ERROR_HANDLING_REMOVE,
    UFBX_UNICODE_ERROR_HANDLING_ABORT_LOADING,
    UFBX_UNICODE_ERROR_HANDLING_UNSAFE_IGNORE,
}

public enum ufbx_baked_key_flags : uint
{
    UFBX_BAKED_KEY_STEP_LEFT = 0x1,
    UFBX_BAKED_KEY_STEP_RIGHT = 0x2,
    UFBX_BAKED_KEY_STEP_KEY = 0x4,
    UFBX_BAKED_KEY_KEYFRAME = 0x8,
    UFBX_BAKED_KEY_REDUCED = 0x10,
}

public enum ufbx_evaluate_flags : uint
{
    UFBX_EVALUATE_FLAG_NO_EXTRAPOLATION = 0x1,
}

public enum ufbx_bake_step_handling : int
{
    UFBX_BAKE_STEP_HANDLING_DEFAULT,
    UFBX_BAKE_STEP_HANDLING_CUSTOM_DURATION,
    UFBX_BAKE_STEP_HANDLING_IDENTICAL_TIME,
    UFBX_BAKE_STEP_HANDLING_ADJACENT_DOUBLE,
    UFBX_BAKE_STEP_HANDLING_IGNORE,
}

public enum ufbx_transform_flags : uint
{
    UFBX_TRANSFORM_FLAG_IGNORE_SCALE_HELPER = 0x1,
    UFBX_TRANSFORM_FLAG_IGNORE_COMPONENTWISE_SCALE = 0x2,
    UFBX_TRANSFORM_FLAG_EXPLICIT_INCLUDES = 0x4,
    UFBX_TRANSFORM_FLAG_INCLUDE_TRANSLATION = 0x10,
    UFBX_TRANSFORM_FLAG_INCLUDE_ROTATION = 0x20,
    UFBX_TRANSFORM_FLAG_INCLUDE_SCALE = 0x40,
    UFBX_TRANSFORM_FLAG_NO_EXTRAPOLATION = 0x80,
}

// ---- the structs -------------------------------------------------------------------

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_string
{
    public byte* data;
    public nuint length;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_blob
{
    public void* data;
    public nuint size;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_vec2
{
    public double x;
    public double y;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_vec3
{
    public double x;
    public double y;
    public double z;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_vec4
{
    public double x;
    public double y;
    public double z;
    public double w;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_quat
{
    public double x;
    public double y;
    public double z;
    public double w;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_transform
{
    public ufbx_vec3 translation;
    public ufbx_quat rotation;
    public ufbx_vec3 scale;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_matrix
{
    public double m00;
    public double m10;
    public double m20;
    public double m01;
    public double m11;
    public double m21;
    public double m02;
    public double m12;
    public double m22;
    public double m03;
    public double m13;
    public double m23;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_void_list
{
    public void* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_bool_list
{
    public byte* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_uint32_list
{
    public uint* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_real_list
{
    public double* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_vec2_list
{
    public ufbx_vec2* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_vec3_list
{
    public ufbx_vec3* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_vec4_list
{
    public ufbx_vec4* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_string_list
{
    public ufbx_string* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_int32_list
{
    public int* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_int64_list
{
    public long* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_float_list
{
    public float* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_double_list
{
    public double* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_blob_list
{
    public ufbx_blob* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_dom_value
{
    public ufbx_dom_value_type type;
    public ufbx_string value_str;
    public ufbx_blob value_blob;
    public long value_int;
    public double value_float;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_dom_node_list
{
    public ufbx_dom_node** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_dom_value_list
{
    public ufbx_dom_value* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_dom_node
{
    public ufbx_string name;
    public ufbx_dom_node_list children;
    public ufbx_dom_value_list values;
}

/// The anonymous union inside `ufbx_prop`. C# has no anonymous members, so it is
/// named: in the Beef and in ufbx.h its arms are read straight off the outer
/// struct. Which arm is live is the FILE's business, not this binding's.
[StructLayout(LayoutKind.Explicit)]
public struct ufbx_propValue
{
    [FieldOffset(0)]
    public Inlineufbx_realx4 value_real_arr;

    [FieldOffset(0)]
    public double value_real;

    [FieldOffset(0)]
    public ufbx_vec2 value_vec2;

    [FieldOffset(0)]
    public ufbx_vec3 value_vec3;

    [FieldOffset(0)]
    public ufbx_vec4 value_vec4;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_prop
{
    public ufbx_string name;
    public uint _internal_key;
    public ufbx_prop_type type;
    public ufbx_prop_flags flags;
    public ufbx_string value_str;
    public ufbx_blob value_blob;
    public long value_int;

    /// The anonymous union; see ufbx_propValue.
    public ufbx_propValue value;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_prop_list
{
    public ufbx_prop* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_props
{
    public ufbx_prop_list props;
    public nuint num_animated;
    public ufbx_props* defaults;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_element_list
{
    public ufbx_element** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_unknown_list
{
    public ufbx_unknown** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_node_list
{
    public ufbx_node** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_mesh_list
{
    public ufbx_mesh** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_light_list
{
    public ufbx_light** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_camera_list
{
    public ufbx_camera** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_bone_list
{
    public ufbx_bone** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_empty_list
{
    public ufbx_empty** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_line_curve_list
{
    public ufbx_line_curve** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_nurbs_curve_list
{
    public ufbx_nurbs_curve** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_nurbs_surface_list
{
    public ufbx_nurbs_surface** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_nurbs_trim_surface_list
{
    public ufbx_nurbs_trim_surface** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_nurbs_trim_boundary_list
{
    public ufbx_nurbs_trim_boundary** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_procedural_geometry_list
{
    public ufbx_procedural_geometry** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_stereo_camera_list
{
    public ufbx_stereo_camera** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_camera_switcher_list
{
    public ufbx_camera_switcher** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_marker_list
{
    public ufbx_marker** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_lod_group_list
{
    public ufbx_lod_group** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_skin_deformer_list
{
    public ufbx_skin_deformer** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_skin_cluster_list
{
    public ufbx_skin_cluster** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_blend_deformer_list
{
    public ufbx_blend_deformer** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_blend_channel_list
{
    public ufbx_blend_channel** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_blend_shape_list
{
    public ufbx_blend_shape** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_cache_deformer_list
{
    public ufbx_cache_deformer** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_cache_file_list
{
    public ufbx_cache_file** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_material_list
{
    public ufbx_material** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_texture_list
{
    public ufbx_texture** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_video_list
{
    public ufbx_video** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_shader_list
{
    public ufbx_shader** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_shader_binding_list
{
    public ufbx_shader_binding** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_anim_stack_list
{
    public ufbx_anim_stack** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_anim_layer_list
{
    public ufbx_anim_layer** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_anim_value_list
{
    public ufbx_anim_value** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_anim_curve_list
{
    public ufbx_anim_curve** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_display_layer_list
{
    public ufbx_display_layer** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_selection_set_list
{
    public ufbx_selection_set** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_selection_node_list
{
    public ufbx_selection_node** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_character_list
{
    public ufbx_character** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_constraint_list
{
    public ufbx_constraint** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_audio_layer_list
{
    public ufbx_audio_layer** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_audio_clip_list
{
    public ufbx_audio_clip** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_pose_list
{
    public ufbx_pose** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_metadata_object_list
{
    public ufbx_metadata_object** data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_connection
{
    public ufbx_element* src;
    public ufbx_element* dst;
    public ufbx_string src_prop;
    public ufbx_string dst_prop;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_connection_list
{
    public ufbx_connection* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_element
{
    public ufbx_string name;
    public ufbx_props props;
    public uint element_id;
    public uint typed_id;
    public ufbx_node_list instances;
    public ufbx_element_type type;
    public ufbx_connection_list connections_src;
    public ufbx_connection_list connections_dst;
    public ufbx_dom_node* dom_node;
    public ufbx_scene* scene;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_vertex_attrib
{
    public byte exists;
    public ufbx_void_list values;
    public ufbx_uint32_list indices;
    public nuint value_reals;
    public byte unique_per_vertex;
    public ufbx_real_list values_w;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_vertex_real
{
    public byte exists;
    public ufbx_real_list values;
    public ufbx_uint32_list indices;
    public nuint value_reals;
    public byte unique_per_vertex;
    public ufbx_real_list values_w;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_vertex_vec2
{
    public byte exists;
    public ufbx_vec2_list values;
    public ufbx_uint32_list indices;
    public nuint value_reals;
    public byte unique_per_vertex;
    public ufbx_real_list values_w;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_vertex_vec3
{
    public byte exists;
    public ufbx_vec3_list values;
    public ufbx_uint32_list indices;
    public nuint value_reals;
    public byte unique_per_vertex;
    public ufbx_real_list values_w;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_vertex_vec4
{
    public byte exists;
    public ufbx_vec4_list values;
    public ufbx_uint32_list indices;
    public nuint value_reals;
    public byte unique_per_vertex;
    public ufbx_real_list values_w;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_uv_set
{
    public ufbx_string name;
    public uint index;
    public ufbx_vertex_vec2 vertex_uv;
    public ufbx_vertex_vec3 vertex_tangent;
    public ufbx_vertex_vec3 vertex_bitangent;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_color_set
{
    public ufbx_string name;
    public uint index;
    public ufbx_vertex_vec4 vertex_color;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_uv_set_list
{
    public ufbx_uv_set* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_color_set_list
{
    public ufbx_color_set* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_edge
{
    /// The Beef's one-arm anonymous union, which is layout identical
    /// to the arm itself.
    public Inlineuint32x2 indices;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_edge_list
{
    public ufbx_edge* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_face
{
    public uint index_begin;
    public uint num_indices;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_face_list
{
    public ufbx_face* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_mesh_part
{
    public uint index;
    public nuint num_faces;
    public nuint num_triangles;
    public nuint num_empty_faces;
    public nuint num_point_faces;
    public nuint num_line_faces;
    public ufbx_uint32_list face_indices;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_mesh_part_list
{
    public ufbx_mesh_part* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_face_group
{
    public int id;
    public ufbx_string name;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_face_group_list
{
    public ufbx_face_group* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_subdivision_weight_range
{
    public uint weight_begin;
    public uint num_weights;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_subdivision_weight_range_list
{
    public ufbx_subdivision_weight_range* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_subdivision_weight
{
    public double weight;
    public uint index;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_subdivision_weight_list
{
    public ufbx_subdivision_weight* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_subdivision_result
{
    public nuint result_memory_used;
    public nuint temp_memory_used;
    public nuint result_allocs;
    public nuint temp_allocs;
    public ufbx_subdivision_weight_range_list source_vertex_ranges;
    public ufbx_subdivision_weight_list source_vertex_weights;
    public ufbx_subdivision_weight_range_list skin_cluster_ranges;
    public ufbx_subdivision_weight_list skin_cluster_weights;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_coordinate_axes
{
    public ufbx_coordinate_axis right;
    public ufbx_coordinate_axis up;
    public ufbx_coordinate_axis front;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_line_segment
{
    public uint index_begin;
    public uint num_indices;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_line_segment_list
{
    public ufbx_line_segment* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_nurbs_basis
{
    public uint order;
    public ufbx_nurbs_topology topology;
    public ufbx_real_list knot_vector;
    public double t_min;
    public double t_max;
    public ufbx_real_list spans;
    public byte is_2d;
    public nuint num_wrap_control_points;
    public byte valid;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_lod_level
{
    public double distance;
    public ufbx_lod_display display;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_lod_level_list
{
    public ufbx_lod_level* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_skin_vertex
{
    public uint weight_begin;
    public uint num_weights;
    public double dq_weight;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_skin_vertex_list
{
    public ufbx_skin_vertex* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_skin_weight
{
    public uint cluster_index;
    public double weight;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_skin_weight_list
{
    public ufbx_skin_weight* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_blend_keyframe
{
    public ufbx_blend_shape* shape;
    public double target_weight;
    public double effective_weight;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_blend_keyframe_list
{
    public ufbx_blend_keyframe* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_cache_frame
{
    public ufbx_string channel;
    public double time;
    public ufbx_string filename;
    public ufbx_cache_file_format file_format;
    public ufbx_mirror_axis mirror_axis;
    public double scale_factor;
    public ufbx_cache_data_format data_format;
    public ufbx_cache_data_encoding data_encoding;
    public ulong data_offset;
    public uint data_count;
    public uint data_element_bytes;
    public ulong data_total_bytes;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_cache_frame_list
{
    public ufbx_cache_frame* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_cache_channel
{
    public ufbx_string name;
    public ufbx_cache_interpretation interpretation;
    public ufbx_string interpretation_name;
    public ufbx_cache_frame_list frames;
    public ufbx_mirror_axis mirror_axis;
    public double scale_factor;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_cache_channel_list
{
    public ufbx_cache_channel* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_geometry_cache
{
    public ufbx_string root_filename;
    public ufbx_cache_channel_list channels;
    public ufbx_cache_frame_list frames;
    public ufbx_string_list extra_info;
}

/// The anonymous union inside `ufbx_material_map`. C# has no anonymous members, so it is
/// named: in the Beef and in ufbx.h its arms are read straight off the outer
/// struct. Which arm is live is the FILE's business, not this binding's.
[StructLayout(LayoutKind.Explicit)]
public struct ufbx_material_mapValue
{
    [FieldOffset(0)]
    public double value_real;

    [FieldOffset(0)]
    public ufbx_vec2 value_vec2;

    [FieldOffset(0)]
    public ufbx_vec3 value_vec3;

    [FieldOffset(0)]
    public ufbx_vec4 value_vec4;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_material_map
{
    /// The anonymous union; see ufbx_material_mapValue.
    public ufbx_material_mapValue value;
    public long value_int;
    public ufbx_texture* texture;
    public byte has_value;
    public byte texture_enabled;
    public byte feature_disabled;
    public byte value_components;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_material_feature_info
{
    public byte enabled;
    public byte is_explicit;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_material_texture
{
    public ufbx_string material_prop;
    public ufbx_string shader_prop;
    public ufbx_texture* texture;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_material_texture_list
{
    public ufbx_material_texture* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_material_fbx_maps
{
    public ufbx_material_map diffuse_factor;
    public ufbx_material_map diffuse_color;
    public ufbx_material_map specular_factor;
    public ufbx_material_map specular_color;
    public ufbx_material_map specular_exponent;
    public ufbx_material_map reflection_factor;
    public ufbx_material_map reflection_color;
    public ufbx_material_map transparency_factor;
    public ufbx_material_map transparency_color;
    public ufbx_material_map emission_factor;
    public ufbx_material_map emission_color;
    public ufbx_material_map ambient_factor;
    public ufbx_material_map ambient_color;
    public ufbx_material_map normal_map;
    public ufbx_material_map bump;
    public ufbx_material_map bump_factor;
    public ufbx_material_map displacement_factor;
    public ufbx_material_map displacement;
    public ufbx_material_map vector_displacement_factor;
    public ufbx_material_map vector_displacement;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_material_pbr_maps
{
    public ufbx_material_map base_factor;
    public ufbx_material_map base_color;
    public ufbx_material_map roughness;
    public ufbx_material_map metalness;
    public ufbx_material_map diffuse_roughness;
    public ufbx_material_map specular_factor;
    public ufbx_material_map specular_color;
    public ufbx_material_map specular_ior;
    public ufbx_material_map specular_anisotropy;
    public ufbx_material_map specular_rotation;
    public ufbx_material_map transmission_factor;
    public ufbx_material_map transmission_color;
    public ufbx_material_map transmission_depth;
    public ufbx_material_map transmission_scatter;
    public ufbx_material_map transmission_scatter_anisotropy;
    public ufbx_material_map transmission_dispersion;
    public ufbx_material_map transmission_roughness;
    public ufbx_material_map transmission_extra_roughness;
    public ufbx_material_map transmission_priority;
    public ufbx_material_map transmission_enable_in_aov;
    public ufbx_material_map subsurface_factor;
    public ufbx_material_map subsurface_color;
    public ufbx_material_map subsurface_radius;
    public ufbx_material_map subsurface_scale;
    public ufbx_material_map subsurface_anisotropy;
    public ufbx_material_map subsurface_tint_color;
    public ufbx_material_map subsurface_type;
    public ufbx_material_map sheen_factor;
    public ufbx_material_map sheen_color;
    public ufbx_material_map sheen_roughness;
    public ufbx_material_map coat_factor;
    public ufbx_material_map coat_color;
    public ufbx_material_map coat_roughness;
    public ufbx_material_map coat_ior;
    public ufbx_material_map coat_anisotropy;
    public ufbx_material_map coat_rotation;
    public ufbx_material_map coat_normal;
    public ufbx_material_map coat_affect_base_color;
    public ufbx_material_map coat_affect_base_roughness;
    public ufbx_material_map thin_film_factor;
    public ufbx_material_map thin_film_thickness;
    public ufbx_material_map thin_film_ior;
    public ufbx_material_map emission_factor;
    public ufbx_material_map emission_color;
    public ufbx_material_map opacity;
    public ufbx_material_map indirect_diffuse;
    public ufbx_material_map indirect_specular;
    public ufbx_material_map normal_map;
    public ufbx_material_map tangent_map;
    public ufbx_material_map displacement_map;
    public ufbx_material_map matte_factor;
    public ufbx_material_map matte_color;
    public ufbx_material_map ambient_occlusion;
    public ufbx_material_map glossiness;
    public ufbx_material_map coat_glossiness;
    public ufbx_material_map transmission_glossiness;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_material_features
{
    public ufbx_material_feature_info pbr;
    public ufbx_material_feature_info metalness;
    public ufbx_material_feature_info diffuse;
    public ufbx_material_feature_info specular;
    public ufbx_material_feature_info emission;
    public ufbx_material_feature_info transmission;
    public ufbx_material_feature_info coat;
    public ufbx_material_feature_info sheen;
    public ufbx_material_feature_info opacity;
    public ufbx_material_feature_info ambient_occlusion;
    public ufbx_material_feature_info matte;
    public ufbx_material_feature_info unlit;
    public ufbx_material_feature_info ior;
    public ufbx_material_feature_info diffuse_roughness;
    public ufbx_material_feature_info transmission_roughness;
    public ufbx_material_feature_info thin_walled;
    public ufbx_material_feature_info caustics;
    public ufbx_material_feature_info exit_to_background;
    public ufbx_material_feature_info internal_reflections;
    public ufbx_material_feature_info double_sided;
    public ufbx_material_feature_info roughness_as_glossiness;
    public ufbx_material_feature_info coat_roughness_as_glossiness;
    public ufbx_material_feature_info transmission_roughness_as_glossiness;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_texture_layer
{
    public ufbx_texture* texture;
    public ufbx_blend_mode blend_mode;
    public double alpha;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_texture_layer_list
{
    public ufbx_texture_layer* data;
    public nuint count;
}

/// The anonymous union inside `ufbx_shader_texture_input`. C# has no anonymous members, so it is
/// named: in the Beef and in ufbx.h its arms are read straight off the outer
/// struct. Which arm is live is the FILE's business, not this binding's.
[StructLayout(LayoutKind.Explicit)]
public struct ufbx_shader_texture_inputValue
{
    [FieldOffset(0)]
    public double value_real;

    [FieldOffset(0)]
    public ufbx_vec2 value_vec2;

    [FieldOffset(0)]
    public ufbx_vec3 value_vec3;

    [FieldOffset(0)]
    public ufbx_vec4 value_vec4;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_shader_texture_input
{
    public ufbx_string name;

    /// The anonymous union; see ufbx_shader_texture_inputValue.
    public ufbx_shader_texture_inputValue value;
    public long value_int;
    public ufbx_string value_str;
    public ufbx_blob value_blob;
    public ufbx_texture* texture;
    public long texture_output_index;
    public byte texture_enabled;
    public ufbx_prop* prop;
    public ufbx_prop* texture_prop;
    public ufbx_prop* texture_enabled_prop;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_shader_texture_input_list
{
    public ufbx_shader_texture_input* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_shader_texture
{
    public ufbx_shader_texture_type type;
    public ufbx_string shader_name;
    public ulong shader_type_id;
    public ufbx_shader_texture_input_list inputs;
    public ufbx_string shader_source;
    public ufbx_blob raw_shader_source;
    public ufbx_texture* main_texture;
    public long main_texture_output_index;
    public ufbx_string prop_prefix;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_texture_file
{
    public uint index;
    public ufbx_string filename;
    public ufbx_string absolute_filename;
    public ufbx_string relative_filename;
    public ufbx_blob raw_filename;
    public ufbx_blob raw_absolute_filename;
    public ufbx_blob raw_relative_filename;
    public ufbx_blob content;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_texture_file_list
{
    public ufbx_texture_file* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_shader_prop_binding
{
    public ufbx_string shader_prop;
    public ufbx_string material_prop;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_shader_prop_binding_list
{
    public ufbx_shader_prop_binding* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_tangent
{
    public float dx;
    public float dy;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_keyframe
{
    public double time;
    public double value;
    public ufbx_interpolation interpolation;
    public ufbx_tangent left;
    public ufbx_tangent right;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_keyframe_list
{
    public ufbx_keyframe* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_extrapolation
{
    public ufbx_extrapolation_mode mode;
    public int repeat_count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_prop_override
{
    public uint element_id;
    public uint _internal_key;
    public ufbx_string prop_name;
    public ufbx_vec4 value;
    public ufbx_string value_str;
    public long value_int;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_prop_override_list
{
    public ufbx_prop_override* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_transform_override
{
    public uint node_id;
    public ufbx_transform transform;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_transform_override_list
{
    public ufbx_transform_override* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_anim
{
    public double time_begin;
    public double time_end;
    public ufbx_anim_layer_list layers;
    public ufbx_real_list override_layer_weights;
    public ufbx_prop_override_list prop_overrides;
    public ufbx_transform_override_list transform_overrides;
    public byte ignore_connections;
    public byte custom;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_anim_prop
{
    public ufbx_element* element;
    public uint _internal_key;
    public ufbx_string prop_name;
    public ufbx_anim_value* anim_value;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_anim_prop_list
{
    public ufbx_anim_prop* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_constraint_target
{
    public ufbx_node* node;
    public double weight;
    public ufbx_transform transform;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_constraint_target_list
{
    public ufbx_constraint_target* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_bone_pose
{
    public ufbx_node* bone_node;
    public ufbx_matrix bone_to_world;
    public ufbx_matrix bone_to_parent;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_bone_pose_list
{
    public ufbx_bone_pose* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_unknown
{
    public ufbx_element element;
    public ufbx_string type;
    public ufbx_string super_type;
    public ufbx_string sub_type;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_node
{
    public ufbx_element element;
    public ufbx_node* parent;
    public ufbx_node_list children;
    public ufbx_mesh* mesh;
    public ufbx_light* light;
    public ufbx_camera* camera;
    public ufbx_bone* bone;
    public ufbx_element* attrib;
    public ufbx_node* geometry_transform_helper;
    public ufbx_node* scale_helper;
    public ufbx_element_type attrib_type;
    public ufbx_element_list all_attribs;
    public ufbx_inherit_mode inherit_mode;
    public ufbx_inherit_mode original_inherit_mode;
    public ufbx_transform local_transform;
    public ufbx_transform geometry_transform;
    public ufbx_vec3 inherit_scale;
    public ufbx_node* inherit_scale_node;
    public ufbx_rotation_order rotation_order;
    public ufbx_vec3 euler_rotation;
    public ufbx_matrix node_to_parent;
    public ufbx_matrix node_to_world;
    public ufbx_matrix geometry_to_node;
    public ufbx_matrix geometry_to_world;
    public ufbx_matrix unscaled_node_to_world;
    public ufbx_vec3 adjust_pre_translation;
    public ufbx_quat adjust_pre_rotation;
    public double adjust_pre_scale;
    public ufbx_quat adjust_post_rotation;
    public double adjust_post_scale;
    public double adjust_translation_scale;
    public ufbx_mirror_axis adjust_mirror_axis;
    public ufbx_material_list materials;
    public ufbx_pose* bind_pose;
    public byte visible;
    public byte is_root;
    public byte has_geometry_transform;
    public byte has_adjust_transform;
    public byte has_root_adjust_transform;
    public byte is_geometry_transform_helper;
    public byte is_scale_helper;
    public byte is_scale_compensate_parent;
    public uint node_depth;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_mesh
{
    public ufbx_element element;
    public nuint num_vertices;
    public nuint num_indices;
    public nuint num_faces;
    public nuint num_triangles;
    public nuint num_edges;
    public nuint max_face_triangles;
    public nuint num_empty_faces;
    public nuint num_point_faces;
    public nuint num_line_faces;
    public ufbx_face_list faces;
    public ufbx_bool_list face_smoothing;
    public ufbx_uint32_list face_material;
    public ufbx_uint32_list face_group;
    public ufbx_bool_list face_hole;
    public ufbx_edge_list edges;
    public ufbx_bool_list edge_smoothing;
    public ufbx_real_list edge_crease;
    public ufbx_bool_list edge_visibility;
    public ufbx_uint32_list vertex_indices;
    public ufbx_vec3_list vertices;
    public ufbx_uint32_list vertex_first_index;
    public ufbx_vertex_vec3 vertex_position;
    public ufbx_vertex_vec3 vertex_normal;
    public ufbx_vertex_vec2 vertex_uv;
    public ufbx_vertex_vec3 vertex_tangent;
    public ufbx_vertex_vec3 vertex_bitangent;
    public ufbx_vertex_vec4 vertex_color;
    public ufbx_vertex_real vertex_crease;
    public ufbx_uv_set_list uv_sets;
    public ufbx_color_set_list color_sets;
    public ufbx_material_list materials;
    public ufbx_face_group_list face_groups;
    public ufbx_mesh_part_list material_parts;
    public ufbx_mesh_part_list face_group_parts;
    public ufbx_uint32_list material_part_usage_order;
    public byte skinned_is_local;
    public ufbx_vertex_vec3 skinned_position;
    public ufbx_vertex_vec3 skinned_normal;
    public ufbx_skin_deformer_list skin_deformers;
    public ufbx_blend_deformer_list blend_deformers;
    public ufbx_cache_deformer_list cache_deformers;
    public ufbx_element_list all_deformers;
    public uint subdivision_preview_levels;
    public uint subdivision_render_levels;
    public ufbx_subdivision_display_mode subdivision_display_mode;
    public ufbx_subdivision_boundary subdivision_boundary;
    public ufbx_subdivision_boundary subdivision_uv_boundary;
    public byte reversed_winding;
    public byte generated_normals;
    public byte subdivision_evaluated;
    public ufbx_subdivision_result* subdivision_result;
    public byte from_tessellated_nurbs;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_light
{
    public ufbx_element element;
    public ufbx_vec3 color;
    public double intensity;
    public ufbx_vec3 local_direction;
    public ufbx_light_type type;
    public ufbx_light_decay decay;
    public ufbx_light_area_shape area_shape;
    public double inner_angle;
    public double outer_angle;
    public byte cast_light;
    public byte cast_shadows;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_camera
{
    public ufbx_element element;
    public ufbx_projection_mode projection_mode;
    public byte resolution_is_pixels;
    public ufbx_vec2 resolution;
    public ufbx_vec2 field_of_view_deg;
    public ufbx_vec2 field_of_view_tan;
    public double orthographic_extent;
    public ufbx_vec2 orthographic_size;
    public ufbx_vec2 projection_plane;
    public double aspect_ratio;
    public double near_plane;
    public double far_plane;
    public ufbx_coordinate_axes projection_axes;
    public ufbx_aspect_mode aspect_mode;
    public ufbx_aperture_mode aperture_mode;
    public ufbx_gate_fit gate_fit;
    public ufbx_aperture_format aperture_format;
    public double focal_length_mm;
    public ufbx_vec2 film_size_inch;
    public ufbx_vec2 aperture_size_inch;
    public double squeeze_ratio;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_bone
{
    public ufbx_element element;
    public double radius;
    public double relative_length;
    public byte is_root;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_empty
{
    public ufbx_element element;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_line_curve
{
    public ufbx_element element;
    public ufbx_vec3 color;
    public ufbx_vec3_list control_points;
    public ufbx_uint32_list point_indices;
    public ufbx_line_segment_list segments;
    public byte from_tessellated_nurbs;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_nurbs_curve
{
    public ufbx_element element;
    public ufbx_nurbs_basis basis;
    public ufbx_vec4_list control_points;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_nurbs_surface
{
    public ufbx_element element;
    public ufbx_nurbs_basis basis_u;
    public ufbx_nurbs_basis basis_v;
    public nuint num_control_points_u;
    public nuint num_control_points_v;
    public ufbx_vec4_list control_points;
    public uint span_subdivision_u;
    public uint span_subdivision_v;
    public byte flip_normals;
    public ufbx_material* material;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_nurbs_trim_surface
{
    public ufbx_element element;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_nurbs_trim_boundary
{
    public ufbx_element element;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_procedural_geometry
{
    public ufbx_element element;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_stereo_camera
{
    public ufbx_element element;
    public ufbx_camera* left;
    public ufbx_camera* right;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_camera_switcher
{
    public ufbx_element element;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_marker
{
    public ufbx_element element;
    public ufbx_marker_type type;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_lod_group
{
    public ufbx_element element;
    public byte relative_distances;
    public ufbx_lod_level_list lod_levels;
    public byte ignore_parent_transform;
    public byte use_distance_limit;
    public double distance_limit_min;
    public double distance_limit_max;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_skin_deformer
{
    public ufbx_element element;
    public ufbx_skinning_method skinning_method;
    public ufbx_skin_cluster_list clusters;
    public ufbx_skin_vertex_list vertices;
    public ufbx_skin_weight_list weights;
    public nuint max_weights_per_vertex;
    public nuint num_dq_weights;
    public ufbx_uint32_list dq_vertices;
    public ufbx_real_list dq_weights;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_skin_cluster
{
    public ufbx_element element;
    public ufbx_node* bone_node;
    public ufbx_matrix geometry_to_bone;
    public ufbx_matrix mesh_node_to_bone;
    public ufbx_matrix bind_to_world;
    public ufbx_matrix geometry_to_world;
    public ufbx_transform geometry_to_world_transform;
    public nuint num_weights;
    public ufbx_uint32_list vertices;
    public ufbx_real_list weights;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_blend_deformer
{
    public ufbx_element element;
    public ufbx_blend_channel_list channels;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_blend_channel
{
    public ufbx_element element;
    public double weight;
    public ufbx_blend_keyframe_list keyframes;
    public ufbx_blend_shape* target_shape;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_blend_shape
{
    public ufbx_element element;
    public nuint num_offsets;
    public ufbx_uint32_list offset_vertices;
    public ufbx_vec3_list position_offsets;
    public ufbx_vec3_list normal_offsets;
    public ufbx_real_list offset_weights;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_cache_deformer
{
    public ufbx_element element;
    public ufbx_string channel;
    public ufbx_cache_file* file;
    public ufbx_geometry_cache* external_cache;
    public ufbx_cache_channel* external_channel;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_cache_file
{
    public ufbx_element element;
    public ufbx_string filename;
    public ufbx_string absolute_filename;
    public ufbx_string relative_filename;
    public ufbx_blob raw_filename;
    public ufbx_blob raw_absolute_filename;
    public ufbx_blob raw_relative_filename;
    public ufbx_cache_file_format format;
    public ufbx_geometry_cache* external_cache;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_material
{
    public ufbx_element element;
    public ufbx_material_fbx_maps fbx;
    public ufbx_material_pbr_maps pbr;
    public ufbx_material_features features;
    public ufbx_shader_type shader_type;
    public ufbx_shader* shader;
    public ufbx_string shading_model_name;
    public ufbx_string shader_prop_prefix;
    public ufbx_material_texture_list textures;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_texture
{
    public ufbx_element element;
    public ufbx_texture_type type;
    public ufbx_string filename;
    public ufbx_string absolute_filename;
    public ufbx_string relative_filename;
    public ufbx_blob raw_filename;
    public ufbx_blob raw_absolute_filename;
    public ufbx_blob raw_relative_filename;
    public ufbx_blob content;
    public ufbx_video* video;
    public uint file_index;
    public byte has_file;
    public ufbx_texture_layer_list layers;
    public ufbx_shader_texture* shader;
    public ufbx_texture_list file_textures;
    public ufbx_string uv_set;
    public ufbx_wrap_mode wrap_u;
    public ufbx_wrap_mode wrap_v;
    public byte has_uv_transform;
    public ufbx_transform uv_transform;
    public ufbx_matrix texture_to_uv;
    public ufbx_matrix uv_to_texture;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_video
{
    public ufbx_element element;
    public ufbx_string filename;
    public ufbx_string absolute_filename;
    public ufbx_string relative_filename;
    public ufbx_blob raw_filename;
    public ufbx_blob raw_absolute_filename;
    public ufbx_blob raw_relative_filename;
    public ufbx_blob content;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_shader
{
    public ufbx_element element;
    public ufbx_shader_type type;
    public ufbx_shader_binding_list bindings;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_shader_binding
{
    public ufbx_element element;
    public ufbx_shader_prop_binding_list prop_bindings;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_anim_stack
{
    public ufbx_element element;
    public double time_begin;
    public double time_end;
    public ufbx_anim_layer_list layers;
    public ufbx_anim* anim;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_anim_layer
{
    public ufbx_element element;
    public double weight;
    public byte weight_is_animated;
    public byte blended;
    public byte additive;
    public byte compose_rotation;
    public byte compose_scale;
    public ufbx_anim_value_list anim_values;
    public ufbx_anim_prop_list anim_props;
    public ufbx_anim* anim;
    public uint _min_element_id;
    public uint _max_element_id;
    public Inlineuint32x4 _element_id_bitmask;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_anim_value
{
    public ufbx_element element;
    public ufbx_vec3 default_value;
    public Inlineufbx_anim_curvePtrx3 curves;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_anim_curve
{
    public ufbx_element element;
    public ufbx_keyframe_list keyframes;
    public ufbx_extrapolation pre_extrapolation;
    public ufbx_extrapolation post_extrapolation;
    public double min_value;
    public double max_value;
    public double min_time;
    public double max_time;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_display_layer
{
    public ufbx_element element;
    public ufbx_node_list nodes;
    public byte visible;
    public byte frozen;
    public ufbx_vec3 ui_color;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_selection_set
{
    public ufbx_element element;
    public ufbx_selection_node_list nodes;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_selection_node
{
    public ufbx_element element;
    public ufbx_node* target_node;
    public ufbx_mesh* target_mesh;
    public byte include_node;
    public ufbx_uint32_list vertices;
    public ufbx_uint32_list edges;
    public ufbx_uint32_list faces;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_character
{
    public ufbx_element element;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_constraint
{
    public ufbx_element element;
    public ufbx_constraint_type type;
    public ufbx_string type_name;
    public ufbx_node* node;
    public ufbx_constraint_target_list targets;
    public double weight;
    public byte active;
    public Inlineboolx3 constrain_translation;
    public Inlineboolx3 constrain_rotation;
    public Inlineboolx3 constrain_scale;
    public ufbx_transform transform_offset;
    public ufbx_vec3 aim_vector;
    public ufbx_constraint_aim_up_type aim_up_type;
    public ufbx_node* aim_up_node;
    public ufbx_vec3 aim_up_vector;
    public ufbx_node* ik_effector;
    public ufbx_node* ik_end_node;
    public ufbx_vec3 ik_pole_vector;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_audio_layer
{
    public ufbx_element element;
    public ufbx_audio_clip_list clips;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_audio_clip
{
    public ufbx_element element;
    public ufbx_string filename;
    public ufbx_string absolute_filename;
    public ufbx_string relative_filename;
    public ufbx_blob raw_filename;
    public ufbx_blob raw_absolute_filename;
    public ufbx_blob raw_relative_filename;
    public ufbx_blob content;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_pose
{
    public ufbx_element element;
    public byte is_bind_pose;
    public ufbx_bone_pose_list bone_poses;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_metadata_object
{
    public ufbx_element element;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_name_element
{
    public ufbx_string name;
    public ufbx_element_type type;
    public uint _internal_key;
    public ufbx_element* element;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_name_element_list
{
    public ufbx_name_element* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_application
{
    public ufbx_string vendor;
    public ufbx_string name;
    public ufbx_string version;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_warning
{
    public ufbx_warning_type type;
    public ufbx_string description;
    public uint element_id;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_warning_list
{
    public ufbx_warning* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_thumbnail
{
    public ufbx_props props;
    public uint width;
    public uint height;
    public ufbx_thumbnail_format format;
    public ufbx_blob data;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_metadata
{
    public ufbx_warning_list warnings;
    public byte ascii;
    public uint version;
    public ufbx_file_format file_format;
    public byte may_contain_no_index;
    public byte may_contain_missing_vertex_position;
    public byte may_contain_broken_elements;
    public byte is_unsafe;
    public Inlineboolx15 has_warning;
    public ufbx_string creator;
    public byte big_endian;
    public ufbx_string filename;
    public ufbx_string relative_root;
    public ufbx_blob raw_filename;
    public ufbx_blob raw_relative_root;
    public ufbx_exporter exporter;
    public uint exporter_version;
    public ufbx_props scene_props;
    public ufbx_application original_application;
    public ufbx_application latest_application;
    public ufbx_thumbnail thumbnail;
    public byte geometry_ignored;
    public byte animation_ignored;
    public byte embedded_ignored;
    public nuint max_face_triangles;
    public nuint result_memory_used;
    public nuint temp_memory_used;
    public nuint result_allocs;
    public nuint temp_allocs;
    public nuint element_buffer_size;
    public nuint num_shader_textures;
    public double bone_prop_size_unit;
    public byte bone_prop_limb_length_relative;
    public double ortho_size_unit;
    public long ktime_second;
    public ufbx_string original_file_path;
    public ufbx_blob raw_original_file_path;
    public ufbx_space_conversion space_conversion;
    public ufbx_geometry_transform_handling geometry_transform_handling;
    public ufbx_inherit_mode_handling inherit_mode_handling;
    public ufbx_pivot_handling pivot_handling;
    public ufbx_mirror_axis handedness_conversion_axis;
    public ufbx_quat root_rotation;
    public double root_scale;
    public ufbx_mirror_axis mirror_axis;
    public double geometry_scale;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_scene_settings
{
    public ufbx_props props;
    public ufbx_coordinate_axes axes;
    public double unit_meters;
    public double frames_per_second;
    public ufbx_vec3 ambient_color;
    public ufbx_string default_camera;
    public ufbx_time_mode time_mode;
    public ufbx_time_protocol time_protocol;
    public ufbx_snap_mode snap_mode;
    public ufbx_coordinate_axis original_axis_up;
    public double original_unit_meters;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_scene
{
    public ufbx_metadata metadata;
    public ufbx_scene_settings settings;
    public ufbx_node* root_node;
    public ufbx_anim* anim;
    public ufbx_unknown_list unknowns;
    public ufbx_node_list nodes;
    public ufbx_mesh_list meshes;
    public ufbx_light_list lights;
    public ufbx_camera_list cameras;
    public ufbx_bone_list bones;
    public ufbx_empty_list empties;
    public ufbx_line_curve_list line_curves;
    public ufbx_nurbs_curve_list nurbs_curves;
    public ufbx_nurbs_surface_list nurbs_surfaces;
    public ufbx_nurbs_trim_surface_list nurbs_trim_surfaces;
    public ufbx_nurbs_trim_boundary_list nurbs_trim_boundaries;
    public ufbx_procedural_geometry_list procedural_geometries;
    public ufbx_stereo_camera_list stereo_cameras;
    public ufbx_camera_switcher_list camera_switchers;
    public ufbx_marker_list markers;
    public ufbx_lod_group_list lod_groups;
    public ufbx_skin_deformer_list skin_deformers;
    public ufbx_skin_cluster_list skin_clusters;
    public ufbx_blend_deformer_list blend_deformers;
    public ufbx_blend_channel_list blend_channels;
    public ufbx_blend_shape_list blend_shapes;
    public ufbx_cache_deformer_list cache_deformers;
    public ufbx_cache_file_list cache_files;
    public ufbx_material_list materials;
    public ufbx_texture_list textures;
    public ufbx_video_list videos;
    public ufbx_shader_list shaders;
    public ufbx_shader_binding_list shader_bindings;
    public ufbx_anim_stack_list anim_stacks;
    public ufbx_anim_layer_list anim_layers;
    public ufbx_anim_value_list anim_values;
    public ufbx_anim_curve_list anim_curves;
    public ufbx_display_layer_list display_layers;
    public ufbx_selection_set_list selection_sets;
    public ufbx_selection_node_list selection_nodes;
    public ufbx_character_list characters;
    public ufbx_constraint_list constraints;
    public ufbx_audio_layer_list audio_layers;
    public ufbx_audio_clip_list audio_clips;
    public ufbx_pose_list poses;
    public ufbx_metadata_object_list metadata_objects;
    public ufbx_texture_file_list texture_files;
    public ufbx_element_list elements;
    public ufbx_connection_list connections_src;
    public ufbx_connection_list connections_dst;
    public ufbx_name_element_list elements_by_name;
    public ufbx_dom_node* dom_root;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_curve_point
{
    public byte valid;
    public ufbx_vec3 position;
    public ufbx_vec3 derivative;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_surface_point
{
    public byte valid;
    public ufbx_vec3 position;
    public ufbx_vec3 derivative_u;
    public ufbx_vec3 derivative_v;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_topo_edge
{
    public uint index;
    public uint next;
    public uint prev;
    public uint twin;
    public uint face;
    public uint edge;
    public ufbx_topo_flags flags;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_vertex_stream
{
    public void* data;
    public nuint vertex_count;
    public nuint vertex_size;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_allocator
{
    public delegate* unmanaged[Cdecl]<void*, nuint, void*> alloc_fn;
    public delegate* unmanaged[Cdecl]<void*, void*, nuint, nuint, void*> realloc_fn;
    public delegate* unmanaged[Cdecl]<void*, void*, nuint, void> free_fn;
    public delegate* unmanaged[Cdecl]<void*, void> free_allocator_fn;
    public void* user;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_allocator_opts
{
    public ufbx_allocator allocator;
    public nuint memory_limit;
    public nuint allocation_limit;
    public nuint huge_threshold;
    public nuint max_chunk_size;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_stream
{
    public delegate* unmanaged[Cdecl]<void*, void*, nuint, nuint> read_fn;
    public delegate* unmanaged[Cdecl]<void*, nuint, byte> skip_fn;
    public delegate* unmanaged[Cdecl]<void*, ulong> size_fn;
    public delegate* unmanaged[Cdecl]<void*, void> close_fn;
    public void* user;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_open_file_info
{
    public nuint context;
    public ufbx_open_file_type type;
    public ufbx_blob original_filename;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_open_file_cb
{
    public delegate* unmanaged[Cdecl]<void*, ufbx_stream*, byte*, nuint, ufbx_open_file_info*, byte> fn;
    public void* user;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_open_file_opts
{
    public uint _begin_zero;
    public ufbx_allocator_opts allocator;
    public byte filename_null_terminated;
    public uint _end_zero;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_close_memory_cb
{
    public delegate* unmanaged[Cdecl]<void*, void*, nuint, void> fn;
    public void* user;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_open_memory_opts
{
    public uint _begin_zero;
    public ufbx_allocator_opts allocator;
    public byte no_copy;
    public ufbx_close_memory_cb close_cb;
    public uint _end_zero;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_error_frame
{
    public uint source_line;
    public ufbx_string function;
    public ufbx_string description;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_error
{
    public ufbx_error_type type;
    public ufbx_string description;
    public uint stack_size;
    public Inlineufbx_error_framex8 stack;
    public nuint info_length;
    public Inlinechar8x256 info;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_progress
{
    public ulong bytes_read;
    public ulong bytes_total;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_progress_cb
{
    public delegate* unmanaged[Cdecl]<void*, ufbx_progress*, ufbx_progress_result> fn;
    public void* user;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_inflate_input
{
    public nuint total_size;
    public void* data;
    public nuint data_size;
    public void* buffer;
    public nuint buffer_size;
    public delegate* unmanaged[Cdecl]<void*, void*, nuint, nuint> read_fn;
    public void* read_user;
    public ufbx_progress_cb progress_cb;
    public ulong progress_interval_hint;
    public ulong progress_size_before;
    public ulong progress_size_after;
    public byte no_header;
    public byte no_checksum;
    public nuint internal_fast_bits;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_inflate_retain
{
    public byte initialized;
    public Inlineuint64x1024 data;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_baked_vec3
{
    public double time;
    public ufbx_vec3 value;
    public ufbx_baked_key_flags flags;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_baked_vec3_list
{
    public ufbx_baked_vec3* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_baked_quat
{
    public double time;
    public ufbx_quat value;
    public ufbx_baked_key_flags flags;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_baked_quat_list
{
    public ufbx_baked_quat* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_baked_node
{
    public uint typed_id;
    public uint element_id;
    public byte constant_translation;
    public byte constant_rotation;
    public byte constant_scale;
    public ufbx_baked_vec3_list translation_keys;
    public ufbx_baked_quat_list rotation_keys;
    public ufbx_baked_vec3_list scale_keys;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_baked_node_list
{
    public ufbx_baked_node* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_baked_prop
{
    public ufbx_string name;
    public byte constant_value;
    public ufbx_baked_vec3_list keys;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_baked_prop_list
{
    public ufbx_baked_prop* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_baked_element
{
    public uint element_id;
    public ufbx_baked_prop_list props;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_baked_element_list
{
    public ufbx_baked_element* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_baked_anim_metadata
{
    public nuint result_memory_used;
    public nuint temp_memory_used;
    public nuint result_allocs;
    public nuint temp_allocs;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_baked_anim
{
    public ufbx_baked_node_list nodes;
    public ufbx_baked_element_list elements;
    public double playback_time_begin;
    public double playback_time_end;
    public double playback_duration;
    public double key_time_min;
    public double key_time_max;
    public ufbx_baked_anim_metadata metadata;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_thread_pool_info
{
    public uint max_concurrent_tasks;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_thread_pool
{
    public delegate* unmanaged[Cdecl]<void*, nuint, ufbx_thread_pool_info*, byte> init_fn;
    public delegate* unmanaged[Cdecl]<void*, nuint, uint, uint, uint, void> run_fn;
    public delegate* unmanaged[Cdecl]<void*, nuint, uint, uint, void> wait_fn;
    public delegate* unmanaged[Cdecl]<void*, nuint, void> free_fn;
    public void* user;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_thread_opts
{
    public ufbx_thread_pool pool;
    public nuint num_tasks;
    public nuint memory_limit;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_load_opts
{
    public uint _begin_zero;
    public ufbx_allocator_opts temp_allocator;
    public ufbx_allocator_opts result_allocator;
    public ufbx_thread_opts thread_opts;
    public byte ignore_geometry;
    public byte ignore_animation;
    public byte ignore_embedded;
    public byte ignore_all_content;
    public byte evaluate_skinning;
    public byte evaluate_caches;
    public byte load_external_files;
    public byte ignore_missing_external_files;
    public byte skip_skin_vertices;
    public byte skip_mesh_parts;
    public byte clean_skin_weights;
    public byte use_blender_pbr_material;
    public byte disable_quirks;
    public byte strict;
    public byte force_single_thread_ascii_parsing;
    public byte allow_unsafe;
    public ufbx_index_error_handling index_error_handling;
    public byte connect_broken_elements;
    public byte allow_nodes_out_of_root;
    public byte allow_missing_vertex_position;
    public byte allow_empty_faces;
    public byte generate_missing_normals;
    public byte open_main_file_with_default;
    public byte path_separator;
    public uint node_depth_limit;
    public ulong file_size_estimate;
    public nuint read_buffer_size;
    public ufbx_string filename;
    public ufbx_blob raw_filename;
    public ufbx_progress_cb progress_cb;
    public ulong progress_interval_hint;
    public ufbx_open_file_cb open_file_cb;
    public ufbx_geometry_transform_handling geometry_transform_handling;
    public ufbx_inherit_mode_handling inherit_mode_handling;
    public ufbx_space_conversion space_conversion;
    public ufbx_pivot_handling pivot_handling;
    public byte pivot_handling_retain_empties;
    public ufbx_mirror_axis handedness_conversion_axis;
    public byte handedness_conversion_retain_winding;
    public byte reverse_winding;
    public ufbx_coordinate_axes target_axes;
    public double target_unit_meters;
    public ufbx_coordinate_axes target_camera_axes;
    public ufbx_coordinate_axes target_light_axes;
    public ufbx_string geometry_transform_helper_name;
    public ufbx_string scale_helper_name;
    public byte normalize_normals;
    public byte normalize_tangents;
    public byte use_root_transform;
    public ufbx_transform root_transform;
    public double key_clamp_threshold;
    public ufbx_unicode_error_handling unicode_error_handling;
    public byte retain_vertex_attrib_w;
    public byte retain_dom;
    public ufbx_file_format file_format;
    public nuint file_format_lookahead;
    public byte no_format_from_content;
    public byte no_format_from_extension;
    public byte obj_search_mtl_by_filename;
    public byte obj_merge_objects;
    public byte obj_merge_groups;
    public byte obj_split_groups;
    public ufbx_string obj_mtl_path;
    public ufbx_blob obj_mtl_data;
    public double obj_unit_meters;
    public ufbx_coordinate_axes obj_axes;
    public uint _end_zero;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_evaluate_opts
{
    public uint _begin_zero;
    public ufbx_allocator_opts temp_allocator;
    public ufbx_allocator_opts result_allocator;
    public byte evaluate_skinning;
    public byte evaluate_caches;
    public uint evaluate_flags;
    public byte load_external_files;
    public ufbx_open_file_cb open_file_cb;
    public uint _end_zero;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_const_uint32_list
{
    public uint* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_const_real_list
{
    public double* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_prop_override_desc
{
    public uint element_id;
    public ufbx_string prop_name;
    public ufbx_vec4 value;
    public ufbx_string value_str;
    public long value_int;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_const_prop_override_desc_list
{
    public ufbx_prop_override_desc* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_const_transform_override_list
{
    public ufbx_transform_override* data;
    public nuint count;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_anim_opts
{
    public uint _begin_zero;
    public ufbx_const_uint32_list layer_ids;
    public ufbx_const_real_list override_layer_weights;
    public ufbx_const_prop_override_desc_list prop_overrides;
    public ufbx_const_transform_override_list transform_overrides;
    public byte ignore_connections;
    public ufbx_allocator_opts result_allocator;
    public uint _end_zero;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_bake_opts
{
    public uint _begin_zero;
    public ufbx_allocator_opts temp_allocator;
    public ufbx_allocator_opts result_allocator;
    public byte trim_start_time;
    public double resample_rate;
    public double minimum_sample_rate;
    public double maximum_sample_rate;
    public byte bake_transform_props;
    public byte skip_node_transforms;
    public byte no_resample_rotation;
    public byte ignore_layer_weight_animation;
    public nuint max_keyframe_segments;
    public ufbx_bake_step_handling step_handling;
    public double step_custom_duration;
    public double step_custom_epsilon;
    public uint evaluate_flags;
    public byte key_reduction_enabled;
    public byte key_reduction_rotation;
    public double key_reduction_threshold;
    public nuint key_reduction_passes;
    public uint _end_zero;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_tessellate_curve_opts
{
    public uint _begin_zero;
    public ufbx_allocator_opts temp_allocator;
    public ufbx_allocator_opts result_allocator;
    public nuint span_subdivision;
    public uint _end_zero;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_tessellate_surface_opts
{
    public uint _begin_zero;
    public ufbx_allocator_opts temp_allocator;
    public ufbx_allocator_opts result_allocator;
    public nuint span_subdivision_u;
    public nuint span_subdivision_v;
    public byte skip_mesh_parts;
    public uint _end_zero;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_subdivide_opts
{
    public uint _begin_zero;
    public ufbx_allocator_opts temp_allocator;
    public ufbx_allocator_opts result_allocator;
    public ufbx_subdivision_boundary boundary;
    public ufbx_subdivision_boundary uv_boundary;
    public byte ignore_normals;
    public byte interpolate_normals;
    public byte interpolate_tangents;
    public byte evaluate_source_vertices;
    public nuint max_source_vertices;
    public byte evaluate_skin_weights;
    public nuint max_skin_weights;
    public nuint skin_deformer_index;
    public uint _end_zero;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_geometry_cache_opts
{
    public uint _begin_zero;
    public ufbx_allocator_opts temp_allocator;
    public ufbx_allocator_opts result_allocator;
    public ufbx_open_file_cb open_file_cb;
    public double frames_per_second;
    public ufbx_mirror_axis mirror_axis;
    public byte use_scale_factor;
    public double scale_factor;
    public uint _end_zero;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_geometry_cache_data_opts
{
    public uint _begin_zero;
    public ufbx_open_file_cb open_file_cb;
    public byte additive;
    public byte use_weight;
    public double weight;
    public byte ignore_transform;
    public uint _end_zero;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct ufbx_panic
{
    public byte did_panic;
    public nuint message_length;
    public Inlinechar8x256 message;
}

// ---- the entry points --------------------------------------------------------------

public static unsafe partial class UfbxNative
{
    private const string LibraryName = "ufbx";

    [LibraryImport(LibraryName)]
    public static partial byte ufbx_is_thread_safe();

    [LibraryImport(LibraryName)]
    public static partial ufbx_scene* ufbx_load_memory(void* data, nuint data_size, ufbx_load_opts* opts, ufbx_error* error);

    [LibraryImport(LibraryName)]
    public static partial ufbx_scene* ufbx_load_file(byte* filename, ufbx_load_opts* opts, ufbx_error* error);

    [LibraryImport(LibraryName)]
    public static partial ufbx_scene* ufbx_load_file_len(byte* filename, nuint filename_len, ufbx_load_opts* opts, ufbx_error* error);

    [LibraryImport(LibraryName)]
    public static partial ufbx_scene* ufbx_load_stdio(void* file, ufbx_load_opts* opts, ufbx_error* error);

    [LibraryImport(LibraryName)]
    public static partial ufbx_scene* ufbx_load_stdio_prefix(void* file, void* prefix, nuint prefix_size, ufbx_load_opts* opts, ufbx_error* error);

    [LibraryImport(LibraryName)]
    public static partial ufbx_scene* ufbx_load_stream(ufbx_stream* stream, ufbx_load_opts* opts, ufbx_error* error);

    [LibraryImport(LibraryName)]
    public static partial ufbx_scene* ufbx_load_stream_prefix(ufbx_stream* stream, void* prefix, nuint prefix_size, ufbx_load_opts* opts, ufbx_error* error);

    [LibraryImport(LibraryName)]
    public static partial void ufbx_free_scene(ufbx_scene* scene);

    [LibraryImport(LibraryName)]
    public static partial void ufbx_retain_scene(ufbx_scene* scene);

    [LibraryImport(LibraryName)]
    public static partial nuint ufbx_format_error(byte* dst, nuint dst_size, ufbx_error* error);

    [LibraryImport(LibraryName)]
    public static partial ufbx_prop* ufbx_find_prop_len(ufbx_props* props, byte* name, nuint name_len);

    [LibraryImport(LibraryName)]
    public static partial ufbx_prop* ufbx_find_prop(ufbx_props* props, byte* name);

    [LibraryImport(LibraryName)]
    public static partial double ufbx_find_real_len(ufbx_props* props, byte* name, nuint name_len, double def);

    [LibraryImport(LibraryName)]
    public static partial double ufbx_find_real(ufbx_props* props, byte* name, double def);

    [LibraryImport(LibraryName)]
    public static partial ufbx_vec3 ufbx_find_vec3_len(ufbx_props* props, byte* name, nuint name_len, ufbx_vec3 def);

    [LibraryImport(LibraryName)]
    public static partial ufbx_vec3 ufbx_find_vec3(ufbx_props* props, byte* name, ufbx_vec3 def);

    [LibraryImport(LibraryName)]
    public static partial long ufbx_find_int_len(ufbx_props* props, byte* name, nuint name_len, long def);

    [LibraryImport(LibraryName)]
    public static partial long ufbx_find_int(ufbx_props* props, byte* name, long def);

    [LibraryImport(LibraryName)]
    public static partial byte ufbx_find_bool_len(ufbx_props* props, byte* name, nuint name_len, byte def);

    [LibraryImport(LibraryName)]
    public static partial byte ufbx_find_bool(ufbx_props* props, byte* name, byte def);

    [LibraryImport(LibraryName)]
    public static partial ufbx_string ufbx_find_string_len(ufbx_props* props, byte* name, nuint name_len, ufbx_string def);

    [LibraryImport(LibraryName)]
    public static partial ufbx_string ufbx_find_string(ufbx_props* props, byte* name, ufbx_string def);

    [LibraryImport(LibraryName)]
    public static partial ufbx_blob ufbx_find_blob_len(ufbx_props* props, byte* name, nuint name_len, ufbx_blob def);

    [LibraryImport(LibraryName)]
    public static partial ufbx_blob ufbx_find_blob(ufbx_props* props, byte* name, ufbx_blob def);

    [LibraryImport(LibraryName)]
    public static partial ufbx_prop* ufbx_find_prop_concat(ufbx_props* props, ufbx_string* parts, nuint num_parts);

    [LibraryImport(LibraryName)]
    public static partial ufbx_element* ufbx_get_prop_element(ufbx_element* element, ufbx_prop* prop, ufbx_element_type type);

    [LibraryImport(LibraryName)]
    public static partial ufbx_element* ufbx_find_prop_element_len(ufbx_element* element, byte* name, nuint name_len, ufbx_element_type type);

    [LibraryImport(LibraryName)]
    public static partial ufbx_element* ufbx_find_prop_element(ufbx_element* element, byte* name, ufbx_element_type type);

    [LibraryImport(LibraryName)]
    public static partial ufbx_element* ufbx_find_element_len(ufbx_scene* scene, ufbx_element_type type, byte* name, nuint name_len);

    [LibraryImport(LibraryName)]
    public static partial ufbx_element* ufbx_find_element(ufbx_scene* scene, ufbx_element_type type, byte* name);

    [LibraryImport(LibraryName)]
    public static partial ufbx_node* ufbx_find_node_len(ufbx_scene* scene, byte* name, nuint name_len);

    [LibraryImport(LibraryName)]
    public static partial ufbx_node* ufbx_find_node(ufbx_scene* scene, byte* name);

    [LibraryImport(LibraryName)]
    public static partial ufbx_anim_stack* ufbx_find_anim_stack_len(ufbx_scene* scene, byte* name, nuint name_len);

    [LibraryImport(LibraryName)]
    public static partial ufbx_anim_stack* ufbx_find_anim_stack(ufbx_scene* scene, byte* name);

    [LibraryImport(LibraryName)]
    public static partial ufbx_material* ufbx_find_material_len(ufbx_scene* scene, byte* name, nuint name_len);

    [LibraryImport(LibraryName)]
    public static partial ufbx_material* ufbx_find_material(ufbx_scene* scene, byte* name);

    [LibraryImport(LibraryName)]
    public static partial ufbx_anim_prop* ufbx_find_anim_prop_len(ufbx_anim_layer* layer, ufbx_element* element, byte* prop, nuint prop_len);

    [LibraryImport(LibraryName)]
    public static partial ufbx_anim_prop* ufbx_find_anim_prop(ufbx_anim_layer* layer, ufbx_element* element, byte* prop);

    [LibraryImport(LibraryName)]
    public static partial ufbx_anim_prop_list ufbx_find_anim_props(ufbx_anim_layer* layer, ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_matrix ufbx_get_compatible_matrix_for_normals(ufbx_node* node);

    [LibraryImport(LibraryName)]
    public static partial nint ufbx_inflate(void* dst, nuint dst_size, ufbx_inflate_input* input, ufbx_inflate_retain* retain);

    [LibraryImport(LibraryName)]
    public static partial byte ufbx_default_open_file(void* user, ufbx_stream* stream, byte* path, nuint path_len, ufbx_open_file_info* info);

    [LibraryImport(LibraryName)]
    public static partial byte ufbx_open_file(ufbx_stream* stream, byte* path, nuint path_len, ufbx_open_file_opts* opts, ufbx_error* error);

    [LibraryImport(LibraryName)]
    public static partial byte ufbx_open_file_ctx(ufbx_stream* stream, nuint ctx, byte* path, nuint path_len, ufbx_open_file_opts* opts, ufbx_error* error);

    [LibraryImport(LibraryName)]
    public static partial byte ufbx_open_memory(ufbx_stream* stream, void* data, nuint data_size, ufbx_open_memory_opts* opts, ufbx_error* error);

    [LibraryImport(LibraryName)]
    public static partial byte ufbx_open_memory_ctx(ufbx_stream* stream, nuint ctx, void* data, nuint data_size, ufbx_open_memory_opts* opts, ufbx_error* error);

    [LibraryImport(LibraryName)]
    public static partial double ufbx_evaluate_curve(ufbx_anim_curve* curve, double time, double default_value);

    [LibraryImport(LibraryName)]
    public static partial double ufbx_evaluate_curve_flags(ufbx_anim_curve* curve, double time, double default_value, uint flags);

    [LibraryImport(LibraryName)]
    public static partial double ufbx_evaluate_anim_value_real(ufbx_anim_value* anim_value, double time);

    [LibraryImport(LibraryName)]
    public static partial ufbx_vec3 ufbx_evaluate_anim_value_vec3(ufbx_anim_value* anim_value, double time);

    [LibraryImport(LibraryName)]
    public static partial double ufbx_evaluate_anim_value_real_flags(ufbx_anim_value* anim_value, double time, uint flags);

    [LibraryImport(LibraryName)]
    public static partial ufbx_vec3 ufbx_evaluate_anim_value_vec3_flags(ufbx_anim_value* anim_value, double time, uint flags);

    [LibraryImport(LibraryName)]
    public static partial ufbx_prop ufbx_evaluate_prop_len(ufbx_anim* anim, ufbx_element* element, byte* name, nuint name_len, double time);

    [LibraryImport(LibraryName)]
    public static partial ufbx_prop ufbx_evaluate_prop(ufbx_anim* anim, ufbx_element* element, byte* name, double time);

    [LibraryImport(LibraryName)]
    public static partial ufbx_prop ufbx_evaluate_prop_flags_len(ufbx_anim* anim, ufbx_element* element, byte* name, nuint name_len, double time, uint flags);

    [LibraryImport(LibraryName)]
    public static partial ufbx_prop ufbx_evaluate_prop_flags(ufbx_anim* anim, ufbx_element* element, byte* name, double time, uint flags);

    [LibraryImport(LibraryName)]
    public static partial ufbx_props ufbx_evaluate_props(ufbx_anim* anim, ufbx_element* element, double time, ufbx_prop* buffer, nuint buffer_size);

    [LibraryImport(LibraryName)]
    public static partial ufbx_props ufbx_evaluate_props_flags(ufbx_anim* anim, ufbx_element* element, double time, ufbx_prop* buffer, nuint buffer_size, uint flags);

    [LibraryImport(LibraryName)]
    public static partial ufbx_transform ufbx_evaluate_transform(ufbx_anim* anim, ufbx_node* node, double time);

    [LibraryImport(LibraryName)]
    public static partial ufbx_transform ufbx_evaluate_transform_flags(ufbx_anim* anim, ufbx_node* node, double time, uint flags);

    [LibraryImport(LibraryName)]
    public static partial double ufbx_evaluate_blend_weight(ufbx_anim* anim, ufbx_blend_channel* channel, double time);

    [LibraryImport(LibraryName)]
    public static partial double ufbx_evaluate_blend_weight_flags(ufbx_anim* anim, ufbx_blend_channel* channel, double time, uint flags);

    [LibraryImport(LibraryName)]
    public static partial ufbx_scene* ufbx_evaluate_scene(ufbx_scene* scene, ufbx_anim* anim, double time, ufbx_evaluate_opts* opts, ufbx_error* error);

    [LibraryImport(LibraryName)]
    public static partial ufbx_anim* ufbx_create_anim(ufbx_scene* scene, ufbx_anim_opts* opts, ufbx_error* error);

    [LibraryImport(LibraryName)]
    public static partial void ufbx_free_anim(ufbx_anim* anim);

    [LibraryImport(LibraryName)]
    public static partial void ufbx_retain_anim(ufbx_anim* anim);

    [LibraryImport(LibraryName)]
    public static partial ufbx_baked_anim* ufbx_bake_anim(ufbx_scene* scene, ufbx_anim* anim, ufbx_bake_opts* opts, ufbx_error* error);

    [LibraryImport(LibraryName)]
    public static partial void ufbx_retain_baked_anim(ufbx_baked_anim* bake);

    [LibraryImport(LibraryName)]
    public static partial void ufbx_free_baked_anim(ufbx_baked_anim* bake);

    [LibraryImport(LibraryName)]
    public static partial ufbx_baked_node* ufbx_find_baked_node_by_typed_id(ufbx_baked_anim* bake, uint typed_id);

    [LibraryImport(LibraryName)]
    public static partial ufbx_baked_node* ufbx_find_baked_node(ufbx_baked_anim* bake, ufbx_node* node);

    [LibraryImport(LibraryName)]
    public static partial ufbx_baked_element* ufbx_find_baked_element_by_element_id(ufbx_baked_anim* bake, uint element_id);

    [LibraryImport(LibraryName)]
    public static partial ufbx_baked_element* ufbx_find_baked_element(ufbx_baked_anim* bake, ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_vec3 ufbx_evaluate_baked_vec3(ufbx_baked_vec3_list keyframes, double time);

    [LibraryImport(LibraryName)]
    public static partial ufbx_quat ufbx_evaluate_baked_quat(ufbx_baked_quat_list keyframes, double time);

    [LibraryImport(LibraryName)]
    public static partial ufbx_bone_pose* ufbx_get_bone_pose(ufbx_pose* pose, ufbx_node* node);

    [LibraryImport(LibraryName)]
    public static partial ufbx_texture* ufbx_find_prop_texture_len(ufbx_material* material, byte* name, nuint name_len);

    [LibraryImport(LibraryName)]
    public static partial ufbx_texture* ufbx_find_prop_texture(ufbx_material* material, byte* name);

    [LibraryImport(LibraryName)]
    public static partial ufbx_string ufbx_find_shader_prop_len(ufbx_shader* shader, byte* name, nuint name_len);

    [LibraryImport(LibraryName)]
    public static partial ufbx_string ufbx_find_shader_prop(ufbx_shader* shader, byte* name);

    [LibraryImport(LibraryName)]
    public static partial ufbx_shader_prop_binding_list ufbx_find_shader_prop_bindings_len(ufbx_shader* shader, byte* name, nuint name_len);

    [LibraryImport(LibraryName)]
    public static partial ufbx_shader_prop_binding_list ufbx_find_shader_prop_bindings(ufbx_shader* shader, byte* name);

    [LibraryImport(LibraryName)]
    public static partial ufbx_shader_texture_input* ufbx_find_shader_texture_input_len(ufbx_shader_texture* shader, byte* name, nuint name_len);

    [LibraryImport(LibraryName)]
    public static partial ufbx_shader_texture_input* ufbx_find_shader_texture_input(ufbx_shader_texture* shader, byte* name);

    [LibraryImport(LibraryName)]
    public static partial byte ufbx_coordinate_axes_valid(ufbx_coordinate_axes axes);

    [LibraryImport(LibraryName)]
    public static partial ufbx_vec3 ufbx_vec3_normalize(ufbx_vec3 v);

    [LibraryImport(LibraryName)]
    public static partial double ufbx_quat_dot(ufbx_quat a, ufbx_quat b);

    [LibraryImport(LibraryName)]
    public static partial ufbx_quat ufbx_quat_mul(ufbx_quat a, ufbx_quat b);

    [LibraryImport(LibraryName)]
    public static partial ufbx_quat ufbx_quat_normalize(ufbx_quat q);

    [LibraryImport(LibraryName)]
    public static partial ufbx_quat ufbx_quat_fix_antipodal(ufbx_quat q, ufbx_quat reference);

    [LibraryImport(LibraryName)]
    public static partial ufbx_quat ufbx_quat_slerp(ufbx_quat a, ufbx_quat b, double t);

    [LibraryImport(LibraryName)]
    public static partial ufbx_vec3 ufbx_quat_rotate_vec3(ufbx_quat q, ufbx_vec3 v);

    [LibraryImport(LibraryName)]
    public static partial ufbx_vec3 ufbx_quat_to_euler(ufbx_quat q, ufbx_rotation_order order);

    [LibraryImport(LibraryName)]
    public static partial ufbx_quat ufbx_euler_to_quat(ufbx_vec3 v, ufbx_rotation_order order);

    [LibraryImport(LibraryName)]
    public static partial ufbx_matrix ufbx_matrix_mul(ufbx_matrix* a, ufbx_matrix* b);

    [LibraryImport(LibraryName)]
    public static partial double ufbx_matrix_determinant(ufbx_matrix* m);

    [LibraryImport(LibraryName)]
    public static partial ufbx_matrix ufbx_matrix_invert(ufbx_matrix* m);

    [LibraryImport(LibraryName)]
    public static partial ufbx_matrix ufbx_matrix_for_normals(ufbx_matrix* m);

    [LibraryImport(LibraryName)]
    public static partial ufbx_vec3 ufbx_transform_position(ufbx_matrix* m, ufbx_vec3 v);

    [LibraryImport(LibraryName)]
    public static partial ufbx_vec3 ufbx_transform_direction(ufbx_matrix* m, ufbx_vec3 v);

    [LibraryImport(LibraryName)]
    public static partial ufbx_matrix ufbx_transform_to_matrix(ufbx_transform* t);

    [LibraryImport(LibraryName)]
    public static partial ufbx_transform ufbx_matrix_to_transform(ufbx_matrix* m);

    [LibraryImport(LibraryName)]
    public static partial ufbx_matrix ufbx_catch_get_skin_vertex_matrix(ufbx_panic* panic, ufbx_skin_deformer* skin, nuint vertex, ufbx_matrix* fallback);

    [LibraryImport(LibraryName)]
    public static partial uint ufbx_get_blend_shape_offset_index(ufbx_blend_shape* shape, nuint vertex);

    [LibraryImport(LibraryName)]
    public static partial ufbx_vec3 ufbx_get_blend_shape_vertex_offset(ufbx_blend_shape* shape, nuint vertex);

    [LibraryImport(LibraryName)]
    public static partial ufbx_vec3 ufbx_get_blend_vertex_offset(ufbx_blend_deformer* blend, nuint vertex);

    [LibraryImport(LibraryName)]
    public static partial void ufbx_add_blend_shape_vertex_offsets(ufbx_blend_shape* shape, ufbx_vec3* vertices, nuint num_vertices, double weight);

    [LibraryImport(LibraryName)]
    public static partial void ufbx_add_blend_vertex_offsets(ufbx_blend_deformer* blend, ufbx_vec3* vertices, nuint num_vertices, double weight);

    [LibraryImport(LibraryName)]
    public static partial nuint ufbx_evaluate_nurbs_basis(ufbx_nurbs_basis* basis, double u, double* weights, nuint num_weights, double* derivatives, nuint num_derivatives);

    [LibraryImport(LibraryName)]
    public static partial ufbx_curve_point ufbx_evaluate_nurbs_curve(ufbx_nurbs_curve* curve, double u);

    [LibraryImport(LibraryName)]
    public static partial ufbx_surface_point ufbx_evaluate_nurbs_surface(ufbx_nurbs_surface* surface, double u, double v);

    [LibraryImport(LibraryName)]
    public static partial ufbx_line_curve* ufbx_tessellate_nurbs_curve(ufbx_nurbs_curve* curve, ufbx_tessellate_curve_opts* opts, ufbx_error* error);

    [LibraryImport(LibraryName)]
    public static partial ufbx_mesh* ufbx_tessellate_nurbs_surface(ufbx_nurbs_surface* surface, ufbx_tessellate_surface_opts* opts, ufbx_error* error);

    [LibraryImport(LibraryName)]
    public static partial void ufbx_free_line_curve(ufbx_line_curve* curve);

    [LibraryImport(LibraryName)]
    public static partial void ufbx_retain_line_curve(ufbx_line_curve* curve);

    [LibraryImport(LibraryName)]
    public static partial uint ufbx_find_face_index(ufbx_mesh* mesh, nuint index);

    [LibraryImport(LibraryName)]
    public static partial uint ufbx_catch_triangulate_face(ufbx_panic* panic, uint* indices, nuint num_indices, ufbx_mesh* mesh, ufbx_face face);

    [LibraryImport(LibraryName)]
    public static partial uint ufbx_triangulate_face(uint* indices, nuint num_indices, ufbx_mesh* mesh, ufbx_face face);

    [LibraryImport(LibraryName)]
    public static partial void ufbx_catch_compute_topology(ufbx_panic* panic, ufbx_mesh* mesh, ufbx_topo_edge* topo, nuint num_topo);

    [LibraryImport(LibraryName)]
    public static partial void ufbx_compute_topology(ufbx_mesh* mesh, ufbx_topo_edge* topo, nuint num_topo);

    [LibraryImport(LibraryName)]
    public static partial uint ufbx_catch_topo_next_vertex_edge(ufbx_panic* panic, ufbx_topo_edge* topo, nuint num_topo, uint index);

    [LibraryImport(LibraryName)]
    public static partial uint ufbx_topo_next_vertex_edge(ufbx_topo_edge* topo, nuint num_topo, uint index);

    [LibraryImport(LibraryName)]
    public static partial uint ufbx_catch_topo_prev_vertex_edge(ufbx_panic* panic, ufbx_topo_edge* topo, nuint num_topo, uint index);

    [LibraryImport(LibraryName)]
    public static partial uint ufbx_topo_prev_vertex_edge(ufbx_topo_edge* topo, nuint num_topo, uint index);

    [LibraryImport(LibraryName)]
    public static partial ufbx_vec3 ufbx_catch_get_weighted_face_normal(ufbx_panic* panic, ufbx_vertex_vec3* positions, ufbx_face face);

    [LibraryImport(LibraryName)]
    public static partial ufbx_vec3 ufbx_get_weighted_face_normal(ufbx_vertex_vec3* positions, ufbx_face face);

    [LibraryImport(LibraryName)]
    public static partial nuint ufbx_catch_generate_normal_mapping(ufbx_panic* panic, ufbx_mesh* mesh, ufbx_topo_edge* topo, nuint num_topo, uint* normal_indices, nuint num_normal_indices, byte assume_smooth);

    [LibraryImport(LibraryName)]
    public static partial nuint ufbx_generate_normal_mapping(ufbx_mesh* mesh, ufbx_topo_edge* topo, nuint num_topo, uint* normal_indices, nuint num_normal_indices, byte assume_smooth);

    [LibraryImport(LibraryName)]
    public static partial void ufbx_catch_compute_normals(ufbx_panic* panic, ufbx_mesh* mesh, ufbx_vertex_vec3* positions, uint* normal_indices, nuint num_normal_indices, ufbx_vec3* normals, nuint num_normals);

    [LibraryImport(LibraryName)]
    public static partial void ufbx_compute_normals(ufbx_mesh* mesh, ufbx_vertex_vec3* positions, uint* normal_indices, nuint num_normal_indices, ufbx_vec3* normals, nuint num_normals);

    [LibraryImport(LibraryName)]
    public static partial ufbx_mesh* ufbx_subdivide_mesh(ufbx_mesh* mesh, nuint level, ufbx_subdivide_opts* opts, ufbx_error* error);

    [LibraryImport(LibraryName)]
    public static partial void ufbx_free_mesh(ufbx_mesh* mesh);

    [LibraryImport(LibraryName)]
    public static partial void ufbx_retain_mesh(ufbx_mesh* mesh);

    [LibraryImport(LibraryName)]
    public static partial ufbx_geometry_cache* ufbx_load_geometry_cache(byte* filename, ufbx_geometry_cache_opts* opts, ufbx_error* error);

    [LibraryImport(LibraryName)]
    public static partial ufbx_geometry_cache* ufbx_load_geometry_cache_len(byte* filename, nuint filename_len, ufbx_geometry_cache_opts* opts, ufbx_error* error);

    [LibraryImport(LibraryName)]
    public static partial void ufbx_free_geometry_cache(ufbx_geometry_cache* cache);

    [LibraryImport(LibraryName)]
    public static partial void ufbx_retain_geometry_cache(ufbx_geometry_cache* cache);

    [LibraryImport(LibraryName)]
    public static partial nuint ufbx_read_geometry_cache_real(ufbx_cache_frame* frame, double* data, nuint num_data, ufbx_geometry_cache_data_opts* opts);

    [LibraryImport(LibraryName)]
    public static partial nuint ufbx_read_geometry_cache_vec3(ufbx_cache_frame* frame, ufbx_vec3* data, nuint num_data, ufbx_geometry_cache_data_opts* opts);

    [LibraryImport(LibraryName)]
    public static partial nuint ufbx_sample_geometry_cache_real(ufbx_cache_channel* channel, double time, double* data, nuint num_data, ufbx_geometry_cache_data_opts* opts);

    [LibraryImport(LibraryName)]
    public static partial nuint ufbx_sample_geometry_cache_vec3(ufbx_cache_channel* channel, double time, ufbx_vec3* data, nuint num_data, ufbx_geometry_cache_data_opts* opts);

    [LibraryImport(LibraryName)]
    public static partial ufbx_dom_node* ufbx_dom_find_len(ufbx_dom_node* parent, byte* name, nuint name_len);

    [LibraryImport(LibraryName)]
    public static partial ufbx_dom_node* ufbx_dom_find(ufbx_dom_node* parent, byte* name);

    [LibraryImport(LibraryName)]
    public static partial byte ufbx_dom_is_array(ufbx_dom_node* node);

    [LibraryImport(LibraryName)]
    public static partial nuint ufbx_dom_array_size(ufbx_dom_node* node);

    [LibraryImport(LibraryName)]
    public static partial ufbx_int32_list ufbx_dom_as_int32_list(ufbx_dom_node* node);

    [LibraryImport(LibraryName)]
    public static partial ufbx_int64_list ufbx_dom_as_int64_list(ufbx_dom_node* node);

    [LibraryImport(LibraryName)]
    public static partial ufbx_float_list ufbx_dom_as_float_list(ufbx_dom_node* node);

    [LibraryImport(LibraryName)]
    public static partial ufbx_double_list ufbx_dom_as_double_list(ufbx_dom_node* node);

    [LibraryImport(LibraryName)]
    public static partial ufbx_real_list ufbx_dom_as_real_list(ufbx_dom_node* node);

    [LibraryImport(LibraryName)]
    public static partial ufbx_blob_list ufbx_dom_as_blob_list(ufbx_dom_node* node);

    [LibraryImport(LibraryName)]
    public static partial nuint ufbx_generate_indices(ufbx_vertex_stream* streams, nuint num_streams, uint* indices, nuint num_indices, ufbx_allocator_opts* allocator, ufbx_error* error);

    [LibraryImport(LibraryName)]
    public static partial void ufbx_thread_pool_run_task(nuint ctx, uint index);

    [LibraryImport(LibraryName)]
    public static partial void ufbx_thread_pool_set_user_ptr(nuint ctx, void* user_ptr);

    [LibraryImport(LibraryName)]
    public static partial void* ufbx_thread_pool_get_user_ptr(nuint ctx);

    [LibraryImport(LibraryName)]
    public static partial double ufbx_catch_get_vertex_real(ufbx_panic* panic, ufbx_vertex_real* v, nuint index);

    [LibraryImport(LibraryName)]
    public static partial ufbx_vec2 ufbx_catch_get_vertex_vec2(ufbx_panic* panic, ufbx_vertex_vec2* v, nuint index);

    [LibraryImport(LibraryName)]
    public static partial ufbx_vec3 ufbx_catch_get_vertex_vec3(ufbx_panic* panic, ufbx_vertex_vec3* v, nuint index);

    [LibraryImport(LibraryName)]
    public static partial ufbx_vec4 ufbx_catch_get_vertex_vec4(ufbx_panic* panic, ufbx_vertex_vec4* v, nuint index);

    [LibraryImport(LibraryName)]
    public static partial double ufbx_catch_get_vertex_w_vec3(ufbx_panic* panic, ufbx_vertex_vec3* v, nuint index);

    [LibraryImport(LibraryName)]
    public static partial ufbx_unknown* ufbx_as_unknown(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_node* ufbx_as_node(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_mesh* ufbx_as_mesh(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_light* ufbx_as_light(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_camera* ufbx_as_camera(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_bone* ufbx_as_bone(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_empty* ufbx_as_empty(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_line_curve* ufbx_as_line_curve(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_nurbs_curve* ufbx_as_nurbs_curve(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_nurbs_surface* ufbx_as_nurbs_surface(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_nurbs_trim_surface* ufbx_as_nurbs_trim_surface(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_nurbs_trim_boundary* ufbx_as_nurbs_trim_boundary(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_procedural_geometry* ufbx_as_procedural_geometry(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_stereo_camera* ufbx_as_stereo_camera(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_camera_switcher* ufbx_as_camera_switcher(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_marker* ufbx_as_marker(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_lod_group* ufbx_as_lod_group(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_skin_deformer* ufbx_as_skin_deformer(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_skin_cluster* ufbx_as_skin_cluster(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_blend_deformer* ufbx_as_blend_deformer(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_blend_channel* ufbx_as_blend_channel(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_blend_shape* ufbx_as_blend_shape(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_cache_deformer* ufbx_as_cache_deformer(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_cache_file* ufbx_as_cache_file(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_material* ufbx_as_material(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_texture* ufbx_as_texture(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_video* ufbx_as_video(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_shader* ufbx_as_shader(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_shader_binding* ufbx_as_shader_binding(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_anim_stack* ufbx_as_anim_stack(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_anim_layer* ufbx_as_anim_layer(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_anim_value* ufbx_as_anim_value(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_anim_curve* ufbx_as_anim_curve(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_display_layer* ufbx_as_display_layer(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_selection_set* ufbx_as_selection_set(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_selection_node* ufbx_as_selection_node(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_character* ufbx_as_character(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_constraint* ufbx_as_constraint(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_audio_layer* ufbx_as_audio_layer(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_audio_clip* ufbx_as_audio_clip(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_pose* ufbx_as_pose(ufbx_element* element);

    [LibraryImport(LibraryName)]
    public static partial ufbx_metadata_object* ufbx_as_metadata_object(ufbx_element* element);

    // ---- the exported data ---------------------------------------------------------
    //
    // VALUES, not imports: the shipped ufbx.dll does not export these symbols (see
    // DATA in generate.py), so each is the initializer from ufbx/ufbx.c at the line
    // named. Properties rather than static fields, so there is no static
    // initialisation order to get wrong.

    /// ufbx.c:30245
    public static ufbx_coordinate_axes ufbx_axes_left_handed_y_up => new ufbx_coordinate_axes { right = ufbx_coordinate_axis.UFBX_COORDINATE_AXIS_POSITIVE_X, up = ufbx_coordinate_axis.UFBX_COORDINATE_AXIS_POSITIVE_Y, front = ufbx_coordinate_axis.UFBX_COORDINATE_AXIS_NEGATIVE_Z };

    /// ufbx.c:30248
    public static ufbx_coordinate_axes ufbx_axes_left_handed_z_up => new ufbx_coordinate_axes { right = ufbx_coordinate_axis.UFBX_COORDINATE_AXIS_POSITIVE_X, up = ufbx_coordinate_axis.UFBX_COORDINATE_AXIS_POSITIVE_Z, front = ufbx_coordinate_axis.UFBX_COORDINATE_AXIS_POSITIVE_Y };

    /// ufbx.c:30239
    public static ufbx_coordinate_axes ufbx_axes_right_handed_y_up => new ufbx_coordinate_axes { right = ufbx_coordinate_axis.UFBX_COORDINATE_AXIS_POSITIVE_X, up = ufbx_coordinate_axis.UFBX_COORDINATE_AXIS_POSITIVE_Y, front = ufbx_coordinate_axis.UFBX_COORDINATE_AXIS_POSITIVE_Z };

    /// ufbx.c:30242
    public static ufbx_coordinate_axes ufbx_axes_right_handed_z_up => new ufbx_coordinate_axes { right = ufbx_coordinate_axis.UFBX_COORDINATE_AXIS_POSITIVE_X, up = ufbx_coordinate_axis.UFBX_COORDINATE_AXIS_POSITIVE_Z, front = ufbx_coordinate_axis.UFBX_COORDINATE_AXIS_NEGATIVE_Y };

    /// ufbx.c:30231
    public static ufbx_blob ufbx_empty_blob => default;

    /// ufbx.c:30230
    public static ufbx_string ufbx_empty_string => default;

    /// ufbx.c:30232
    public static ufbx_matrix ufbx_identity_matrix => new ufbx_matrix { m00 = 1, m11 = 1, m22 = 1 };

    /// ufbx.c:30237
    public static ufbx_quat ufbx_identity_quat => new ufbx_quat { w = 1 };

    /// ufbx.c:30233
    public static ufbx_transform ufbx_identity_transform => new ufbx_transform { rotation = new ufbx_quat { w = 1 }, scale = new ufbx_vec3 { x = 1, y = 1, z = 1 } };

    /// ufbx.c:877, ufbx_pack_version(0, 21, 2)
    public static uint ufbx_source_version => (0 * 1000000u) + (21 * 1000u) + 2u;

    /// ufbx.c:30234
    public static ufbx_vec2 ufbx_zero_vec2 => default;

    /// ufbx.c:30235
    public static ufbx_vec3 ufbx_zero_vec3 => default;

    /// ufbx.c:30236
    public static ufbx_vec4 ufbx_zero_vec4 => default;
}
