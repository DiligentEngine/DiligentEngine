using System.Runtime.Versioning;

// WINDOWS ONLY, stated for the whole assembly rather than on each type.
//
// Every entry point here is in a Windows system library, and the newer device interfaces the
// mesh and ray tracing pipelines query for carry a platform floor of their own: without this
// the analyser reports each call site as reachable on platforms where the API does not exist.
// The Beef said the same thing with `#if BF_PLATFORM_WINDOWS` around all 40 of its sources;
// Win32-Net.Tests sets this same attribute for the same reason.
[assembly: SupportedOSPlatform("windows10.0.17763.0")]
