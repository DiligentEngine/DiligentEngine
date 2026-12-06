using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.RHI.Validation;

/// Wraps the pool so every encoder it hands out is watched too.
public sealed class ValidatedCommandPool : ICommandPool
{
    private readonly ICommandPool m_inner;
    private readonly List<ValidatedCommandEncoder> m_encoders = [];

    /// The device that made it, BORROWED: its encoders ask it what a handle names.
    private readonly IDevice m_device;

    private ValidatedRenderBundleEncoder? m_bundleEncoder;

    public ValidatedCommandPool(ICommandPool inner, IDevice device)
    {
        m_inner = inner;
        m_device = device;
    }

    public ICommandPool Inner => m_inner;

    public Result<ICommandEncoder> CreateEncoder()
    {
        if (m_inner.CreateEncoder().TryGetValue(out ICommandEncoder? inner))
        {
            // The backend may hand back the same encoder each time, as the null one does, so an
            // existing wrapper is reused rather than stacking a second one over it.
            foreach (ValidatedCommandEncoder existing in m_encoders)
            {
                if (ReferenceEquals(existing.Inner, inner))
                {
                    return existing;
                }
            }

            ValidatedCommandEncoder wrapper = new ValidatedCommandEncoder(inner, m_device);
            m_encoders.Add(wrapper);
            return wrapper;
        }

        return ErrorCode.Unknown;
    }

    /// Destroys one encoder, wrapper and all.
    ///
    /// The Beef owned the wrapper HERE rather than in Reset, because a caller may reset the pool
    /// and then destroy an encoder it still holds; freeing wrappers on reset would make that
    /// ordinary sequence read freed memory. Here the wrapper is the collector's, so what is left
    /// of that rule is which list it comes out of.
    public void DestroyEncoder(ref ICommandEncoder? encoder)
    {
        if (encoder is ValidatedCommandEncoder validated)
        {
            ICommandEncoder? inner = validated.Inner;
            m_inner.DestroyEncoder(ref inner);
            _ = m_encoders.Remove(validated);
            encoder = null;
            return;
        }

        m_inner.DestroyEncoder(ref encoder);
    }

    /// Resetting invalidates every encoder and bundle this pool produced.
    public void Reset()
    {
        m_bundleEncoder = null;
        m_inner.Reset();
    }

    public IRenderBundleEncoder? CreateRenderBundleEncoder(RenderBundleDesc desc)
    {
        IRenderBundleEncoder? inner = m_inner.CreateRenderBundleEncoder(desc);
        if (inner == null)
        {
            return null;
        }

        m_bundleEncoder = new ValidatedRenderBundleEncoder(inner);
        return m_bundleEncoder;
    }
}
