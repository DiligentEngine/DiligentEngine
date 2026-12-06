using System;
using Diligent.RHI;
using Diligent.RHI.Vulkan;
using Xunit;

namespace Diligent.RHI.Vulkan.Tests;

/// One backend and device for a whole suite, since creating a device costs a couple of
/// hundred milliseconds and none of the suites that share one mutate it.
///
/// This is what the Beef did with a static `Ready()` and a `ZzTearDown` test named to sort
/// last, which was the only way its runner could tear down per file state. xunit owns the
/// lifetime of a fixture, so the teardown is `Dispose` and the fake test goes: see the
/// PORT_STATUS row.
///
/// A machine with no Vulkan leaves `Device` null, and every case asks first. That is
/// deliberate and unchanged: a CI box without a GPU should report the backend fine, not
/// broken.
public abstract class VulkanFixture : IDisposable
{
    private IBackend? m_backend;

    protected VulkanFixture()
    {
        // A failure is never retried, as the Beef's `sTried` flag said: the next case would
        // build another backend that this failure already proved useless, and leak it. A
        // fixture is constructed once, so the flag is the construction itself.
        if (!VulkanRhi.CreateBackend(false).TryGetValue(out IBackend? backend))
        {
            return;
        }

        m_backend = backend;

        ReadOnlySpan<IAdapter> adapters = backend.EnumerateAdapters();
        if (adapters.IsEmpty)
        {
            return;
        }

        Adapter = adapters[0];

        AdapterInfo info = new AdapterInfo();
        Adapter.GetInfo(info);
        Info = info;

        if (Adapter.CreateDevice(Describe(info)).TryGetValue(out IDevice? device))
        {
            Device = device;
        }
    }

    /// The device, or null when this machine cannot run Vulkan at all.
    public IDevice? Device { get; private set; }

    /// The adapter it was made from, or null for the same reason.
    public IAdapter? Adapter { get; private set; }

    /// What that adapter reported, which a case reads to know what to expect of it.
    public AdapterInfo? Info { get; private set; }

    /// Whether there is a device to test against.
    public bool Ready => Device != null;

    /// Skips the calling case where there is no device, and otherwise hands it over.
    public IDevice Require()
    {
        if (Device == null)
        {
            Assert.Skip("no Vulkan loader, adapter or device on this machine");
        }

        return Device!;
    }

    /// What kind of device this fixture wants.
    protected abstract DeviceDesc Describe(AdapterInfo info);

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        if (Device != null)
        {
            Device.WaitIdle();
            Device.Destroy();
            Device = null;
        }

        if (m_backend != null)
        {
            m_backend.Destroy();
            m_backend = null;
        }
    }
}

/// A device asked for nothing in particular, which is what most of the suites want.
public sealed class VulkanDeviceFixture : VulkanFixture
{
    protected override DeviceDesc Describe(AdapterInfo info) => new DeviceDesc();
}

/// A device asked for everything the adapter reported, which is how the suites that exercise
/// bindless, mesh shaders or ray tracing get at them where the hardware has them.
public sealed class VulkanFullFeatureFixture : VulkanFixture
{
    protected override DeviceDesc Describe(AdapterInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);

        DeviceDesc desc = new DeviceDesc();
        desc.RequiredFeatures = info.SupportedFeatures;
        return desc;
    }
}

/// A device with a compute queue as well as a graphics one, for the cases that record on a
/// compute only family.
public sealed class VulkanComputeQueueFixture : VulkanFixture
{
    protected override DeviceDesc Describe(AdapterInfo info)
    {
        DeviceDesc desc = new DeviceDesc();
        desc.GraphicsQueueCount = 1;
        desc.ComputeQueueCount = 1;
        return desc;
    }
}

/// The collection every Vulkan suite joins.
///
/// One at a time, not in parallel: they share a driver and a process wide validation error
/// count, and several of them wait for the device to go idle, which another suite's work
/// would then be inside.
[CollectionDefinition("Vulkan", DisableParallelization = true)]
public sealed class VulkanCollection
{
}
