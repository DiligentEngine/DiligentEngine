// A run's id. Diligent.Run declares the same alias for itself: a C# using alias belongs to its
// assembly, so a consumer that wants the short name declares it too, as that file says. It is
// `ulong` either way.
global using RunId = System.UInt64;
