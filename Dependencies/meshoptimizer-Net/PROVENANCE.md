# meshoptimizer.Net

| | |
|---|---|
| upstream | [meshoptimizer](https://github.com/zeux/meshoptimizer) v1.2, `MESHOPTIMIZER_VERSION 1020`, by Arseny Kapoulkine |
| licence | MIT (`meshoptimizer/LICENSE.md`) |
| native half | HERE, moved in when the Beef binding was deleted. `build-native.sh` builds `meshoptimizer` for every target |
| translated from | `meshoptimizer-Beef/src/meshoptimizer.bf`, in git history, declaration for declaration |

## TRIMMED VENDORING, and why that is the thing to know

The vendoring is index and vertex optimisation (vcache, overdraw and vfetch plus the remap
generators), simplification, and the analyzers. **No codecs, clusterizer, meshlets or
stripifier.**

So this file declares only what the vendored translation units **define**. The upstream header
declares a great deal more, and binding any of it would compile happily and fail at **link time on
the first call**, which is a much worse place to find out. The Beef's set was taken from `nm` over
the built archive rather than from the header, and this is that set.

Sizes are `nuint` (`size_t`) and indices are `uint` throughout, matching the C API.

## One shape the C# changes

`meshopt_CoverageStatistics.coverage` was a Beef `float[3]`, which is inline storage. C#'s
counterpart is an `[InlineArray]`, here `CoverageTriple`, so `coverage[i]` reads as the Beef wrote
it and the struct stays 16 bytes with the `extent` after it. Same reasoning as the matrices in
`Core/Math`, recorded in the divergences.

## What the suite pins

Eight cases on a generated grid mesh. A grid is the right fixture: a known vertex and triangle
count, duplicate positions to weld, a topological border for the lock options, and enough
triangles that the optimisers and the simplifier have something to do.

Everything asserted is a **property of the result** rather than an exact ordering, because the
orderings are the library's business and upstream is free to change them. What a binding can get
wrong is a size, a stride or an argument's position, and all three show up as a count that does
not add up:

- the version constant still matches the vendoring;
- an unwelded grid of 96 vertices welds to the 25 corner lattice, and both remap appliers move
  the data without inventing any: every triangle still names the same positions;
- the cache optimiser is a **permutation** of the triangles, checked as sorted corner triples, and
  the analyzer's ACMR and ATVR both go down;
- the fetch optimiser reorders the vertex buffer, rewrites the indices in place, keeps every
  vertex a used mesh uses, and still describes the same geometry;
- the simplifier reaches its target index count, returns whole triangles, writes its error, and
  `simplifyScale` gives the factor that turns that relative error into world units;
- `LockBorder` constrains it, so the locked run cannot end with fewer triangles than the free
  one, which is the options flag reaching the library;
- the shadow index buffer welds by POSITION alone, which is the case where `vertex_size` and
  `vertex_stride` are different arguments and a swap would weld the wrong thing;
- and the four analyzers return their structs BY VALUE with values that are not merely right but
  possible: overfetch and overdraw at least one, pixels shaded at least pixels covered, and a flat
  grid in XY covering along Z and nothing along X or Y, which is also the proof the inline array
  of three floats reads in order.
