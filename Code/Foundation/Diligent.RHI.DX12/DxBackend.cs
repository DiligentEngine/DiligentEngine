using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D12;
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.System.Com;

namespace Diligent.RHI.DX12;

/// The D3D12 backend: the DXGI factory, the adapters on it, and the surfaces handed out.
///
/// OWNERSHIP is the whole of this class's job, and COM makes it two layers. The factory is a
/// reference this holds and gives up in Destroy. Every adapter is an object owned here AND a
/// DXGI reference owned by that object, so destroying the list releases both. Surfaces are
/// owned here too, which is what the Vulkan backend does: ISurface has no Destroy of its own,
/// so a backend that handed them out would have nowhere to free them.
internal sealed unsafe class DxBackend : IBackend
{
    private readonly List<DxAdapter> m_adapters = [];

    /// Views, not owned.
    private readonly List<IAdapter> m_adapterHandles = [];

    private readonly List<DxSurface> m_surfaces = [];

    /// Owned, released in Destroy.
    private IDXGIFactory4* m_factory;

    public bool IsInitialized { get; private set; }

    public IDXGIFactory4* Factory => m_factory;

    public bool ValidationEnabled { get; private set; }

    public Result Initialize(bool enableValidation)
    {
        ValidationEnabled = enableValidation;

        // Off Windows there is no Direct3D to load, and the first call into it would throw
        // DllNotFoundException rather than fail: said as a result, so a caller asking every
        // backend in turn (and a suite that skips without a device) sees a refusal.
        if (!OperatingSystem.IsWindows())
        {
            return ErrorCode.NotSupported;
        }

        // The same announcement the Vulkan backend makes: a profile taken with the debug layer
        // on measures the layer, not the engine.
        if (enableValidation)
        {
            Console.Error.WriteLine("[DX12] debug layer: ENABLED - this build has device validation enabled, which is known to be slow. For real numbers use a build with device validation disabled (Release, or --no-gpu-validation).");
        }
        else
        {
            Console.Error.WriteLine("[DX12] debug layer: DISABLED");
        }

        // The debug layer has to be switched on BEFORE any device is made, including the
        // throwaway ones the adapters create to answer feature questions.
        if (ValidationEnabled)
        {
            ID3D12Debug* debugController = null;
            Guid debugIid = ID3D12Debug.IID_Guid;
            if (PInvoke.D3D12GetDebugInterface(&debugIid, (void**)&debugController).Succeeded)
            {
                debugController->EnableDebugLayer();
                _ = debugController->Release();
            }
        }

        DXGI_CREATE_FACTORY_FLAGS factoryFlags = ValidationEnabled
            ? DXGI_CREATE_FACTORY_FLAGS.DXGI_CREATE_FACTORY_DEBUG
            : 0;
        IDXGIFactory4* factory = null;
        Guid iid = IDXGIFactory4.IID_Guid;
        HRESULT hr = PInvoke.CreateDXGIFactory2(factoryFlags, &iid, (void**)&factory);

        if (hr.Failed)
        {
            GlobalLogger.Log(LogLevel.Error, $"DxBackend: CreateDXGIFactory2 failed (0x{(uint)hr.Value:X8})");
            return ErrorCode.Unknown;
        }

        m_factory = factory;
        EnumerateAdaptersInternal();
        IsInitialized = true;
        return Result.Ok;
    }

    public ReadOnlySpan<IAdapter> EnumerateAdapters() =>
        CollectionsMarshal.AsSpan(m_adapterHandles);

    public Result<ISurface> CreateSurface(nint windowHandle, nint displayHandle,
        SurfacePlatform platform)
    {
        if (windowHandle == 0)
        {
            GlobalLogger.Log(LogLevel.Error, $"DxBackend: the window handle is null");
            return Result<ISurface>.Fail(ErrorCode.Unknown);
        }

        // The display handle and the platform are ignored: DXGI takes an HWND and nothing
        // else, so there is no second identifier to carry.
        DxSurface surface = new DxSurface(new HWND((void*)windowHandle));
        m_surfaces.Add(surface);
        return Result<ISurface>.Ok(surface);
    }

    public void Destroy()
    {
        m_surfaces.Clear();

        foreach (DxAdapter adapter in m_adapters)
        {
            adapter.Destroy();
        }

        m_adapters.Clear();
        m_adapterHandles.Clear();

        if (m_factory != null)
        {
            _ = m_factory->Release();
            m_factory = null;
        }

        IsInitialized = false;
    }

    private void EnumerateAdaptersInternal()
    {
        for (uint i = 0; true; i++)
        {
            IDXGIAdapter1* adapter = null;

            // Anything other than success ends the walk. DXGI reports the end as NOT_FOUND;
            // treating every failure the same way keeps a null adapter from being read.
            if (m_factory->EnumAdapters1(i, &adapter).Failed || (adapter == null))
            {
                break;
            }

            DXGI_ADAPTER_DESC1 desc = adapter->GetDesc1();

            if (((uint)desc.Flags
                & (uint)DXGI_ADAPTER_FLAG.DXGI_ADAPTER_FLAG_SOFTWARE) != 0)
            {
                _ = adapter->Release();
                continue;
            }

            // A null ppDevice makes this a SUPPORT TEST rather than a creation, so there is
            // nothing to release on the way back out.
            Guid deviceIid = ID3D12Device.IID_Guid;
            if (PInvoke.D3D12CreateDevice((IUnknown*)adapter,
                D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_12_0, &deviceIid, null).Succeeded)
            {
                // The adapter's DXGI reference goes WITH it; the factory's does not, because
                // this backend outlives every adapter it made.
                DxAdapter a = new DxAdapter(adapter, m_factory);
                m_adapters.Add(a);
                m_adapterHandles.Add(a);
            }
            else
            {
                _ = adapter->Release();
            }
        }

        // Best GPU first, so a caller that takes the head gets the one it wanted.
        AdapterSelection.SortByPreference(m_adapterHandles);
    }
}

/// Bringing the D3D12 backend up.
public static class DxRhi
{
    /// A D3D12 backend, or an error when there is no DXGI factory. The CALLER owns what comes
    /// back and gives it up through Destroy.
    ///
    /// Public where every other type in this backend is internal, because it is the only entry
    /// point a consumer needs and its signature names no Win32 type.
    public static Result<IBackend> CreateBackend(bool enableValidation = false)
    {
        DxBackend backend = new DxBackend();
        if (backend.Initialize(enableValidation).IsError)
        {
            backend.Destroy();
            return Result<IBackend>.Fail(ErrorCode.Unknown);
        }

        return Result<IBackend>.Ok(backend);
    }
}
