using System;
using Diligent.Core;
using Diligent.Core.Logging;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// One query heap.
///
/// D3D12 splits what the RHI calls a query type across TWO enumerations: the heap is created for
/// a family, and each Begin or End names the query within it. Both mappings live here because
/// they have to agree.
internal sealed unsafe class DxQuerySet : IQuerySet
{
    /// Owned, released in Cleanup.
    private ID3D12QueryHeap* m_heap;

    public QueryType Type { get; private set; } = QueryType.Timestamp;

    public uint Count { get; private set; }

    public ID3D12QueryHeap* Handle => m_heap;

    public Result Initialize(ID3D12Device* device, QuerySetDesc d)
    {
        Type = d.Type;
        Count = d.Count;

        D3D12_QUERY_HEAP_DESC hd = default;
        hd.Type = ToQueryHeapType(d.Type);
        hd.Count = d.Count;

        ID3D12QueryHeap* heap = null;
        Guid iid = ID3D12QueryHeap.IID_Guid;
        HRESULT hr = device->CreateQueryHeap(&hd, &iid, (void**)&heap);

        if (hr.Failed)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"DxQuerySet: CreateQueryHeap failed (0x{(uint)hr.Value:X8})");
            return ErrorCode.Unknown;
        }

        m_heap = heap;
        return Result.Ok;
    }

    public void Cleanup()
    {
        if (m_heap != null)
        {
            _ = m_heap->Release();
            m_heap = null;
        }
    }

    /// The FAMILY the heap is created for.
    public static D3D12_QUERY_HEAP_TYPE ToQueryHeapType(QueryType t) => t switch
    {
        QueryType.Timestamp => D3D12_QUERY_HEAP_TYPE.D3D12_QUERY_HEAP_TYPE_TIMESTAMP,
        QueryType.Occlusion => D3D12_QUERY_HEAP_TYPE.D3D12_QUERY_HEAP_TYPE_OCCLUSION,
        QueryType.PipelineStatistics =>
            D3D12_QUERY_HEAP_TYPE.D3D12_QUERY_HEAP_TYPE_PIPELINE_STATISTICS,
        _ => D3D12_QUERY_HEAP_TYPE.D3D12_QUERY_HEAP_TYPE_TIMESTAMP,
    };

    /// The query itself, named at Begin and End.
    public static D3D12_QUERY_TYPE ToDxQueryType(QueryType t) => t switch
    {
        QueryType.Timestamp => D3D12_QUERY_TYPE.D3D12_QUERY_TYPE_TIMESTAMP,
        QueryType.Occlusion => D3D12_QUERY_TYPE.D3D12_QUERY_TYPE_OCCLUSION,
        QueryType.PipelineStatistics =>
            D3D12_QUERY_TYPE.D3D12_QUERY_TYPE_PIPELINE_STATISTICS,
        _ => D3D12_QUERY_TYPE.D3D12_QUERY_TYPE_TIMESTAMP,
    };
}
