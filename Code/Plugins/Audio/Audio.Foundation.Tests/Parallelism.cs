using Xunit.Sdk;
using Xunit.v3;

// THE BACKEND REGISTRY AND THE JOB SYSTEM ARE PROCESS WIDE: `AudioBackends` holds the active
// backend every engine opens, and `GlobalJobSystem` the workers a stream's fill runs on. The
// backend cases register a backend with no reverb, or start workers, for the length of a case, and
// an engine another class made meanwhile would open that backend or fill on those workers. The
// cases are quick, so the assembly runs one at a time, as the Beef suite did.
[assembly: Parallelization(Mode = ParallelMode.None)]
