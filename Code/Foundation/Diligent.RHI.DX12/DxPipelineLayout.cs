using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// The root signature: every bind group flattened into D3D12 root parameters.
///
/// A group becomes up to TWO descriptor tables, one for CBV/SRV/UAV and one for samplers,
/// because those come from different heaps. Bindings with dynamic offsets are lifted OUT of the
/// tables into root descriptors, since a root descriptor's address is set per draw and a
/// table's is not. Push constants become root 32 bit constants in the space just past the last
/// group.
///
/// The map from group index to root parameter is kept because nothing else can recover it: a
/// group with no CBV/SRV/UAV bindings contributes no table and the indices stop matching.
internal sealed unsafe class DxPipelineLayout : IPipelineLayout
{
    private readonly List<int> m_rootParamMap = [];

    private readonly List<DynamicRootEntry> m_dynamicRootEntries = [];

    /// Owned, released in Cleanup.
    private ID3D12RootSignature* m_rootSig;

    /// The device's tables, BORROWED: the handles a descriptor names are looked up here.
    public DxTables? Tables { get; set; }

    public ID3D12RootSignature* Handle => m_rootSig;

    public int PushConstantRootIndex { get; private set; } = -1;

    public uint NumBindGroups { get; private set; }

    public ReadOnlySpan<DynamicRootEntry> DynamicRootEntries => CollectionsMarshal.AsSpan(m_dynamicRootEntries);

    public int GetCbvSrvUavRootIndex(uint gi) =>
        ((int)gi * 2 < m_rootParamMap.Count) ? m_rootParamMap[(int)gi * 2] : -1;

    public int GetSamplerRootIndex(uint gi) =>
        (((int)gi * 2) + 1 < m_rootParamMap.Count) ? m_rootParamMap[((int)gi * 2) + 1] : -1;

    public Result Initialize(ID3D12Device* device, PipelineLayoutDesc d)
    {
        ReadOnlySpan<BindGroupLayoutHandle> groups = d.BindGroupLayouts.Span;
        NumBindGroups = (uint)groups.Length;

        List<D3D12_ROOT_PARAMETER> rootParams = [];

        m_rootParamMap.Clear();
        for (int i = 0; i < groups.Length * 2; i++)
        {
            m_rootParamMap.Add(-1);
        }

        // ONE flat list of ranges with a (start, count) window per table, and the root
        // parameters' pointers written only once it has stopped growing.
        //
        // The Beef gave each table a `scope::` list and handed D3D12 its `.Ptr`, which stayed
        // valid because the lists lived to the end of the method and the comment said so. A C#
        // List has no stable address at all, and there is no bounded number of `fixed` blocks
        // to nest here, one table per group. So the ranges are copied into a single unmanaged
        // block below and the pointers point into that, which is freed once the signature has
        // been serialised.
        List<D3D12_DESCRIPTOR_RANGE> allRanges = [];
        List<(int Param, int Start, int Count)> tableWindows = [];

        for (int gi = 0; gi < groups.Length; gi++)
        {
            DxBindGroupLayout? layout = DxTables.LookUp(Tables, groups[gi]);
            if (layout == null)
            {
                return ErrorCode.Unknown;
            }

            int csvStart = allRanges.Count;
            int csvCount = 0;
            int sampStart = 0;
            int sampCount = 0;
            uint dynIdx = 0;

            // Samplers are gathered after the others, so each table's ranges are contiguous in
            // the one list.
            List<D3D12_DESCRIPTOR_RANGE> sampRanges = [];

            foreach (DxBindingRangeInfo r in layout.Ranges)
            {
                if (r.HasDynamicOffset)
                {
                    D3D12_ROOT_PARAMETER_TYPE pt;
                    switch (r.Type)
                    {
                        case BindingType.UniformBuffer:
                            pt = D3D12_ROOT_PARAMETER_TYPE.D3D12_ROOT_PARAMETER_TYPE_CBV;
                            break;

                        case BindingType.StorageBufferReadOnly:
                            pt = D3D12_ROOT_PARAMETER_TYPE.D3D12_ROOT_PARAMETER_TYPE_SRV;
                            break;

                        case BindingType.StorageBufferReadWrite:
                            pt = D3D12_ROOT_PARAMETER_TYPE.D3D12_ROOT_PARAMETER_TYPE_UAV;
                            break;

                        default:
                            // Only buffers can be root descriptors.
                            continue;
                    }

                    D3D12_ROOT_PARAMETER p = default;
                    p.ParameterType = pt;
                    p.ShaderVisibility =
                        D3D12_SHADER_VISIBILITY.D3D12_SHADER_VISIBILITY_ALL;
                    p.Descriptor.ShaderRegister = r.Binding;
                    p.Descriptor.RegisterSpace = (uint)gi;

                    DynamicRootEntry entry = new DynamicRootEntry
                    {
                        GroupIndex = (uint)gi,
                        DynamicIndex = dynIdx,
                        RootParamIndex = rootParams.Count,
                        ParamType = pt,
                    };

                    m_dynamicRootEntries.Add(entry);
                    rootParams.Add(p);
                    dynIdx++;
                    continue;
                }

                D3D12_DESCRIPTOR_RANGE dr = default;
                dr.RangeType = DxConversions.ToDescriptorRangeType(r.Type);
                dr.NumDescriptors = r.Count;
                dr.BaseShaderRegister = r.Binding;
                dr.RegisterSpace = (uint)gi;
                dr.OffsetInDescriptorsFromTableStart = r.HeapOffset;

                if (r.IsSampler)
                {
                    sampRanges.Add(dr);
                }
                else
                {
                    allRanges.Add(dr);
                    csvCount++;
                }
            }

            if (csvCount != 0)
            {
                D3D12_ROOT_PARAMETER p = default;
                p.ParameterType =
                    D3D12_ROOT_PARAMETER_TYPE.D3D12_ROOT_PARAMETER_TYPE_DESCRIPTOR_TABLE;
                p.ShaderVisibility = D3D12_SHADER_VISIBILITY.D3D12_SHADER_VISIBILITY_ALL;
                p.DescriptorTable.NumDescriptorRanges = (uint)csvCount;
                m_rootParamMap[gi * 2] = rootParams.Count;
                tableWindows.Add((rootParams.Count, csvStart, csvCount));
                rootParams.Add(p);
            }

            if (sampRanges.Count != 0)
            {
                sampStart = allRanges.Count;
                sampCount = sampRanges.Count;
                allRanges.AddRange(sampRanges);

                D3D12_ROOT_PARAMETER p = default;
                p.ParameterType =
                    D3D12_ROOT_PARAMETER_TYPE.D3D12_ROOT_PARAMETER_TYPE_DESCRIPTOR_TABLE;
                p.ShaderVisibility = D3D12_SHADER_VISIBILITY.D3D12_SHADER_VISIBILITY_ALL;
                p.DescriptorTable.NumDescriptorRanges = (uint)sampCount;
                m_rootParamMap[(gi * 2) + 1] = rootParams.Count;
                tableWindows.Add((rootParams.Count, sampStart, sampCount));
                rootParams.Add(p);
            }
        }

        // Push constants become root 32 bit constants, in the register space just past the last
        // bind group so they cannot collide with one.
        foreach (PushConstantRange pc in d.PushConstantRanges.Span)
        {
            if (PushConstantRootIndex < 0)
            {
                PushConstantRootIndex = rootParams.Count;
            }

            D3D12_ROOT_PARAMETER p = default;
            p.ParameterType =
                D3D12_ROOT_PARAMETER_TYPE.D3D12_ROOT_PARAMETER_TYPE_32BIT_CONSTANTS;
            p.ShaderVisibility = D3D12_SHADER_VISIBILITY.D3D12_SHADER_VISIBILITY_ALL;
            p.Constants.ShaderRegister = pc.Offset / 4;
            p.Constants.RegisterSpace = NumBindGroups;
            p.Constants.Num32BitValues = pc.Size / 4;
            rootParams.Add(p);
        }

        // The ranges' stable home, which outlives nothing but this call.
        D3D12_DESCRIPTOR_RANGE* ranges = null;
        if (allRanges.Count != 0)
        {
            ranges = (D3D12_DESCRIPTOR_RANGE*)NativeMemory.Alloc(
                (nuint)allRanges.Count * (nuint)sizeof(D3D12_DESCRIPTOR_RANGE));
            CollectionsMarshal.AsSpan(allRanges).CopyTo(new Span<D3D12_DESCRIPTOR_RANGE>(ranges,
                allRanges.Count));
        }

        try
        {
            foreach ((int param, int start, int count) in tableWindows)
            {
                D3D12_ROOT_PARAMETER p = rootParams[param];
                p.DescriptorTable.pDescriptorRanges = ranges + start;
                p.DescriptorTable.NumDescriptorRanges = (uint)count;
                rootParams[param] = p;
            }

            return Serialize(device, rootParams);
        }
        finally
        {
            if (ranges != null)
            {
                NativeMemory.Free(ranges);
            }
        }
    }

    public void Cleanup()
    {
        if (m_rootSig != null)
        {
            _ = m_rootSig->Release();
            m_rootSig = null;
        }
    }

    /// Serialises `rootParams` and creates the signature from the blob.
    ///
    /// Its own method so the parameters can be pinned with one `fixed`, which is also the only
    /// point at which the range pointers written above have to still be good.
    private Result Serialize(ID3D12Device* device, List<D3D12_ROOT_PARAMETER> rootParams)
    {
        ID3DBlob* sigBlob = null;
        ID3DBlob* errBlob = null;

        try
        {
            HRESULT hr;
            fixed (D3D12_ROOT_PARAMETER* paramPtr = CollectionsMarshal.AsSpan(rootParams))
            {
                D3D12_ROOT_SIGNATURE_DESC rsDesc = default;
                rsDesc.NumParameters = (uint)rootParams.Count;
                rsDesc.pParameters = paramPtr;
                rsDesc.Flags = D3D12_ROOT_SIGNATURE_FLAGS
                    .D3D12_ROOT_SIGNATURE_FLAG_ALLOW_INPUT_ASSEMBLER_INPUT_LAYOUT;

                hr = PInvoke.D3D12SerializeRootSignature(&rsDesc,
                    D3D_ROOT_SIGNATURE_VERSION.D3D_ROOT_SIGNATURE_VERSION_1, &sigBlob,
                    &errBlob);
            }

            if (hr.Failed)
            {
                if (errBlob != null)
                {
                    GlobalLogger.Log(LogLevel.Error,
                        $"DxPipelineLayout: {DxStrings.FromBlob(errBlob)}");
                }

                return ErrorCode.Unknown;
            }

            ID3D12RootSignature* rootSig = null;
            Guid iid = ID3D12RootSignature.IID_Guid;
            hr = device->CreateRootSignature(0, sigBlob->GetBufferPointer(),
                sigBlob->GetBufferSize(), &iid, (void**)&rootSig);

            if (hr.Failed)
            {
                return ErrorCode.Unknown;
            }

            m_rootSig = rootSig;
            return Result.Ok;
        }
        finally
        {
            if (sigBlob != null)
            {
                _ = sigBlob->Release();
            }

            if (errBlob != null)
            {
                _ = errBlob->Release();
            }
        }
    }
}
