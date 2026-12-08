using System;
using Diligent.Core;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// The pipeline cache, which on D3D12 is a PIPELINE LIBRARY.
///
/// Unlike Vulkan's opaque blob, a library is a named collection the driver can serialise and
/// reload, so a later run skips recompilation. Reached through ID3D12Device1, which is why this
/// queries for the newer interface rather than using the device it was handed.
internal sealed unsafe class DxPipelineCache : IPipelineCache
{
    /// Owned, released in Cleanup.
    private ID3D12PipelineLibrary* m_library;

    public ID3D12PipelineLibrary* Handle => m_library;

    public Result Initialize(ID3D12Device* device, PipelineCacheDesc d)
    {
        ID3D12Device1* device1 = null;
        Guid device1Iid = ID3D12Device1.IID_Guid;
        if (device->QueryInterface(&device1Iid, (void**)&device1).Failed)
        {
            return ErrorCode.Unknown;
        }

        try
        {
            ID3D12PipelineLibrary* library = null;
            Guid iid = ID3D12PipelineLibrary.IID_Guid;
            HRESULT hr;

            if (d.InitialData.Length > 0)
            {
                // Pinned for the length of the call: a managed array can move, and the Beef's
                // span was already fixed memory. The library copies what it is given.
                fixed (byte* initial = d.InitialData.Span)
                {
                    hr = device1->CreatePipelineLibrary(initial, (nuint)d.InitialData.Length,
                        &iid, (void**)&library);
                }
            }
            else
            {
                hr = device1->CreatePipelineLibrary(null, 0, &iid, (void**)&library);
            }

            if (hr.Failed)
            {
                return ErrorCode.Unknown;
            }

            m_library = library;
            return Result.Ok;
        }
        finally
        {
            // QueryInterface took a reference; the library keeps its own once created.
            _ = device1->Release();
        }
    }

    public uint GetDataSize() => (m_library != null) ? (uint)m_library->GetSerializedSize() : 0;

    public Result GetData(Span<byte> outData)
    {
        if (m_library == null)
        {
            return ErrorCode.Unknown;
        }

        nuint size = m_library->GetSerializedSize();
        if ((nuint)outData.Length < size)
        {
            return ErrorCode.Unknown;
        }

        fixed (byte* dst = outData)
        {
            return m_library->Serialize(dst, size).Succeeded ? Result.Ok : ErrorCode.Unknown;
        }
    }

    public void Cleanup()
    {
        if (m_library != null)
        {
            _ = m_library->Release();
            m_library = null;
        }
    }
}
