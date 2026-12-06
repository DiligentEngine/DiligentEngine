using System;
using Diligent.RHI;
using Diligent.RHI.Vulkan;
using Xunit;

namespace Diligent.RHI.Vulkan.Tests;

/// The Vulkan backend against whatever hardware is actually present.
///
/// These SKIP rather than fail when there is no loader or no device: a CI box without a
/// GPU should report the backend fine, not broken. Where a device is present they are real.
///
/// Each case makes its OWN backend, as the Beef's did, because what they are testing is
/// bringing one up. The rest of the suites share a fixture.
[Collection("Vulkan")]
public class VulkanBackendTests
{
    /// The backend, or null when this machine cannot run Vulkan at all.
    private static IBackend? TryCreate() =>
        VulkanRhi.CreateBackend(false).TryGetValue(out IBackend? backend) ? backend : null;

    [Fact]
    public void TheBackendComesUpAndFindsAdapters()
    {
        IBackend? backend = TryCreate();
        if (backend == null)
        {
            Assert.Skip("no Vulkan loader or instance on this machine");
        }

        try
        {
            Assert.True(backend!.IsInitialized);

            ReadOnlySpan<IAdapter> adapters = backend.EnumerateAdapters();
            Assert.False(adapters.IsEmpty,
                "a Vulkan loader with no adapter at all is a broken install");

            AdapterInfo info = new AdapterInfo();
            for (int i = 0; i < adapters.Length; i++)
            {
                adapters[i].GetInfo(info);
                Assert.False(string.IsNullOrEmpty(info.Name), "every adapter names itself");
            }
        }
        finally
        {
            backend!.Destroy();
        }
    }

    /// The adapters come back BEST FIRST, so a caller taking element zero gets the discrete
    /// GPU where there is one. This is the ordering AdapterSelection defines, checked
    /// against whatever mix of hardware this machine actually has.
    [Fact]
    public void AdaptersAreOrderedBestFirst()
    {
        IBackend? backend = TryCreate();
        if (backend == null)
        {
            Assert.Skip("no Vulkan");
        }

        try
        {
            ReadOnlySpan<IAdapter> adapters = backend!.EnumerateAdapters();
            AdapterInfo info = new AdapterInfo();

            int previousRank = -1;
            for (int i = 0; i < adapters.Length; i++)
            {
                adapters[i].GetInfo(info);
                int rank = AdapterSelection.PreferenceRank(info.Type);
                Assert.True(rank >= previousRank,
                    $"adapter {i} ({info.Type}) ranks better than the one before it");
                previousRank = rank;
            }

            // Where a discrete GPU exists it must be first, which is the whole point of the
            // ordering.
            bool hasDiscrete = false;
            for (int i = 0; i < adapters.Length; i++)
            {
                adapters[i].GetInfo(info);
                if (info.Type == AdapterType.DiscreteGpu)
                {
                    hasDiscrete = true;
                }
            }

            if (hasDiscrete)
            {
                adapters[0].GetInfo(info);
                Assert.True(info.Type == AdapterType.DiscreteGpu,
                    $"element zero is {info.Type} while a discrete GPU is present");
            }
        }
        finally
        {
            backend!.Destroy();
        }
    }

    [Fact]
    public void TheBestAdapterCreatesADeviceWithQueues()
    {
        IBackend? backend = TryCreate();
        if (backend == null)
        {
            Assert.Skip("no Vulkan");
        }

        try
        {
            ReadOnlySpan<IAdapter> adapters = backend!.EnumerateAdapters();
            if (adapters.IsEmpty)
            {
                Assert.Skip("no Vulkan adapter");
            }

            DeviceDesc desc = new DeviceDesc();
            desc.GraphicsQueueCount = 1;
            desc.ComputeQueueCount = 1;
            desc.TransferQueueCount = 1;

            Assert.True(adapters[0].CreateDevice(desc).TryGetValue(out IDevice? device),
                "the best adapter creates a device");

            try
            {
                Assert.Equal(DeviceType.Vulkan, device!.Type);
                Assert.Equal(ShaderFormat.SpirV, device.PreferredShaderFormat);
                Assert.False(device.NeedsClipSpaceYFlip,
                    "Vulkan flips Y in the viewport itself");
                Assert.False(device.IsLost());

                // The queues asked for are there, and each knows which kind it is.
                Assert.True(device.GetQueueCount(QueueType.Graphics) >= 1);
                IQueue graphics = device.GetQueue(QueueType.Graphics);
                Assert.NotNull(graphics);
                Assert.Equal(QueueType.Graphics, graphics.QueueType);
                Assert.True(graphics.TimestampPeriod() > 0,
                    "a real device reports a tick period");

                device.WaitIdle();
            }
            finally
            {
                device!.Destroy();
            }
        }
        finally
        {
            backend!.Destroy();
        }
    }

    /// The limits and features come from the DEVICE rather than from the RHI defaults, so a
    /// caller sizing anything against them is reading the hardware.
    [Fact]
    public void TheDeviceReportsRealLimits()
    {
        IBackend? backend = TryCreate();
        if (backend == null)
        {
            Assert.Skip("no Vulkan");
        }

        try
        {
            ReadOnlySpan<IAdapter> adapters = backend!.EnumerateAdapters();
            if (adapters.IsEmpty)
            {
                Assert.Skip("no Vulkan adapter");
            }

            Assert.True(adapters[0].CreateDevice(new DeviceDesc())
                .TryGetValue(out IDevice? device));

            try
            {
                DeviceFeatures features = device!.Features;
                Assert.True(features.MaxTextureDimension2D >= 4096,
                    "every Vulkan device guarantees at least 4096, got "
                    + $"{features.MaxTextureDimension2D}");
                Assert.True(features.MaxBindGroups >= 4);
                Assert.True(features.MaxPushConstantSize >= 128);
                Assert.True(features.MaxComputeWorkgroupSizeX >= 128);
            }
            finally
            {
                device!.Destroy();
            }
        }
        finally
        {
            backend!.Destroy();
        }
    }

    /// Format support is asked of the driver, so it answers differently for a colour format
    /// and a compressed one the hardware may not have.
    [Fact]
    public void FormatSupportComesFromTheDriver()
    {
        IBackend? backend = TryCreate();
        if (backend == null)
        {
            Assert.Skip("no Vulkan");
        }

        try
        {
            ReadOnlySpan<IAdapter> adapters = backend!.EnumerateAdapters();
            if (adapters.IsEmpty)
            {
                Assert.Skip("no Vulkan adapter");
            }

            Assert.True(adapters[0].CreateDevice(new DeviceDesc())
                .TryGetValue(out IDevice? device));

            try
            {
                // RGBA8 is the format every Vulkan device must support as a sampled colour
                // target.
                FormatSupport rgba8 = device!.GetFormatSupport(TextureFormat.RGBA8Unorm);
                Assert.True(rgba8.HasFlag(FormatSupport.Texture),
                    "RGBA8Unorm is sampleable everywhere");
                Assert.True(rgba8.HasFlag(FormatSupport.ColorAttachment));

                // And an undefined format supports nothing, which proves the answer is being
                // read rather than assumed.
                Assert.Equal(FormatSupport.Unsupported,
                    device.GetFormatSupport(TextureFormat.Undefined));
            }
            finally
            {
                device!.Destroy();
            }
        }
        finally
        {
            backend!.Destroy();
        }
    }
}
