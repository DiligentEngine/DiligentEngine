using System;
using Diligent.Core;
using Xunit;

namespace Diligent.RHI.DX12.Tests;

/// Bringing the backend up: the DXGI factory, the adapters on it, and what they report.
///
/// The WebGPU backend's suite of the same name is the template. Every case here is new, the
/// Beef having no DX12 suite at all; see PORT_STATUS decision 24.
public sealed unsafe class BackendTests
{
    [Fact]
    public void TheBackendStartsAndTearsDown()
    {
        DxBackend backend = new DxBackend();
        Assert.False(backend.IsInitialized);

        if (backend.Initialize(false).IsError)
        {
            Assert.Skip("no usable Direct3D 12 on this machine");
            return;
        }

        try
        {
            Assert.True(backend.IsInitialized);
            Assert.True(backend.Factory != null, "the DXGI factory is made");
            Assert.False(backend.ValidationEnabled, "no debug layer was asked for");
        }
        finally
        {
            backend.Destroy();
        }

        // And destroying it says so, which is what a second Destroy and the device's own
        // teardown rely on.
        Assert.False(backend.IsInitialized);
        Assert.True(backend.Factory == null);
    }

    /// Every adapter answers a name, identifiers and a feature set. On this backend that means
    /// a THROWAWAY device per adapter, since D3D12 cannot be asked about one without a device,
    /// so this is also the case that catches a leak or a crash on that path.
    [Fact]
    public void EveryAdapterReportsItself()
    {
        DxBackend backend = new DxBackend();
        if (backend.Initialize(false).IsError)
        {
            Assert.Skip("no usable Direct3D 12 on this machine");
            return;
        }

        try
        {
            ReadOnlySpan<IAdapter> adapters = backend.EnumerateAdapters();
            if (adapters.IsEmpty)
            {
                Assert.Skip("no Direct3D 12 adapter on this machine");
                return;
            }

            foreach (IAdapter adapter in adapters)
            {
                AdapterInfo info = new AdapterInfo();
                adapter.GetInfo(info);

                Assert.False(string.IsNullOrWhiteSpace(info.Name),
                    "an adapter names itself");
                Assert.True((info.Type == AdapterType.DiscreteGpu)
                    || (info.Type == AdapterType.IntegratedGpu),
                    $"{info.Name} reported {info.Type}");

                // The capabilities DX12 always has at feature level 12.0, which is the floor
                // this backend creates at: a device that reported otherwise would be a
                // mapping mistake rather than a hardware fact.
                DeviceFeatures f = info.SupportedFeatures;
                Assert.True(f.BindlessDescriptors, "DX12 always has descriptor indexing");
                Assert.True(f.TimestampQueries);
                Assert.True(f.MultiDrawIndirect);
                Assert.True(f.TextureCompressionBC);
                Assert.True(f.IndependentBlend);
                Assert.True(f.FillModeWireframe);
                Assert.True(f.BorderSampling);

                // And the one it never has: ASTC has no DXGI spelling at all.
                Assert.False(f.TextureCompressionASTC,
                    "DX12 has no ASTC, so claiming it would upload garbage");

                // The limits, which are constants in this backend and so must not drift.
                Assert.Equal(32u, f.MaxBindGroups);
                Assert.Equal(128u, f.MaxPushConstantSize);
                Assert.Equal(16384u, f.MaxTextureDimension2D);
                Assert.Equal(256u, f.MinUniformBufferOffsetAlignment);
                Assert.Equal(16u, f.MinStorageBufferOffsetAlignment);
            }
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// The DXGI description's name is a FIXED WCHAR ARRAY inside the adapter's own storage, so
    /// reading it has to copy rather than alias. A C# string already does, which is the point:
    /// the name must survive the adapter being destroyed under it.
    [Fact]
    public void AnAdaptersNameSurvivesTheBackendThatReadIt()
    {
        DxBackend backend = new DxBackend();
        if (backend.Initialize(false).IsError)
        {
            Assert.Skip("no usable Direct3D 12 on this machine");
            return;
        }

        string name;
        try
        {
            ReadOnlySpan<IAdapter> adapters = backend.EnumerateAdapters();
            if (adapters.IsEmpty)
            {
                Assert.Skip("no Direct3D 12 adapter on this machine");
                return;
            }

            AdapterInfo info = new AdapterInfo();
            adapters[0].GetInfo(info);
            name = info.Name ?? string.Empty;
            Assert.False(string.IsNullOrWhiteSpace(name));

            // No embedded terminator: the fixed array is 128 wide and the name is shorter, so
            // reading its full length rather than up to the null would carry the padding.
            Assert.DoesNotContain('\0', name);
            Assert.Equal(name.Trim(), name);
        }
        finally
        {
            backend.Destroy();
        }

        // The adapter and its DXGI reference are gone; the string is not.
        Assert.False(string.IsNullOrWhiteSpace(name));
    }

    /// The adapters come back BEST FIRST, so a caller that takes the head gets the one it
    /// wanted. Software adapters are filtered out entirely on this backend, which is a
    /// stronger claim than sorting.
    [Fact]
    public void SoftwareAdaptersAreLeftOutEntirely()
    {
        DxBackend backend = new DxBackend();
        if (backend.Initialize(false).IsError)
        {
            Assert.Skip("no usable Direct3D 12 on this machine");
            return;
        }

        try
        {
            ReadOnlySpan<IAdapter> adapters = backend.EnumerateAdapters();
            if (adapters.IsEmpty)
            {
                Assert.Skip("no Direct3D 12 adapter on this machine");
                return;
            }

            foreach (IAdapter adapter in adapters)
            {
                // WARP is the software adapter, and EnumerateAdaptersInternal drops anything
                // carrying DXGI_ADAPTER_FLAG_SOFTWARE before it is ever wrapped.
                Assert.IsType<DxAdapter>(adapter);
                Assert.Equal(0u,
                    (uint)((DxAdapter)adapter).AdapterDesc.Flags & 0x2u);
            }

            // A discrete GPU, if there is one, sorts ahead of an integrated one.
            AdapterType first = Describe(adapters[0]);
            for (int i = 1; i < adapters.Length; i++)
            {
                if (first == AdapterType.IntegratedGpu)
                {
                    Assert.NotEqual(AdapterType.DiscreteGpu, Describe(adapters[i]));
                }
            }
        }
        finally
        {
            backend.Destroy();
        }

        static AdapterType Describe(IAdapter adapter)
        {
            AdapterInfo info = new AdapterInfo();
            adapter.GetInfo(info);
            return info.Type;
        }
    }

    /// A surface is just an HWND here, and a null one is refused rather than wrapped: DXGI
    /// would fail at swap chain creation instead, which is further from the mistake.
    [Fact]
    public void ANullWindowHandleIsRefused()
    {
        DxBackend backend = new DxBackend();
        if (backend.Initialize(false).IsError)
        {
            Assert.Skip("no usable Direct3D 12 on this machine");
            return;
        }

        try
        {
            Assert.True(backend.CreateSurface(0, 0, SurfacePlatform.Unknown).IsError,
                "a null window handle is refused");

            // A non-null one is taken on trust: DXGI validates it at swap chain creation, and
            // this backend has no other identifier to check.
            Assert.True(backend.CreateSurface(1, 0, SurfacePlatform.Win32)
                .TryGetValue(out ISurface? surface));
            Assert.NotNull(surface);
        }
        finally
        {
            // The BACKEND owns surfaces, so this is what frees the one above.
            backend.Destroy();
        }
    }

    /// The entry point a consumer uses, which is the only public thing in the backend.
    [Fact]
    public void TheEntryPointHandsBackABackendTheCallerOwns()
    {
        if (!DxRhi.CreateBackend(false).TryGetValue(out IBackend? backend))
        {
            Assert.Skip("no usable Direct3D 12 on this machine");
            return;
        }

        Assert.NotNull(backend);
        try
        {
            Assert.True(backend!.EnumerateAdapters().Length >= 0);
        }
        finally
        {
            backend!.Destroy();
        }
    }
}
