// THE FILE NAME IS THE POINT, not the contents.
//
// wgpu.Net declares every entry point as `[LibraryImport("wgpu_native")]`, which on a desktop
// resolves to wgpu-native's shared library. A browser has no such library: WebGPU comes from
// navigator.gpu through emdawnwebgpu, whose symbols are LINKED INTO the wasm module.
//
// Mono's wasm build decides which P/Invoke modules to put in its generated table from the FILE
// NAMES of the native files being linked (`_WasmPInvokeModules` is
// `%(_WasmNativeFileForLinking.FileName)`; see WasmApp.Common.targets' _GenerateManagedToNative).
// Without a native file called wgpu_native, no `wgpu_native` module is tabled, every wgpu import
// is left unresolved, and the backend fails at its first call with nothing in the build to show
// why: a published bundle contains no wgpu symbol at all.
//
// So this file exists to be NAMED. It compiles to an object that contributes nothing, its name
// registers the module, and the symbols the table then wants are satisfied by the emdawnwebgpu
// port the project links with --use-port.
//
// This belongs with the binding rather than with one sample, and it is a candidate for
// Dependencies/wgpu-Net once a second web host wants it.

// A translation unit may not be empty, and an unused static would warn.
int DiligentWgpuNativeModuleAnchor(void);

int DiligentWgpuNativeModuleAnchor(void)
{
    return 0;
}
