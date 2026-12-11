using Xunit;

namespace Diligent.Engine.Run.Tests;

/// The saves cases write under `scratch_saves/` and `scratch_run_save/`, and the engine's file
/// system helpers are process wide, so these do not overlap.
[CollectionDefinition("RunSaves", DisableParallelization = true)]
public sealed class RunSavesCollection;
