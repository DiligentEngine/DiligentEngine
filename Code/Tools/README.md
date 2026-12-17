# Tools

Executables: the editor, the cook, the exporter, the MCP host.

## perf-scenes.sh: the renderer's measured scenes

`Code/Tools/perf-scenes.sh <label>` runs the stress scenes the performance pass compares
(`Documentation/Specs/performance-pass.md`) in the Release build and prints a table of frame and
GPU time, the recording scopes, draws and binds: unique, shared, masked and multi-material spheres,
skinned characters, each on the retained mesh scene and on per frame extraction, and one run with
GPU validation. Build `Diligent.Samples.RenderStressTest` and `Diligent.Samples.AnimStressTest` in
Release first; results land in `.test-scratch/perf/<label>/`. `PAUSE=30` waits that many seconds
before each scene, for a machine that runs hot.
