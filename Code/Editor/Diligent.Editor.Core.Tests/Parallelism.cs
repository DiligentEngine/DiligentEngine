using Xunit.Sdk;
using Xunit.v3;

// THE SUITE RUNS SERIAL, assembly wide, for process-wide state two of its cases share.
//
// LateSettingsSectionTests registers a section type in the GLOBAL serializable registry and takes it
// out again, which is what a plugin's load and unload do; a case running beside it that reads or
// writes a settings store would see the type appear or vanish mid-read. The context and the
// thumbnail cases go through the global logger, which is one sink.
[assembly: Parallelization(Mode = ParallelMode.None)]
