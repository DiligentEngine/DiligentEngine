using Xunit.Sdk;
using Xunit.v3;

// THE SCENE'S LIVE LIST IS PROCESS WIDE: `Scene.Live` holds a weak reference to every scene made,
// and `Scene.CollectLiveResourceIds` (what a resource manager's holder calls on a collection) walks
// each one's systems, which the engine documents as the main thread's. Classes running in parallel
// break that: a manager collecting garbage in one case walked another case's scene while it was
// still adding systems, and the walk threw "Collection was modified". The cases are quick, so the
// assembly runs one at a time rather than the engine growing a lock for a contract it states.
[assembly: Parallelization(Mode = ParallelMode.None)]
