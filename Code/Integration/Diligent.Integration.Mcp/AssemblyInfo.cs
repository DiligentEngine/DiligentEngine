using Xunit.Sdk;
using Xunit.v3;

// ONE CLASS AT A TIME in this assembly, where xunit runs classes in parallel by default.
//
// These suites drive process wide state that the Beef's runner never ran two of at once: the
// global logger (which scene_validate itself swaps while it captures a scene's lines), the global
// serializable registry, the scene module contributions, the sequence track kinds and each
// server's path policy over the one working directory. Two classes at once see each other's.
[assembly: Parallelization(Mode = ParallelMode.None)]
