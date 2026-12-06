using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.RHI.Validation;

/// Wraps a backend so everything reached through it is watched.
public sealed class ValidatedBackend : IBackend
{
    private readonly IBackend m_inner;
    private readonly List<ValidatedAdapter> m_adapters = [];
    private readonly List<IAdapter> m_adapterHandles = [];

    public ValidatedBackend(IBackend inner) => m_inner = inner;

    public IBackend Inner => m_inner;

    public bool IsInitialized => m_inner.IsInitialized;

    /// Wrapped ONCE and kept, so repeated calls hand back the same adapters and a caller comparing
    /// them across calls is not surprised.
    public ReadOnlySpan<IAdapter> EnumerateAdapters()
    {
        if (!m_inner.IsInitialized)
        {
            ValidationLog.Error("Backend.EnumerateAdapters: the backend is not initialised");
        }

        ReadOnlySpan<IAdapter> inner = m_inner.EnumerateAdapters();
        if (m_adapterHandles.Count != inner.Length)
        {
            m_adapters.Clear();
            m_adapterHandles.Clear();
            for (int i = 0; i < inner.Length; i++)
            {
                ValidatedAdapter wrapper = new ValidatedAdapter(inner[i]);
                m_adapters.Add(wrapper);
                m_adapterHandles.Add(wrapper);
            }
        }

        return CollectionsMarshal.AsSpan(m_adapterHandles);
    }

    /// A null window handle produces a surface that presents nowhere, and backends differ on
    /// whether they notice.
    public Result<ISurface> CreateSurface(nint windowHandle, nint displayHandle,
        SurfacePlatform platform)
    {
        if (windowHandle == 0)
        {
            ValidationLog.Error("Backend.CreateSurface: windowHandle is null");
        }

        return m_inner.CreateSurface(windowHandle, displayHandle, platform);
    }

    public void Destroy() => m_inner.Destroy();
}
