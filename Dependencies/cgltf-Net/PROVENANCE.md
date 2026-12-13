# cgltf.Net

| | |
|---|---|
| upstream | [cgltf](https://github.com/jkuhlmann/cgltf), a single file glTF 2.0 parser |
| licence | MIT (`cgltf/LICENSE`) |
| native half | HERE, moved in when the Beef binding was deleted. `cgltf-Beef (deleted; see git history)` is the one translation unit that defines the implementation, and builds `cgltf` for every target |
| translated from | `cgltf-Beef/src/cgltf.bf`, in git history, declaration for declaration |

cgltf is a C API already, so this binds it directly: 37 functions, 49 structs and 17 enums, each
checked present and in field order against the Beef before the first build.

## It is almost all struct layout

The parser hands back one `cgltf_data` and **everything else is read by walking it**. So a field
out of place is not an error anywhere: it is a mesh with the wrong material, or a transform read
out of a weights pointer, and it looks plausible all the way to the screen.

Three things follow, and all three are in the file:

- the layouts mirror `cgltf.h` field for field and in order, **private fields included**. The
  Beef left `cgltf_morph_target`, `cgltf_draco_mesh_compression` and `cgltf_mesh_gpu_instancing`
  with private fields, which reads fine but means nothing can check them; they are public here.
- `cgltf_size` is `size_t`, so `nuint`. **`cgltf_bool` is a C int, so `int` and not `bool`**:
  marshalling it as a `bool` would be one byte against the four the struct holds, and would shift
  every field after it.
- Beef's `cgltf_float[N]` is inline storage, so each width is an `[InlineArray]`:
  `CgltfFloat2/3/4/16`. Same reasoning as the matrices in `Core/Math`, recorded in the
  divergences. `cgltf_accessor` holds two `float[16]`s in its middle, which is 128 bytes, so
  getting them wrong moves everything after them.

## The camera is a union

`cgltf.h` has an anonymous union of `cgltf_camera_perspective` and `cgltf_camera_orthographic`,
and `type` says which arm is live. The Beef wrote it as a `[Union] using struct` named `data`; this
is a `LayoutKind.Explicit` struct, `cgltf_camera_data`, with both at offset zero. Reading the wrong
arm is not an error, so `type` has to be checked first.

## NO BOUNDS CHECK on the accessor readers

Worth knowing before writing a loader. `cgltf_accessor_read_float`, `_read_uint` and `_read_index`
compute `offset + stride * index` and read. There is **no check of `index` against the accessor's
`count`**, so an index past the end is an out of bounds read of the buffer that still returns 1.
The caller has to bound the index itself.

`cgltf_accessor_unpack_floats` is the one call that does the bound: it clamps to what is available,
and with a null output it answers how many floats that is. The suite pins both halves of that, and
deliberately does **not** demonstrate the unchecked read, because demonstrating it means
performing it.

## What the suite pins

Twelve cases, on a glTF document the test writes itself, carrying **distinctive values in every
field it reads**: 0.125 and 0.625 rather than 0 and 1, a translation of (1,2,3) rather than the
origin, an alpha mode that is not the default. A misaligned struct then reads a number that is in
the document but in the wrong place, which an assertion on a distinctive value catches and an
assertion on zero would not.

- the size helpers agree with the enums, exactly, for every type and component type;
- nonsense is refused, and a two byte file is refused as `data_too_short` specifically;
- the asset, the counts, and the `scene` pointer pointing into the `scenes` array;
- an accessor's type, count, stride and its two inline-array bounds;
- the vertex data read back element by element, unpacked all at once, clamped when asked for too
  much, the indices through the type-agnostic helper, and the raw bytes behind a view;
- the mesh, its primitive, its one attribute, and `cgltf_find_accessor` agreeing with the walk and
  answering null for an attribute that is not there;
- the material's nested PBR block and its inline arrays, with the absent texture views null;
- a node's transform flags and arrays, the identity quaternion cgltf leaves where rotation was
  unset, and **the matrix cgltf composes from them**, which is the strongest check here because it
  is the library reading the same fields this binding declared;
- the camera's live union arm;
- every index helper inverting its reference, including through the scene's node pointers;
- the buffer loaded from its base64 data URI, with the free method that says cgltf owns it;
- and base64 decoded on its own.
