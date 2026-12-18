using Xunit.Sdk;
using Xunit.v3;

// THE SUITE RUNS SERIAL, assembly wide, and it is three separate reasons rather than a
// convenience.
//
// THE RUN SERVICE CONTRIBUTIONS ARE PROCESS WIDE, and that is the one that bites hardest.
// `RunServiceContributions.Global` keeps the live runs in a plain list: a run adds itself as it is
// made and `Add` walks that list to install a contribution into every run already alive. A real
// host does both on its main thread (an application configures, a plugin host loads), so the
// engine needs no lock; xunit runs test CLASSES in parallel, and a class constructing an
// ApplicationRun while another adds a contribution races on that list. MEASURED: the contribution
// case passed three runs out of three alone and failed under load, twice, with its service
// missing from a run that was alive before the contribution was added, which is a lost add rather
// than a missed install.
//
// THE SOCKET CASES wait for a peer in bounded millisecond loops, so three of them racing on one
// machine starve each other's loops; each passes alone in under a second.
//
// THE SAVES WRITE TO A SCRATCH FOLDER under the suite's working directory, and two cases sharing
// a folder is a flake waiting to happen.
[assembly: Parallelization(Mode = ParallelMode.None)]
