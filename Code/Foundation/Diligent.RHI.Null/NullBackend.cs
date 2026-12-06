using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.RHI;

namespace Diligent.RHI.Null;

/// The null backend: one adapter, and surfaces from any handle at all.
public sealed class NullBackend : IBackend
{
    private readonly NullAdapter m_adapter = new NullAdapter();
    private readonly IAdapter[] m_adapters;
    private readonly List<NullSurface> m_surfaces = [];

    public NullBackend()
    {
        m_adapters = [m_adapter];
        IsInitialized = true;
    }

    public bool IsInitialized { get; private set; }

    public ReadOnlySpan<IAdapter> EnumerateAdapters() => m_adapters;

    /// Succeeds for ANY handle, including zero: there is no windowing system to reject it, and
    /// refusing would make a headless swap chain test impossible.
    public Result<ISurface> CreateSurface(nint windowHandle, nint displayHandle,
        SurfacePlatform platform = SurfacePlatform.Unknown)
    {
        NullSurface surface = new NullSurface();
        m_surfaces.Add(surface);
        return Result<ISurface>.Ok(surface);
    }

    /// Tears down what the backend holds: the adapter's devices, and its own surfaces. The Beef
    /// did this in its destructor, with Destroy a no op.
    public void Destroy()
    {
        m_adapter.Release();
        m_surfaces.Clear();
        IsInitialized = false;
    }
}
