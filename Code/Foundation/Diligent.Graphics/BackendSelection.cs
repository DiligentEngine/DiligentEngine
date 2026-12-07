using System;

namespace Diligent.Graphics;

/// The shared command line backend scan.
///
/// ONE implementation for every executable, samples, sandboxes and tools alike, so a built binary
/// can be pointed at whichever backend a machine has rather than needing a build per backend.
/// Anything unrecognised passes through untouched: this owns no arguments but its own.
public static class BackendSelection
{
    public static BackendType FromArguments(string[]? args,
        BackendType fallback = BackendType.Vulkan)
    {
        if (args == null)
        {
            return fallback;
        }

        foreach (string argument in args)
        {
            switch (argument)
            {
                case "--vulkan":
                case "--vk":
                    return BackendType.Vulkan;
                case "--dx12":
                case "--d3d12":
                    return BackendType.DX12;
                case "--webgpu":
                case "--wgpu":
                    return BackendType.WebGPU;
                case "--null-gpu":
                    return BackendType.Null;
                default:
                    break;
            }
        }

        return fallback;
    }
}
