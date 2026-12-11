using Xunit;

// THE WHOLE SUITE RUNS SEQUENTIALLY, which is what the Beef's test runner did and what this
// module's tests assume.
//
// xunit runs test CLASSES in parallel by default. The GUI has process-wide state that the cases
// reach: ElementTypes is the registry of element types, written by RegisterGuiElements and walked
// by StyleCheck and by every markup case that inflates an element. Two classes touching it at once
// is a race, and it was a race that found this: a registry suite passed alone and failed in the
// full run, and then a diagnostics suite failed the same way once seven more suites began loading
// markup.
//
// The alternative was to tag each suite that touches the registry into one collection, which is
// what this file replaces. That list would have to grow with every markup case ported, and a case
// that forgot the attribute would put the flake back; nothing warns. One collection for the
// assembly cannot be forgotten.
//
// The cost is parallelism across classes. The suite is a second's work, and a test that passes
// only sometimes is worth more than a second.
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]
