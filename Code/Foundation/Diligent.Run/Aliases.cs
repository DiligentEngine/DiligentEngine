// A run's id, which the Beef declared as `typealias RunId = uint64`. A C# using alias belongs to
// its file and a global one to its assembly, so this declares it for the module and a consumer
// that wants the short name declares it too (the tests LINK this file rather than keep a copy).
// A consumer that does not sees `ulong`, which is the same type.
global using RunId = System.UInt64;
