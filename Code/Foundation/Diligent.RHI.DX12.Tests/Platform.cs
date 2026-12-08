using System.Runtime.Versioning;

// WINDOWS ONLY, as the backend it tests declares: without this the analyser reports every
// call site as reachable on platforms where Direct3D 12 does not exist. Win32-Net.Tests sets
// the same attribute for the same reason.
[assembly: SupportedOSPlatform("windows10.0.17763.0")]
