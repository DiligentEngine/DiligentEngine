using System;
using Xunit;

namespace Diligent.RHI.WebGPU.Tests;

/// The backend standing itself up on a real machine: an instance, the adapters behind it, and
/// what they say about themselves.
public sealed unsafe class BackendTests
{
    /// Brings a backend up, or reports that this machine has no usable WebGPU. Every case
    /// skips rather than fails in that event, the way the Vulkan suites do, so a headless
    /// runner without a GPU stays green.
    private static bool TryStart(WebGpuBackend backend) =>
        !backend.Initialize().IsError && backend.IsInitialized;

    [Fact]
    public void TheBackendStartsAndTearsDown()
    {
        WebGpuBackend backend = new WebGpuBackend();
        if (!TryStart(backend))
        {
            Assert.Skip("no usable WebGPU on this machine");
            return;
        }

        Assert.True(backend.Instance != null, "an instance came up");

        backend.Destroy();
        Assert.False(backend.IsInitialized, "and went away again");
        Assert.True(backend.Instance == null);
    }

    /// The instance keeps GL out deliberately, so every adapter it lists is one of the primary
    /// backends. A GL adapter here would mean the InstanceExtras chain was dropped, which is
    /// the shape of bug that only shows up as a crash on Windows.
    [Fact]
    public void EveryAdapterReportsItself()
    {
        WebGpuBackend backend = new WebGpuBackend();
        if (!TryStart(backend))
        {
            Assert.Skip("no usable WebGPU on this machine");
            return;
        }

        try
        {
            ReadOnlySpan<IAdapter> adapters = backend.EnumerateAdapters();
            Assert.False(adapters.IsEmpty, "the machine has at least one adapter");

            foreach (IAdapter adapter in adapters)
            {
                AdapterInfo info = new AdapterInfo();
                adapter.GetInfo(info);

                Assert.False(string.IsNullOrEmpty(info.Name), "an adapter names itself");
                Assert.NotEqual(AdapterType.Unknown, info.Type);

                // Read back from the adapter's own limits, so a zero means the limits call
                // failed rather than that the GPU is peculiar.
                Assert.True(info.SupportedFeatures.MaxTextureDimension2D >= 2048,
                    $"{info.Name} reports a usable 2D texture limit");
                Assert.True(info.SupportedFeatures.MaxBindGroups > 0,
                    $"{info.Name} reports its bind group limit");

                // Guaranteed by the spec rather than probed, so these are a check on the port
                // rather than on the driver.
                Assert.True(info.SupportedFeatures.IndependentBlend);
                Assert.True(info.SupportedFeatures.OcclusionQueries);
            }
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// The name has to OUTLIVE the call that produced it. WebGPU owns those bytes until
    /// FreeMembers runs, so a binding that referenced them instead of copying would read freed
    /// memory here rather than at the call.
    ///
    /// In C# the copy is unavoidable (Encoding.UTF8.GetString allocates), where Beef could
    /// have taken a StringView over wgpu's own bytes and got this wrong. The case is still
    /// worth carrying: it is what would catch a future helper that tried to be clever.
    [Fact]
    public void AnAdaptersNameSurvivesTheCallThatReadIt()
    {
        WebGpuBackend backend = new WebGpuBackend();
        if (!TryStart(backend))
        {
            Assert.Skip("no usable WebGPU on this machine");
            return;
        }

        try
        {
            ReadOnlySpan<IAdapter> adapters = backend.EnumerateAdapters();
            if (adapters.IsEmpty)
            {
                Assert.Skip("no adapters to read");
                return;
            }

            AdapterInfo first = new AdapterInfo();
            adapters[0].GetInfo(first);
            string captured = new string(first.Name);

            // Read every other adapter, which frees and reallocates wgpu's own strings.
            foreach (IAdapter adapter in adapters)
            {
                AdapterInfo info = new AdapterInfo();
                adapter.GetInfo(info);
            }

            Assert.Equal(captured, first.Name);
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// The host takes adapters[0], and wgpu's enumeration order is arbitrary: on Windows it
    /// routinely leads with an entry that cannot PRESENT, and the swapchain then dies at
    /// configure. So a software adapter must never sort ahead of a real GPU.
    ///
    /// The order is backend major: one physical GPU appears once per wgpu backend, and the
    /// backend the platform presents through comes first, so a D3D12 WARP entry legitimately
    /// sits ahead of the same GPU's Vulkan entry on Windows. The invariant holds WITHIN a
    /// backend, and for the head of the list.
    ///
    /// This pins the ORDER rather than the ranking arithmetic, because the ranking is only
    /// worth anything through what ends up first.
    [Fact]
    public void RealGpusSortAheadOfSoftware()
    {
        WebGpuBackend backend = new WebGpuBackend();
        if (!TryStart(backend))
        {
            Assert.Skip("no usable WebGPU on this machine");
            return;
        }

        try
        {
            ReadOnlySpan<IAdapter> adapters = backend.EnumerateAdapters();
            if (adapters.IsEmpty)
            {
                Assert.Skip("no adapters to order");
                return;
            }

            bool sawSoftware = false;
            int lastBackend = -1;
            foreach (IAdapter adapter in adapters)
            {
                AdapterInfo info = new AdapterInfo();
                adapter.GetInfo(info);

                int wgpuBackend = (int)((WebGpuAdapter)adapter).WgpuBackendType();
                if (wgpuBackend != lastBackend)
                {
                    lastBackend = wgpuBackend;
                    sawSoftware = false;
                }

                if (info.Type == AdapterType.Cpu)
                {
                    sawSoftware = true;
                }
                else
                {
                    Assert.False(sawSoftware,
                        $"'{info.Name}' is a real GPU but sorted after a software one on the same backend");
                }
            }

            // Whatever else it is, the head of the list is the one that has to be able to
            // present, so it must not be the software entry.
            AdapterInfo first = new AdapterInfo();
            adapters[0].GetInfo(first);
            Assert.NotEqual(AdapterType.Cpu, first.Type);
        }
        finally
        {
            backend.Destroy();
        }
    }
}
