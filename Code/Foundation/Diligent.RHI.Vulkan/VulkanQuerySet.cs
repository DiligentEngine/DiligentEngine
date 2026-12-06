using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// A Vulkan query pool.
public sealed unsafe class VulkanQuerySet : IQuerySet
{
    /// The RHI's six pipeline statistics, the flags of every statistics query pool. Vulkan
    /// writes the enabled ones in bit order, which VulkanDevice.DecodePipelineStatistics reads
    /// back. A render bundle inherits the same flags, since a pool's query may be active around
    /// it.
    public const VkQueryPipelineStatisticFlags PipelineStatisticsFlags =
        VkQueryPipelineStatisticFlags.VK_QUERY_PIPELINE_STATISTIC_INPUT_ASSEMBLY_VERTICES_BIT
        | VkQueryPipelineStatisticFlags.VK_QUERY_PIPELINE_STATISTIC_INPUT_ASSEMBLY_PRIMITIVES_BIT
        | VkQueryPipelineStatisticFlags.VK_QUERY_PIPELINE_STATISTIC_VERTEX_SHADER_INVOCATIONS_BIT
        | VkQueryPipelineStatisticFlags.VK_QUERY_PIPELINE_STATISTIC_CLIPPING_PRIMITIVES_BIT
        | VkQueryPipelineStatisticFlags
            .VK_QUERY_PIPELINE_STATISTIC_FRAGMENT_SHADER_INVOCATIONS_BIT
        | VkQueryPipelineStatisticFlags
            .VK_QUERY_PIPELINE_STATISTIC_COMPUTE_SHADER_INVOCATIONS_BIT;

    /// The counters a statistics query counts (the RHI's six), each a ulong.
    public const uint PipelineStatisticsCounters = 6;

    private VkQueryPool m_pool;
    private QueryType m_type = QueryType.Timestamp;
    private uint m_count;

    /// What it was made with; the device's Describe answers this.
    private QuerySetDesc m_desc;

    public QueryType Type => m_type;

    public uint Count => m_count;

    public QuerySetDesc Desc => m_desc;

    public VkQueryPool Handle => m_pool;

    public Result Initialize(VkDevice device, QuerySetDesc desc)
    {
        m_desc = desc;
        m_type = desc.Type;
        m_count = desc.Count;

        VkQueryPoolCreateInfo createInfo = new VkQueryPoolCreateInfo();
        createInfo.queryCount = desc.Count;

        switch (desc.Type)
        {
            case QueryType.Timestamp:
                createInfo.queryType = VkQueryType.VK_QUERY_TYPE_TIMESTAMP;
                break;

            case QueryType.Occlusion:
                createInfo.queryType = VkQueryType.VK_QUERY_TYPE_OCCLUSION;
                break;

            case QueryType.PipelineStatistics:
                createInfo.queryType = VkQueryType.VK_QUERY_TYPE_PIPELINE_STATISTICS;

                // Named at creation, because the set of counters decides how wide a result is.
                createInfo.pipelineStatistics = PipelineStatisticsFlags;
                break;

            default:
                // Beef's switch was exhaustive over the three declared kinds. A fourth value
                // cannot be made into a query pool at all, so it is refused rather than
                // created as whatever queryType zero happens to be (an occlusion pool).
                return ErrorCode.InvalidArgument;
        }

        VkQueryPool pool;
        if (VulkanNative.vkCreateQueryPool(device, &createInfo, null, &pool)
            != VkResult.VK_SUCCESS)
        {
            return ErrorCode.Unknown;
        }

        m_pool = pool;
        return Result.Ok;
    }

    public void Cleanup(VkDevice device)
    {
        if (m_pool != VkQueryPool.Null)
        {
            VulkanNative.vkDestroyQueryPool(device, m_pool, null);
            m_pool = VkQueryPool.Null;
        }
    }
}
