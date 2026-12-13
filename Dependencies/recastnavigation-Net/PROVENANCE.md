# recastnavigation.Net

| | |
|---|---|
| upstream | [recastnavigation](https://github.com/recastnavigation/recastnavigation), by Mikko Mononen |
| licence | zlib (`../recastnavigation-Beef/recastnavigation/License.txt`) |
| native half | NOT ported. `../recastnavigation-Beef` holds the vendored sources, the C wrapper and the per target builds, and both trees read the one dist |
| translated from | `../recastnavigation-Beef/src/{Recast,Detour,DetourCrowd,DetourTileCache,DebugUtils}.bf`, declaration for declaration, against the wrapper's own headers |

## THE C WRAPPER IS THE BINDING SURFACE, and that is the thing to know first

Recast and Detour are C++: `rcContext`, `dtNavMesh`, `dtNavMeshQuery`, `dtCrowd`, `dtTileCache`
and `duDebugDraw` are classes, three of them with virtual methods a caller is meant to override.
None of that crosses a P/Invoke. So `../recastnavigation-Beef/recastnavigation-c` wraps the four
tiers in flat C, every function prefixed `C_`, and **that wrapper is what this binds**: the
entry points here are the wrapper's, the structures are the wrapper's own, and the shapes below
are consequences of the wrapper rather than of Recast.

One shared library, not four: the wrapper's CMake builds `recastnavigation-c` combined
(`-DBUILD_COMBINED=ON`, see `Dependencies/build-shared.ps1`), so all five files name the same
`LibraryName`.

## Five divergences, each with its reason

**One declaration per entry point.** The Beef declared every function twice: a `C_rcX` extern
and an `rcX` forwarder that called it, about 300 lines of forwarding across the five files. That
earned its place there, because Beef's `[CLink]` takes the symbol from the declaration's own
name, so a caller writing `rcX` needed something called `rcX`. C# names the symbol separately, so
each declaration here is called `rcX` and says `EntryPoint = "C_rcX"`. Same public surface as the
Beef's, half the lines, and no pair to keep in step.

**Handles are opaque struct pointers, not `void*`.** The Beef typealiased each handle to `void*`.
The wrapper's header does better than that already (`typedef struct rcContext_s* rcContextHandle`),
and this follows the header: `rcContextOpaque*`, `dtNavMeshOpaque*`, `dtCrowdOpaque*` and the
rest. A heightfield passed where a contour set belongs is then a compile error rather than a
crash inside native code. The `Opaque` suffix is there because the unsuffixed names are the
C++ classes' and would read as if this bound them.

**Bitfields are a word and properties.** `rcSpan` (13, 13 and 6 bits), `rcCompactCell` (24 and 8)
and `rcCompactSpan` (24 and 8) are C bitfields sharing one 32 bit word. C# has no bitfields at
all, so the word is a private field and each member is a property over it, packed from the low
bit in declaration order as the C compiler packs them. The Beef said the same thing with its own
`[Bitfield]` attribute. **This is the one shape where being wrong is silent**: a field per member
would put `next` at the wrong offset and every walk of a span column would read garbage, so the
suite checks the sizes AND round trips the packing through the library itself (`rcSetCon` writes,
`rcGetCon` reads, and the managed properties see what native code wrote).

**Fixed arrays are `[InlineArray]`.** A Beef `float[3]` is inline storage and a C# array is a
reference, so `rcConfig.bmin`, `dtMeshHeader.bmin`, `dtOffMeshConnection.pos` and the rest are
`[InlineArray]` structs (`rcFloat3`, `dtFloat2`, `dtFloat6`, `dtUShort3`, `dtPolyIndices`). Same
reasoning as the matrices in `Core/Math` and meshoptimizer's coverage triple, and the suite pins
`sizeof(rcConfig)` because an array would have changed every offset after the first bounds.

**`int` becomes `nuint` where the C is `size_t`.** `rcAlloc`, `dtAlloc` and the tile cache's
allocator take a Beef `int`, which is 64 bit and matched `size_t` by accident of the platform;
here they take `nuint`, which matches it by definition.

## What the suite pins

Nine cases, and they BUILD A NAVIGATION MESH rather than calling entry points to see that they
return. A binding's mistakes are sizes, strides and argument positions, and every one of those
surfaces as a stage that quietly produces nothing: an empty heightfield, a mesh with no
polygons, a path of length zero. The fixture is a 10 by 10 floor of two triangles, which is the
smallest world with a path in it.

- the three bitfield structures are the C ones' size, and each field holds its full range;
- the LIBRARY agrees about where those bits are: four neighbours written by `rcSetCon` read back
  through `rcGetCon` and through the managed `con`, with `y`, `reg` and `h` untouched either side;
- `rcConfig` is 92 bytes, and the inline arrays are their own sizes;
- a context times what it is told to, and answers -1 for a label never timed;
- the whole build goes through: the grid is the bounds over the cell size, a floor rasterises to
  one span per column over the whole grid, the compact heightfield keeps them, the distance field
  appears only when asked for, one flat floor traces to exactly ONE closed contour, and the
  polygon mesh covers the floor in world units with every polygon walkable;
- that mesh becomes one Detour tile whose header carries `DT_NAVMESH_MAGIC`, the version and the
  polygon count, and a query over it finds both corners, walks a corridor between them,
  straightens it to points that start and end where asked with the END flag on the last, and
  measures the wall from the middle of the floor at between two and five and a half metres;
- a crowd takes an agent, snaps its target through the crowd's OWN query (which is what that
  accessor exists for), and 60 steps of steering leave it at least half a metre closer with its
  request still valid and corners to follow;
- a query filter keeps its include and exclude flags and its per area costs, and an area never
  set still costs 1;
- a tile cache initialises through the three DEFAULT collaborators the wrapper's factories
  return, keeps its parameters, and takes a cylinder obstacle that reads back as a cylinder of
  the right radius and height;
- the colour helpers agree with each other (`duRGBAf(1,1,1,1)` is `duRGBA(255,255,255,255)`, an
  alpha change leaves the colour, darkening keeps the alpha);
- and a debug draw sink of `[UnmanagedCallersOnly]` function pointers receives what the library
  draws: a wire box arrives as one batch of 24 vertices, and a grid as a batch of its own.

The last of those is the one that proves the drawing side at all, `duDebugDraw` being an abstract
class upstream: the primitives reach managed code or they reach nothing.
