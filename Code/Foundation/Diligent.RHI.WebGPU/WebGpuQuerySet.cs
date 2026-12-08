using Diligent.Core;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// A set of queries.
///
/// A timestamp set needs the TimestampQuery feature, which the device requests when its
/// adapter has it. Occlusion is core. Pipeline statistics has no WebGPU shape at all, so asking
/// for one fails honestly rather than returning something that never fills in.
public sealed unsafe class WebGpuQuerySet : IQuerySet
{
    private WGPUQuerySet* m_handle;
    private QueryType m_type;
    private uint m_count;
    private QuerySetDesc m_desc;

    public QueryType Type => m_type;

    public uint Count => m_count;

    public WGPUQuerySet* Handle => m_handle;

    /// What it was made with; the device's Describe answers this, BY VALUE where Beef handed
    /// out a pointer into the object.
    public QuerySetDesc Desc => m_desc;

    public Result Initialize(WGPUDevice* device, QuerySetDesc desc)
    {
        m_desc = desc;
        m_type = desc.Type;
        m_count = desc.Count;

        WGPUQueryType type;
        switch (desc.Type)
        {
            case QueryType.Timestamp:
                type = WGPUQueryType.WGPUQueryType_Timestamp;
                break;

            case QueryType.Occlusion:
                type = WGPUQueryType.WGPUQueryType_Occlusion;
                break;

            default:
                // Pipeline statistics, which WebGPU has no shape for.
                return Result.Fail(ErrorCode.Unknown);
        }

        using WebGpuStrings.Label label = new WebGpuStrings.Label(desc.Label);

        WGPUQuerySetDescriptor wgpu = new WGPUQuerySetDescriptor
        {
            label = label.View,
            count = desc.Count,
            type = type,
        };

        m_handle = WgpuNative.wgpuDeviceCreateQuerySet(device, &wgpu);
        return (m_handle != null) ? Result.Ok : Result.Fail(ErrorCode.Unknown);
    }

    /// Releases the set. Its table frees it through the device, where Beef had a destructor.
    public void Destroy()
    {
        if (m_handle != null)
        {
            WgpuNative.wgpuQuerySetRelease(m_handle);
            m_handle = null;
        }
    }
}
