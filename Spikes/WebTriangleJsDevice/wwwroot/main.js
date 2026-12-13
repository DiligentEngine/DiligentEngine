// The spike's entry. THE ONE IDEA: await the adapter and the device HERE, in JavaScript, and hand
// the device to the runtime through Module.preinitializedWebGPUDevice. emdawnwebgpu's
// emscripten_webgpu_get_device() imports that object into the C handle space, so managed code
// receives a live WGPUDevice and never waits on a future. No asyncify, no JSPI.

import { dotnet } from './_framework/dotnet.js'

const log = (kind, text) => {
  const el = document.getElementById('log');
  if (el) {
    const line = document.createElement('div');
    line.className = kind;
    line.textContent = text;
    el.appendChild(line);
  }
  (kind === 'err' ? console.error : console.log)(text);
};

log('note', `origin ${location.origin}, secureContext ${window.isSecureContext}`);

if (!('gpu' in navigator)) {
  log('err', window.isSecureContext
    ? 'No WebGPU: this browser does not expose it. A recent Chrome or Edge is needed.'
    : 'No WebGPU: not a secure context. Use localhost or https.');
} else {
  try {
    // The awaiting that wasm cannot do. Both of these are promises, and resolving them here is
    // exactly what spares the module a suspend mechanism.
    const adapter = await navigator.gpu.requestAdapter();
    if (!adapter) { throw new Error('requestAdapter returned null'); }
    const device = await adapter.requestDevice();
    log('good', 'adapter and device resolved in JavaScript');

    device.lost.then((info) => log('err', `device lost: ${info.reason} ${info.message}`));
    device.onuncapturederror = (e) => log('err', `uncaptured: ${e.error.message}`);

    // NO runMain. The managed entry does nothing; the page calls the exports instead, so
    // nothing takes .NET's exit path and the runtime stays alive for the loop below.
    const { getAssemblyExports, getConfig } = await dotnet
      .withModuleConfig({ preinitializedWebGPUDevice: device })
      .create();

    const exports = await getAssemblyExports(getConfig().mainAssemblyName);
    const spike = exports.Diligent.Spikes.WebTriangleJsDevice.Program;

    const status = spike.Init();
    if (status !== 0) {
      log('err', `Init returned ${status}`);
    } else {
      log('good', 'initialised, driving Frame from requestAnimationFrame');

      // THE PATH THE ONE SHOT VERSION SKIPPED: a frame per animation frame, each one acquiring
      // the canvas texture again and submitting against it. The browser composites when this
      // callback returns, which is why nothing presents explicitly.
      const tick = () => {
        spike.Frame();
        requestAnimationFrame(tick);
      };
      requestAnimationFrame(tick);
    }
  } catch (e) {
    log('err', 'spike failed: ' + (e && (e.stack || e.message) ? (e.stack || e.message) : String(e)));
  }
}
