using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.RHI.Validation;

/// Wraps an adapter so the devices it creates are watched.
public sealed class ValidatedAdapter : IAdapter
{
    private readonly IAdapter m_inner;
    private readonly List<ValidatedDevice> m_devices = [];

    public ValidatedAdapter(IAdapter inner) => m_inner = inner;

    public IAdapter Inner => m_inner;

    public void GetInfo(AdapterInfo outInfo) => m_inner.GetInfo(outInfo);

    public Result<IDevice> CreateDevice(DeviceDesc desc)
    {
        if (m_inner.CreateDevice(desc).TryGetValue(out IDevice? inner))
        {
            ValidatedDevice device = new ValidatedDevice(inner);
            m_devices.Add(device);
            return device;
        }

        return ErrorCode.Unknown;
    }
}
