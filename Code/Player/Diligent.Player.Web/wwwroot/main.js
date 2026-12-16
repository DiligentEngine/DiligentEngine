// The player's boot: everything the game needs that only the page can wait for, then the runtime
// and Main.
//
// NOTHING INSIDE WASM CAN WAIT ON THE BROWSER: every WebGPU future, every fetch and IndexedDB
// itself resolve from the event loop, which cannot run while wasm does, and no suspend mechanism
// links against this runtime. So the page does each wait here, before Main, and Main finds
// everything in place:
//
// - the device, requested with what the backend would ask for and adopted by it;
// - the user data directory (saves, settings) mounted over IndexedDB and loaded;
// - the dist, fetched into the working directory: the manifest, the content pak this adapter can
//   read (fetched as Content.pak, so the loader opens the name it always opens), and the data
//   root's marker and shader pack, the same layout a desktop dist has beside its player.
//
// The loading card and the trace are index.html's (globals: loading, trace, browserHelp).

import { dotnet } from './_framework/dotnet.js'

// Where the user data lives in the browser's filesystem. The engine's user data directory is
// XDG_DATA_HOME's, as on Linux, so the page names it and the engine finds it by its one rule.
const userDataRoot = '/userdata';

// The content paks a web export makes: one per compressed texture family, since the two do not
// overlap and shipping both to everyone doubles the download. BC first: it is the desktop family.
const contentVariants = [
  ['texture-compression-bc', 'Content-bc.pak'],
  ['texture-compression-astc', 'Content-astc.pak'],
];

// The features the backend asks for when it makes a device itself, wherever the adapter has them.
// An adopted device has only what the page asked for, so the page asks for the same.
const wantedFeatures = ['timestamp-query', 'texture-compression-bc', 'texture-compression-astc',
  'depth-clip-control', 'float32-filterable'];

const cannotRun = 'Sorry, this game cannot run here. It needs WebGPU, and your browser cannot use ' +
  'it on this computer right now. ';

// The engine's log reaches the console through stdout; with ?trace the lines that matter go to
// the panel too, as the warnings and errors already do.
if (trace) {
  const log = console.log.bind(console);
  console.log = function (...parts) {
    log(...parts);
    const text = parts.join(' ');
    if (/Ui|Input|WebGpu|\[(Warning|Error|Critical)\]/.test(text)) { trace(text); }
  };
}

async function requestDevice() {
  const adapter = await navigator.gpu.requestAdapter({ powerPreference: 'high-performance' });
  if (!adapter) { return null; }

  // The adapter's own limits, wholesale, as the backend asks: always legal, and they unlock the
  // real texture size and buffer ceilings.
  const requiredLimits = {};
  for (const key in adapter.limits) { requiredLimits[key] = adapter.limits[key]; }
  const requiredFeatures = wantedFeatures.filter((feature) => adapter.features.has(feature));
  const device = await adapter.requestDevice({ requiredFeatures, requiredLimits });

  // An adopted device carries these from the page: both belong to a device's creation.
  device.lost.then((info) => console.error(`device lost: ${info.reason} ${info.message}`));
  device.onuncapturederror = (e) => console.error(`uncaptured: ${e.error.message}`);
  return device;
}

// Fetches one file of the dist into the filesystem; false when the server has no such file.
async function fetchInto(FS, source, destination) {
  const response = await fetch(source);
  if (!response.ok) { return false; }
  const bytes = new Uint8Array(await response.arrayBuffer());
  const slash = destination.lastIndexOf('/');
  if (slash > 0) { FS.mkdirTree(destination.substring(0, slash)); }
  FS.writeFile(destination, bytes);
  return true;
}

async function stageDist(FS, device) {
  const required = ['player.xml', 'Data/.dataroot', 'Data/Engine/Shaders/shaders.dpak'];
  for (const name of required) {
    if (!await fetchInto(FS, name, name)) {
      throw new Error(`could not fetch '${name}': is it next to the page?`);
    }
  }

  // The pak this device reads; a single-pak dist (or a device with neither family) gets
  // Content.pak as it is.
  for (const [feature, pak] of contentVariants) {
    if (device.features.has(feature) && await fetchInto(FS, pak, 'Content.pak')) {
      console.log(`content: ${pak}`);
      return;
    }
  }

  if (!await fetchInto(FS, 'Content.pak', 'Content.pak')) {
    throw new Error('the dist has no content pak this device can read');
  }
}

// Mounts the user data root over IndexedDB and loads what an earlier visit stored. A browser that
// refuses IndexedDB (a private window) keeps the directory in memory for the page.
async function mountUserData(FS) {
  FS.mkdirTree(userDataRoot);
  try {
    FS.mount(FS.filesystems.IDBFS, {}, userDataRoot);
  } catch (error) {
    console.warn('saves will last this page only: ' + error);
    return;
  }

  await new Promise((resolve) => FS.syncfs(true, (error) => {
    if (error) {
      console.warn('saves will last this page only: ' + error);
    } else {
      globalThis.diligentUserDataPersistent = true;
    }
    resolve();
  }));
}

async function boot() {
  if (!navigator.gpu) {
    loading.fail('Sorry, this game cannot run in this browser. It needs WebGPU, which this ' +
      'browser does not have. ' + browserHelp);
    return;
  }

  let device;
  try {
    device = await requestDevice();
  } catch (error) {
    console.error('requestDevice failed: ' + error);
  }
  if (!device) {
    loading.fail(cannotRun + browserHelp);
    return;
  }

  loading.stage = 'Downloading the engine';
  loading.show();
  const runtime = await dotnet
    .withModuleConfig({ preinitializedWebGPUDevice: device })
    .withEnvironmentVariable('XDG_DATA_HOME', userDataRoot)
    .create();
  const FS = runtime.Module.FS;

  await mountUserData(FS);
  loading.stage = 'Downloading the game';
  loading.show();
  await stageDist(FS, device);

  loading.stage = 'Starting the game';
  loading.show();

  // Main ENDS once the frame loop is handed over, so this returns while frames keep coming.
  const exit = await runtime.runMain();
  if (exit !== 0) { console.error(`the player's Main returned ${exit}`); }
}

boot().catch((error) => {
  console.error('the game stopped while loading: ' + (error && (error.stack || error.message) || error));
  loading.fail('Sorry, something went wrong while loading the game.', true);
});
