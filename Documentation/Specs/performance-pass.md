# Performance pass

**Status: the draws, the shader pack key and the UI renderer are built on the `performance-pass`
branch, tested, not yet measured there.** The findings it started from, read or measured on 2026-12-15
and 2026-12-16, are kept below; their line numbers are from master at 3cd5e022 and their timings from
the reference branches, not from this one.

## What is built

| Finding | State |
|---|---|
| 1 Bind skipping | Built, every draw of every pass. |
| 2 Depth, shadow and pick draws merged | Built, items and mesh scenes alike (`InstancedDrawMerger`). |
| 3 Material table | Built for every mesh material path, see below. |
| 4 Batch kinds | Built for mesh scenes (`MeshRenderer.BatchKinds.cs`), forward, depth and shadows. |
| 5 Open cases | Built but for textures, which still split draws. |
| 6 Forward recording chunks | Not built: wants a measurement with merged draws first. |
| 7 Shader pack key | Fixed, with its test. |
| 8, 11 UI uploads and allocations | Built: an unchanged batch is not uploaded again. |
| 9 Box shader early fill | Built. |
| 10 One UI pipeline | Not built, not decided. |
| 12 Pipeline config hash | Not built. |
| 13 Vulkan memory sub-allocation | Not built: wants a measurement first. |

The material table is one storage buffer of 16 byte rows in set one. A draw's instance records carry
their material's row, so objects whose materials differ by values alone are one draw:

- **Who reads it:** the built-in forward shaders, custom shaders (`LOAD_MATERIAL` from the generated
  block), the wind effect, instanced sets (the row is in their `InstanceSet` block), and the depth and
  shadow programs of cut-outs and swaying materials. A shader opts in by declaring `MATERIAL_TABLE` in
  both stages; one that does not keeps its materials' own buffers and draws as before.
- **Who does not, by choice:** the pick pass, and the depth draws of instanced sets.
- **Transparent meshes** join only the draw sorted just before them, so back to front order holds.
- **Textures** still split draws: each distinct texture set is a bind group, as WebGPU has no bindless.

Custom shaders recook once, as their generated programs gained the variant.

`Code/Tools/perf-scenes.sh` runs the set of scenes to measure; RenderStressTest takes `--masked`,
`--multi-material`, `--unique` and `--blended`.

## Requirements for the work

- Every applicable path benefits: the extraction path (`ResolveInstanced`, `ResolveDepthInstanced`,
  which share instance offsets between the prepass and forward through `m_instShareCache`) as well
  as the mesh scene path, and both keep working.
- The renderer must run on WebGPU, so no bindless for now; a later bindless path falls back to
  bindings.
- Measure first: stress test modes for masked, multi-material and skinned meshes, and a switch
  forcing the extraction path.

## Reference branches

The timings below come from `render-draw-merging`, `gui-fewer-uploads` and `gui-one-shader`, earlier
trials that cover fewer paths. `performance-pass` was built apart from them and takes none of their
commits.

## Draws

1. **Bind skipping.** `EmitDraw` rebinds everything on every draw. Passing a `DrawEmitState` by
   ref, reset on a pipeline change and per encoder, skips repeated binds. 2000 spheres: Vulkan with
   validation 85.9 to 39.9 ms; DX12 with the debug layer 66.6 to 43.9 ms.
2. **Depth, shadow and pick draws merged across materials,** by what `DepthLikeDraw` resolves to
   (a `DepthDrawMerger`, mesh scene path only): a further 39.8 to 22.7 ms (Vulkan validated);
   draws 6472 to 2025 at 2000 spheres.
3. **A shared material table.** One storage buffer of 64-byte material constants, a per-instance
   material index (carried in `MeshDrawOffsets.BoneBase` for non-skinned draws), a bind group per
   distinct texture set, a `MATERIAL_TABLE` forward variant (flag 8192, which needs the pack key
   fix below), and forward draws joined by the same merger (`InstancedDrawMerger`). 8000 unique
   spheres: draws 8024 to 25; Vulkan validated 82.0 to 21.1 ms; DX12 GPU 16.9 to 4.6 ms. Built-in
   PBR forward, non-skinned, one-material meshes only. What remains is the CPU's per-pass grouping
   (shadow resolve about 8.6 ms at 8000).
4. **Batch kinds once per frame.** Each plain batch (rigid, one opaque material, no effect groups,
   no own depth or pick program) gets a depth kind (mesh, category, faded, cull mode) and, on the
   frame's first forward pass, a forward kind (plus the material table group and `PipelineConfig`
   equality); each pass resolves one draw per kind and LOD and only appends instances for the
   rest. Recomputed every frame, because `Material.Pipeline` is a mutable field with no change
   notice. 8000 unique spheres: about 20 to 8 ms with the same 25 draws.
5. **Open cases for 3 and 4:** masked (kinds and table variants of `shadow_depth` and `pick_ids`),
   multi-material (an index per submesh draw; `InstanceSlotsPerFrame`), skinned (`BoneBase` is
   taken; pack the index with the fade), wind and effects (an effect buffer table), custom shaders
   (the generator emits the table variant), transparent (little gain), and textures still split
   draws (no bindless on WebGPU).
6. **Forward recording chunks.** `ForwardPass.EmitParallel` splits 256 or more draws into one chunk
   per job slot (20 here). With validation on, a cap of about 4 chunks: Vulkan forward 23.2 to
   13.4 ms, summed worker time 339 to 30 ms, the cost being the validation layer's core checks.
   Validation off, 20 chunks stays slightly fastest. It matters only for scenes with 256 or more
   forward draws after merging.

Tests to have with this work: `MeshSceneProbeTests`, the joined-draw and edited-material
`MeshSceneTests`, `DrawEmitterTests`, and the pack key test below.

## Shaders

7. **The shader pack key is full (a latent bug).** `CombineKey`
   (`Code/Foundation/Diligent.Shaders/CookedShaderPack.cs`) packs `stage << 16 | flags << 3 |
   format`, leaving 13 flag bits; `ShaderFlags` ends at `NoMotion`, bit 12, so a fourteenth flag
   makes one stage's variant answer for another's with no error. The reference fix shifts the
   stage to bit 35 (the key in memory only, no format change), with a test of all 32 flag bits per
   stage.

## UI renderer

8. **Uploads every frame.** `VGRenderer.Prepare` converts and uploads every vertex, box and index
   each frame even when the batch is reused; `DrawCommands` drops the bound group after each
   pipeline switch though all its pipelines share one layout; the scissor is set on every draw.
   The fix on `gui-fewer-uploads`: a per-batch `Revision`, per-slice upload records, the group kept
   across switches, the scissor set only on a change (start with `VGRenderer.cs`,
   `UploadedGeometry.cs`, `VGBatch.Revision`). Idle editor `Prepare` 0.17 to 0.008 ms; the whole
   window 0.364 to 0.184 ms (Release, Vulkan).
9. **The box shader's early fill.** `vg_box` returns the premultiplied fill for interior pixels
   (`abs(local) < halfSize - (max(radii, borders) + 2 px)`): editor UI GPU 0.60 to 0.40 ms on
   Vulkan, about 0.55 to 0.43-0.47 ms on DX12 (GTX 1060). Small and independent: 5c7d4237.
10. **One UI pipeline** for shapes, text, premultiplied icons, boxes and shadows: draws 285 to 98,
    window CPU 0.183 to 0.102 ms (validated 1.98 to 0.70 ms), but GPU 0.52 ms against 0.40 with 9
    alone. Design notes: icons must be included, 4 texture slots, clips and borders in a storage
    buffer, the clip test kept rare, the fill and interior extent in the vertex, WGSL derivatives
    before branches. Not checked: the browser, NativeAOT, other GPUs, the user's visual check.

## Allocations

Found by reading the code, not a full audit.

11. **The UI renderer allocates every frame.** `VGRenderer.cs:422` builds a new
    `List<VGRenderVertex>` for the whole batch in `Prepare`, even for an unchanged batch; `:433` and
    `:685` (`Prepare` and `RenderLayers`) make a new `List<int>` for the layer order, the second
    only with layers. Fixed on `gui-fewer-uploads` and `gui-one-shader`: vertices copied straight
    into the mapped buffer, unchanged batches skipped, the order list a reused member, with a test
    that an unchanged batch allocates nothing.
12. **The pipeline config hash allocated on every cache lookup**, a `byte[]` of the shader's name.
    Fixed: `PipelineConfig.ContentHash` hashes the name with `Hashing.HashText`, which gives the
    same value, with a test that the key is made without allocating.
13. **One Vulkan memory allocation per resource.** `vkAllocateMemory` per resource in
    `Code/Foundation/Diligent.RHI.Vulkan`: `VulkanBuffer.cs:109`, `VulkanTexture.cs:131`,
    `VulkanAccelStruct.cs:69`, `VulkanTransferBatch.cs:352`. Not per frame: at creation, which
    includes a buffer growing mid-frame, so the likely costs are hitches while loading or growing
    and the driver's `maxMemoryAllocationCount`. The usual answer is sub-allocating from larger
    blocks; unmeasured, and the largest of the three to change.
14. **The render graph's compile made its lists anew every frame**: each pass's reads and writes,
    and the ordering's working lists. Fixed: they are kept between frames and gathered once, with a
    test that compiling again allocates nothing.
15. **Grouping a mesh scene made a `MeshRenderData` per chunk**, to ask for its level of detail, and
    closures even where it stayed on one thread. Fixed: the level is chosen for a small struct, and
    the closures are made only for the job system, with a test that nothing is made per chunk.
16. **A behaviour's update cost a closure and a delegate every frame.** Fixed: the call takes what
    it passes on as state, as fixed updates and messages do, with a test that a frame allocates
    nothing per behaviour.

Left of these: 13, only if a measurement supports it.
