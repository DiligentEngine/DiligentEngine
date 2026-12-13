// The browser side of the wgpu binding: the module anchor, and the twenty five wgpu-native
// extensions a browser has no implementation of.
//
// THE FILE NAME IS LOAD BEARING. wgpu.Net declares every entry point as
// `[LibraryImport("wgpu_native")]`, which on a desktop resolves to wgpu-native's shared
// library. A browser has no such library: WebGPU comes from navigator.gpu through
// emdawnwebgpu, whose symbols are LINKED INTO the wasm module. Mono's wasm build decides which
// P/Invoke modules to put in its generated table from the FILE NAMES of the native files being
// linked (`_WasmPInvokeModules` is `%(_WasmNativeFileForLinking.FileName)`; see
// WasmApp.Common.targets' _GenerateManagedToNative). Without a native file called wgpu_native,
// no `wgpu_native` module is tabled, every wgpu import is left unresolved, and the backend
// fails at its first call with nothing in the build to show why: a published bundle contains no
// wgpu symbol at all.
//
// So this file exists first of all to be NAMED, and the standard entry points its name admits
// are then satisfied by the emdawnwebgpu port the project links with --use-port.
//
// WHAT THE STUBS ARE FOR, and the thing to understand before changing any of this. Twenty five
// of wgpu.Net's entry points are wgpu-native EXTENSIONS that emdawnwebgpu does not provide, and
// the backend never calls one in a browser: WebGpuApi.NativeOnly puts every call behind
// `OperatingSystem.IsBrowser()`. That guard is a RUN TIME check, deliberately, so that one
// assembly serves both hosts. Mono's table, though, is generated from the assemblies as they
// are after trimming, and the generator does not care who calls what: an import that survives
// into the assembly is tabled, and a tabled import is a symbol wasm-ld must resolve.
//
// A PUBLISH TRIMS, so ILLink removes the guarded calls, the imports go with them, and the
// twenty never reach the table: that is why `dotnet publish` has always linked. A plain
// `dotnet build` does not trim, every import is tabled, and the link then fails with exactly
// these twenty five undefined symbols. Measured both ways on 2026-12-13.
//
// HOW THE SET OF TWENTY FIVE WAS FOUND, because reading it off a failing link is the wrong way
// and the first attempt here did exactly that: wasm-ld stops reporting after twenty, so the
// error list is a sample rather than the set, and stubbing it leaves five more behind. The set
// is a DIFFERENCE, taken over the two things that decide it: every wgpu entry point in Mono's
// generated pinvoke-table.h (228), less everything the port actually defines, which is the
// symbols in its archive (libemdawnwebgpu-*.a) plus the names its JS library implements
// (library_webgpu.js), 203 together. The remainder is these twenty five, and it matched the
// link's own complaints exactly. Not the port's webgpu.h: it DECLARES immediates, which this
// port build does not implement, so a header comparison answers three short.
//
// Hence the stubs. They cost 20 functions nothing calls, they make BOTH configurations link,
// and each one ABORTS rather than returning a plausible value, because a call arriving here is
// the IsBrowser guard having failed and a silent zero would turn that into a rendering puzzle
// somewhere else. The signatures are not invented: they are the declarations Mono's
// pinvoke-table.h emits for these imports, copied from a failing link's own generated table,
// because a definition whose signature differs from the table's declaration is a wasm function
// signature mismatch rather than a resolution.
//
// NOT A PLACE TO ADD A REAL IMPLEMENTATION. If a browser ever needs one of these, it needs it
// in emdawnwebgpu or in the backend's web path, not here.

#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>

// A translation unit may not be empty, and the anchor stays: it is what the comment above is
// about, and it keeps the file meaningful even if every stub below one day goes away.
int DiligentWgpuNativeModuleAnchor(void);

int DiligentWgpuNativeModuleAnchor(void)
{
    return 0;
}

// Loud, named and final. See above for why this is not a return 0.
//
// _Noreturn is what lets each stub below end here rather than returning a value it has no
// honest value for: without it every non void stub warns that it returns nothing.
static _Noreturn void DiligentWgpuNativeAbsent(const char *name)
{
    fprintf(stderr,
        "wgpu-native extension %s was called in a browser, which has no implementation of it. "
        "The call should have been behind WebGpuApi.NativeOnly's IsBrowser guard.\n",
        name);
    abort();
}

void wgpuCommandEncoderClearTexture(void *encoder, void *texture, void *range)
{
    DiligentWgpuNativeAbsent("wgpuCommandEncoderClearTexture");
}

void wgpuComputePassEncoderBeginPipelineStatisticsQuery(void *encoder, void *querySet,
    uint32_t queryIndex)
{
    DiligentWgpuNativeAbsent("wgpuComputePassEncoderBeginPipelineStatisticsQuery");
}

void wgpuComputePassEncoderEndPipelineStatisticsQuery(void *encoder)
{
    DiligentWgpuNativeAbsent("wgpuComputePassEncoderEndPipelineStatisticsQuery");
}

void wgpuComputePassEncoderSetImmediates(void *encoder, uint32_t offset, void *data, void *size)
{
    DiligentWgpuNativeAbsent("wgpuComputePassEncoderSetImmediates");
}

void *wgpuDeviceCreateShaderModuleSpirV(void *device, void *descriptor)
{
    DiligentWgpuNativeAbsent("wgpuDeviceCreateShaderModuleSpirV");
}

void *wgpuDeviceCreateShaderModuleTrusted(void *device, void *descriptor, uint64_t flags)
{
    DiligentWgpuNativeAbsent("wgpuDeviceCreateShaderModuleTrusted");
}

void *wgpuDeviceGetNativeMetalDevice(void *device)
{
    DiligentWgpuNativeAbsent("wgpuDeviceGetNativeMetalDevice");
}

uint32_t wgpuDevicePoll(void *device, uint32_t wait, void *submissionIndex)
{
    DiligentWgpuNativeAbsent("wgpuDevicePoll");
}

uint32_t wgpuDeviceStartGraphicsDebuggerCapture(void *device)
{
    DiligentWgpuNativeAbsent("wgpuDeviceStartGraphicsDebuggerCapture");
}

void wgpuDeviceStopGraphicsDebuggerCapture(void *device)
{
    DiligentWgpuNativeAbsent("wgpuDeviceStopGraphicsDebuggerCapture");
}

void wgpuGenerateReport(void *instance, void *report)
{
    DiligentWgpuNativeAbsent("wgpuGenerateReport");
}

uint32_t wgpuGetVersion(void)
{
    DiligentWgpuNativeAbsent("wgpuGetVersion");
}

void *wgpuInstanceEnumerateAdapters(void *instance, void *options, void *adapters)
{
    DiligentWgpuNativeAbsent("wgpuInstanceEnumerateAdapters");
}

void *wgpuQueueGetNativeMetalCommandQueue(void *queue)
{
    DiligentWgpuNativeAbsent("wgpuQueueGetNativeMetalCommandQueue");
}

float wgpuQueueGetTimestampPeriod(void *queue)
{
    DiligentWgpuNativeAbsent("wgpuQueueGetTimestampPeriod");
}

uint64_t wgpuQueueSubmitForIndex(void *queue, void *commandCount, void *commands)
{
    DiligentWgpuNativeAbsent("wgpuQueueSubmitForIndex");
}

void wgpuRenderBundleEncoderSetImmediates(void *encoder, uint32_t offset, void *data, void *size)
{
    DiligentWgpuNativeAbsent("wgpuRenderBundleEncoderSetImmediates");
}

void wgpuRenderPassEncoderBeginPipelineStatisticsQuery(void *encoder, void *querySet,
    uint32_t queryIndex)
{
    DiligentWgpuNativeAbsent("wgpuRenderPassEncoderBeginPipelineStatisticsQuery");
}

void wgpuRenderPassEncoderEndPipelineStatisticsQuery(void *encoder)
{
    DiligentWgpuNativeAbsent("wgpuRenderPassEncoderEndPipelineStatisticsQuery");
}

void wgpuRenderPassEncoderMultiDrawIndexedIndirectCount(void *encoder, void *buffer,
    uint64_t offset, void *countBuffer, uint64_t countBufferOffset, uint32_t maxCount)
{
    DiligentWgpuNativeAbsent("wgpuRenderPassEncoderMultiDrawIndexedIndirectCount");
}

void wgpuRenderPassEncoderMultiDrawIndirectCount(void *encoder, void *buffer, uint64_t offset,
    void *countBuffer, uint64_t countBufferOffset, uint32_t maxCount)
{
    DiligentWgpuNativeAbsent("wgpuRenderPassEncoderMultiDrawIndirectCount");
}

void wgpuRenderPassEncoderSetImmediates(void *encoder, uint32_t offset, void *data, void *size)
{
    DiligentWgpuNativeAbsent("wgpuRenderPassEncoderSetImmediates");
}

void wgpuSetLogCallback(void *callback, void *userdata)
{
    DiligentWgpuNativeAbsent("wgpuSetLogCallback");
}

void wgpuSetLogLevel(int32_t level)
{
    DiligentWgpuNativeAbsent("wgpuSetLogLevel");
}

void *wgpuTextureGetNativeMetalTexture(void *texture)
{
    DiligentWgpuNativeAbsent("wgpuTextureGetNativeMetalTexture");
}
