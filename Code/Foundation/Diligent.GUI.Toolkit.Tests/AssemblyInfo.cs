using Xunit;

// THE WHOLE SUITE RUNS SEQUENTIALLY, which is what the Beef's test runner did and what these tests
// assume, for the same reason the GUI's own suite does: ElementTypes is process-wide, and every
// markup case here registers the GUI's and the toolkit's elements and then inflates one. Two
// classes doing that at once is a race, and it was a race that found this: the status bar's markup
// case passed alone and failed once the time axis suite ran beside it.
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]
