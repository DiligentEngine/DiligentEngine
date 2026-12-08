using System;
using System.Collections.Generic;
using Diligent.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D12;
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.System.Com;

namespace Diligent.RHI.DX12;

/// One physical adapter: what it is, what it supports, and how a device is made on it.
///
/// OWNERSHIP, which is two things at once here. The DXGI adapter is a COM object this holds a
/// reference to and releases in Destroy. The FACTORY is not: the backend owns that and
/// outlives every adapter it enumerated, so this only names it.
///
/// Devices created through this are OWNED here, the way the Vulkan adapter owns its own, so a
/// caller never has to decide who deletes one.
internal sealed unsafe class DxAdapter : IAdapter
{
    /// Devices made here are OWNED here, so a caller never has to decide who deletes one.
    private readonly List<DxDevice> m_devices = [];

    private DXGI_ADAPTER_DESC1 m_desc;

    /// Owned, released in Destroy. The Beef released it in a destructor; a C# finalizer is
    /// not a place to touch COM, so the backend calls Destroy as it does for its surfaces.
    private IDXGIAdapter1* m_adapter;

    /// NOT owned, the backend's.
    private IDXGIFactory4* m_factory;

    public DxAdapter(IDXGIAdapter1* adapter, IDXGIFactory4* factory)
    {
        m_adapter = adapter;
        m_factory = factory;

        m_desc = m_adapter->GetDesc1();
    }

    public IDXGIAdapter1* Handle => m_adapter;

    public IDXGIFactory4* Factory => m_factory;

    public DXGI_ADAPTER_DESC1 AdapterDesc => m_desc;

    public void GetInfo(AdapterInfo outInfo)
    {
        ArgumentNullException.ThrowIfNull(outInfo);

        // The DXGI description is a fixed WCHAR array, which is UTF-16 and so is a C# string:
        // the Beef transcoded it, and this reads it up to its terminator.
        fixed (char* name = &m_desc.Description[0])
        {
            outInfo.Name = new string(name);
        }

        outInfo.VendorId = m_desc.VendorId;
        outInfo.DeviceId = m_desc.DeviceId;
        outInfo.Type = (m_desc.DedicatedVideoMemory > 0) ? AdapterType.DiscreteGpu
            : AdapterType.IntegratedGpu;
        outInfo.SupportedFeatures = BuildFeatures();
    }

    /// What this adapter supports, answered by creating a THROWAWAY device.
    ///
    /// D3D12 has no way to ask an adapter about features without a device on it, so one is
    /// made and released here. Released on every path, including the early ones: this runs
    /// during enumeration, so a leak would be one device object per adapter per listing.
    public DeviceFeatures BuildFeatures()
    {
        DeviceFeatures f = new DeviceFeatures();

        ID3D12Device* tempDevice = null;
        Guid deviceIid = ID3D12Device.IID_Guid;
        HRESULT hr = PInvoke.D3D12CreateDevice((IUnknown*)m_adapter,
            D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_12_0, &deviceIid, (void**)&tempDevice);

        if (hr.Failed || (tempDevice == null))
        {
            return f;
        }

        try
        {
            D3D12_FEATURE_DATA_D3D12_OPTIONS options = default;
            if (tempDevice->CheckFeatureSupport(
                D3D12_FEATURE.D3D12_FEATURE_D3D12_OPTIONS, &options,
                (uint)sizeof(D3D12_FEATURE_DATA_D3D12_OPTIONS)).Succeeded)
            {
                // DX12 always supports descriptor indexing.
                f.BindlessDescriptors = true;
                f.TimestampQueries = true;

                // ID3D12CommandQueue.GetClockCalibration.
                f.TimestampCalibration = true;

                // IDXGIAdapter3.QueryVideoMemoryInfo (DXGI 1.4).
                f.MemoryBudget = true;

                // BeginQuery works anywhere in a pass.
                f.OcclusionQueries = true;
                f.BorderSampling = true;
                f.MultiDrawIndirect = true;
                f.DepthClamp = true;
                f.FillModeWireframe = true;
                f.TextureCompressionBC = true;
                f.TextureCompressionASTC = false;
                f.IndependentBlend = true;
                f.MultiViewport = true;
                f.PipelineStatisticsQueries = true;
            }

            D3D12_FEATURE_DATA_D3D12_OPTIONS7 options7 = default;
            if (tempDevice->CheckFeatureSupport(
                D3D12_FEATURE.D3D12_FEATURE_D3D12_OPTIONS7, &options7,
                (uint)sizeof(D3D12_FEATURE_DATA_D3D12_OPTIONS7)).Succeeded)
            {
                f.MeshShaders = options7.MeshShaderTier
                    != D3D12_MESH_SHADER_TIER.D3D12_MESH_SHADER_TIER_NOT_SUPPORTED;
            }

            D3D12_FEATURE_DATA_D3D12_OPTIONS5 options5 = default;
            if (tempDevice->CheckFeatureSupport(
                D3D12_FEATURE.D3D12_FEATURE_D3D12_OPTIONS5, &options5,
                (uint)sizeof(D3D12_FEATURE_DATA_D3D12_OPTIONS5)).Succeeded)
            {
                f.RayTracing = options5.RaytracingTier
                    != D3D12_RAYTRACING_TIER.D3D12_RAYTRACING_TIER_NOT_SUPPORTED;
            }

            // Conservative limits for D3D12 feature level 12.0.
            f.MaxBindGroups = 32;
            f.MaxBindingsPerGroup = 1000000;
            f.MaxPushConstantSize = 128;
            f.MaxTextureDimension2D = 16384;
            f.MaxTextureArrayLayers = 2048;
            f.MaxComputeWorkgroupSizeX = 1024;
            f.MaxComputeWorkgroupSizeY = 1024;
            f.MaxComputeWorkgroupSizeZ = 64;
            f.MaxComputeWorkgroupsPerDimension = 65535;
            f.MaxBufferSize = m_desc.DedicatedVideoMemory;
            f.MinUniformBufferOffsetAlignment = 256;
            f.MinStorageBufferOffsetAlignment = 16;

            // DX12 timestamps are ticks; the period is queried at run time.
            f.TimestampPeriodNs = 1;
            return f;
        }
        finally
        {
            _ = tempDevice->Release();
        }
    }

    public Result<IDevice> CreateDevice(DeviceDesc desc)
    {
        DxDevice dev = new DxDevice();
        if (dev.Initialize(this, desc).IsError)
        {
            dev.Destroy();
            return Result<IDevice>.Fail(ErrorCode.Unknown);
        }

        m_devices.Add(dev);
        return Result<IDevice>.Ok(dev);
    }

    /// Gives up the DXGI reference and every device made here.
    public void Destroy()
    {
        foreach (DxDevice dev in m_devices)
        {
            dev.Destroy();
        }

        m_devices.Clear();

        if (m_adapter != null)
        {
            _ = m_adapter->Release();
            m_adapter = null;
        }

        m_factory = null;
    }
}
