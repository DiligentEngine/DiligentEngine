// Boots the runtime and runs the sample's Main, which stands up the shell and the device and
// then hands the cadence to the browser.
//
// THE SAME MODULE AS THE TRIANGLE'S, down to the environment report, because the two fail the
// same way: an origin that is not a secure context, or a browser without WebGPU. What differs is
// what comes after a successful start, and this scene's data is preloaded into the package
// rather than fetched here, so there is nothing to stage from JS.
//
// The on screen console is installed by index.html BEFORE this module is fetched, so a failure
// to load or parse this file still reports. Everything here goes through console.*, which that
// capture mirrors onto the page.

import { dotnet } from './_framework/dotnet.js'

// The WebGPU backend's mid frame wait tripwire prints a C stack, and Chrome truncates
// Error.stack at ten frames by default: exactly deep enough to reach WaitIdle and stop BEFORE
// the frame that names the waiter the message is asking you to find.
Error.stackTraceLimit = 64;

const note = (text) => window.__log ? window.__log('note', text) : console.log(text);

// WHAT THE ENVIRONMENT IS, before anything is attempted. On a phone there are no devtools, so
// these four lines are the difference between "it does not work" and knowing why: the usual
// cause is the origin rather than the device.
note(`origin        ${location.origin}`);
note(`secureContext ${window.isSecureContext}`);
note(`navigator.gpu ${('gpu' in navigator) ? 'present' : 'ABSENT'}`);
note(`userAgent     ${navigator.userAgent}`);

const canvas = document.getElementById('canvas');

// The canvas BACKING size is what the swap chain renders at, and CSS only sets its displayed
// size. Without this the canvas stays at its default 300x150 backing store and everything is
// drawn into a fraction of the page. Capped at 2 so a high ratio display does not quadruple the
// pixel cost for no visible gain.
//
// The shell re-polls this size every frame and raises a Resized event when it moves, so a window
// resize needs nothing here but the new backing size.
function resize() {
  const ratio = Math.min(window.devicePixelRatio || 1, 2);

  // Never zero: a collapsed canvas would configure a zero size swap chain.
  canvas.width = Math.max(1, Math.floor(canvas.clientWidth * ratio));
  canvas.height = Math.max(1, Math.floor(canvas.clientHeight * ratio));
}

window.addEventListener('resize', resize);
resize();
note(`canvas        ${canvas.width}x${canvas.height} backing, dpr ${window.devicePixelRatio}`);
canvas.focus();

// REPORTED RATHER THAN THROWN. Stopping here with an exception loses the reason on a device with
// no console, and the reason is almost always one of two things, both named explicitly.
if (!('gpu' in navigator)) {
  if (!window.isSecureContext) {
    console.error(
      'No WebGPU: this page is NOT a secure context.\n'
      + 'navigator.gpu is declared [SecureContext], so it only exists on https, or on a\n'
      + 'loopback origin (localhost, 127.0.0.1, ::1). A LAN address over plain http is\n'
      + 'neither, which is why it is missing here rather than because of the browser.\n'
      + 'From a phone: adb reverse tcp:8099 tcp:8099, then open http://localhost:8099.');
  } else {
    console.error(
      'No WebGPU: the origin IS secure, so this browser does not expose WebGPU.\n'
      + 'A recent desktop Chrome or Edge is needed; mobile support is patchier.');
  }
} else {
  note('WebGPU is exposed, starting the runtime');

  try {
    // PLAIN create(). The .NET 11 loader has no withConsoleForwarding: the builder exposes
    // withConfig, withDiagnosticTracing, withRuntimeOptions and the rest, and nothing of that
    // name, so calling it threw "dotnet.withConsoleForwarding is not a function" before the
    // runtime was ever asked to start. Managed stdout reaches the browser console without it.
    //
    // THE PRELOADED PACKAGE IS FETCHED FROM THE SITE ROOT, not from _framework, and a
    // withModuleConfig locateFile does NOT redirect it: .NET's loader builds its own module
    // config and the generated loader ends up asking for the bare name, which resolves against
    // the document. So the package is published at the root as well, and the project's copy
    // target puts it there.
    // THE PAGE AWAITS THE DEVICE, and the engine adopts it: requesting one from inside wasm
    // cannot complete, every WebGPU future resolving from a microtask that cannot run while
    // wasm spins. See RHI.WebGPU's WebGpuApi.TryGetPreinitializedDevice.
    const adapter = await navigator.gpu.requestAdapter({ powerPreference: 'high-performance' });
    if (!adapter) { throw new Error('requestAdapter returned null'); }
    const device = await adapter.requestDevice();

    // An adopted device carries these from the page: both belong to a device's creation, and
    // this one was created here rather than by the backend.
    device.lost.then((info) => console.error(`device lost: ${info.reason} ${info.message}`));
    device.onuncapturederror = (e) => console.error(`uncaptured: ${e.error.message}`);

    const { runMain } = await dotnet
      .withModuleConfig({ preinitializedWebGPUDevice: device })
      .create();

    // Main ENDS once the frame loop is handed over, so this returns while frames keep coming.
    const exit = await runMain();
    note(`managed Main returned ${exit}`);
  } catch (e) {
    console.error('the runtime failed to start: ' + (e && (e.stack || e.message) ? (e.stack || e.message) : String(e)));
  }
}
