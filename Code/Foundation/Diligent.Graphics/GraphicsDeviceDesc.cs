using Diligent.RHI;

namespace Diligent.Graphics;

/// How the shared GPU is brought up.
///
/// `default` is NOT this: a C# struct runs no field initialisers for it, so a defaulted descriptor
/// asks for the Vulkan backend by accident (it is zero), no validation, and ZERO frames in flight.
/// Create is where the defaults live, as WindowSettings.Create is for a window.
public struct GraphicsDeviceDesc
{
    public BackendType Backend;

    /// Both the RHI's own validation wrapper and the backend's layers.
    ///
    /// Follows the build config: ON for a dev build, which is there to catch API misuse, and OFF
    /// for an optimized one, which is there to measure. A host overrides it either way, and
    /// ValidationSelection reads the command line flags that do so.
    public bool EnableValidation;

    /// How far ahead of the GPU the CPU may run.
    public uint FramesInFlight;

    public DeviceFeatures RequiredFeatures;

    /// The defaults: Vulkan, two frames in flight, and validation following the build config.
    ///
    /// The Beef wrote the validation default under `#if RELEASE`; C# defines DEBUG for a debug
    /// build, so the test is inverted rather than renamed.
    public static GraphicsDeviceDesc Create() => new GraphicsDeviceDesc
    {
        Backend = BackendType.Vulkan,
#if DEBUG
        EnableValidation = true,
#else
        EnableValidation = false,
#endif
        FramesInFlight = 2,
        RequiredFeatures = default,
    };

    /// The device a desktop executable's command line asks for: the backend (BackendSelection) and
    /// the validation layer (ValidationSelection) over the config's default. The one call every
    /// entry makes, so a flag one executable honours, every executable honours.
    public static GraphicsDeviceDesc FromArguments(string[]? args)
    {
        GraphicsDeviceDesc desc = Create();
        desc.Backend = BackendSelection.FromArguments(args);
        desc.EnableValidation = ValidationSelection.FromArguments(args, desc.EnableValidation);
        return desc;
    }
}
