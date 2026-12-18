using Xunit.Sdk;
using Xunit.v3;

// THE TRACK KINDS ARE PROCESS WIDE: `SequenceTracks` keeps one list of kinds, and the cases that
// stand in for a plugin register a kind and take it back while others read the list or register
// the built in kinds. Classes running in parallel would mutate that list under each other, so the
// assembly runs one at a time, as the Beef suite did.
[assembly: Parallelization(Mode = ParallelMode.None)]
