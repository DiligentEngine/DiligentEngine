using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// One ray tracing state object.
///
/// D3D12 describes these as a list of SUBOBJECTS rather than a struct: one DXIL library per
/// stage, one hit group per triangle or procedural group, then the shader config, the pipeline
/// config and the global root signature. The state object is created from that list in one
/// call, so every array it points into has to be alive and stable until it returns, which is
/// what DxScratch is for.
///
/// Export names reach D3D12 as UTF-16. A C# string is UTF-16 already, so they are stored as
/// strings and copied into the arena where D3D12 is called; the Beef kept them narrow and
/// widened a character at a time.
internal sealed unsafe class DxRayTracingPipeline : IRayTracingPipeline
{
    /// One export name per group, in the description's group order, which is what a caller
    /// asking for shader group handles indexes by.
    private readonly List<string> m_groupExportNames = [];

    /// Owned, released in Cleanup.
    private ID3D12StateObject* m_stateObject;

    /// Owned, released in Cleanup.
    private ID3D12StateObjectProperties* m_properties;

    /// NOT owned.
    private DxPipelineLayout? m_layout;

    /// The device's tables, BORROWED: the handles a descriptor names are looked up here.
    public DxTables? Tables { get; set; }

    public IPipelineLayout Layout => m_layout!;

    public ID3D12StateObject* Handle => m_stateObject;

    public ID3D12StateObjectProperties* Properties => m_properties;

    public DxPipelineLayout? PipelineLayout => m_layout;

    public IReadOnlyList<string> GroupExportNames => m_groupExportNames;

    public Result Initialize(ID3D12Device* device, RayTracingPipelineDesc desc)
    {
        m_layout = DxTables.LookUp(Tables, desc.Layout);
        if (m_layout == null)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"DxRayTracingPipeline: the pipeline layout is null");
            return ErrorCode.Unknown;
        }

        ID3D12Device5* device5 = null;
        Guid device5Iid = ID3D12Device5.IID_Guid;
        HRESULT qiHr = device->QueryInterface(&device5Iid, (void**)&device5);
        if (qiHr.Failed || (device5 == null))
        {
            GlobalLogger.Log(LogLevel.Error,
                $"DxRayTracingPipeline: QueryInterface for ID3D12Device5 failed (0x{(uint)qiHr.Value:X8})");
            return ErrorCode.Unknown;
        }

        try
        {
            ReadOnlySpan<ProgrammableStage> stages = desc.Stages.Span;
            ReadOnlySpan<RayTracingShaderGroup> groups = desc.Groups.Span;

            // The modules that actually resolve, with the entry point name each exports.
            List<(DxShaderModule Module, string Export)> exported = [];
            foreach (ProgrammableStage stage in stages)
            {
                DxShaderModule? module = DxTables.LookUp(Tables, stage.Module);
                if (module == null)
                {
                    continue;
                }

                exported.Add((module, stage.ResolvedEntryPoint(module.EntryPoint)
                    ?? string.Empty));
            }

            // The hit group names, one per hit group, in the order the groups declare them.
            List<string> hitGroupNames = [];
            for (int i = 0; i < groups.Length; i++)
            {
                if ((groups[i].Type == RayTracingShaderGroupType.TrianglesHitGroup)
                    || (groups[i].Type == RayTracingShaderGroupType.ProceduralHitGroup))
                {
                    hitGroupNames.Add($"HitGroup{i}");
                }
            }

            using DxScratch scratch = new DxScratch(
                ScratchBytesFor(exported, hitGroupNames));

            // Every wide name, bytecode copy and description below lives in the arena, so
            // nothing a subobject points at can move before CreateStateObject returns: the
            // export names first, then the libraries that point at them.
            D3D12_EXPORT_DESC* exports = (exported.Count != 0)
                ? scratch.Alloc<D3D12_EXPORT_DESC>(exported.Count)
                : null;

            D3D12_DXIL_LIBRARY_DESC* libraries = (exported.Count != 0)
                ? scratch.Alloc<D3D12_DXIL_LIBRARY_DESC>(exported.Count)
                : null;

            for (int i = 0; i < exported.Count; i++)
            {
                exports[i].Name = scratch.AllocWide(exported[i].Export);
                exports[i].Flags = D3D12_EXPORT_FLAGS.D3D12_EXPORT_FLAG_NONE;

                libraries[i].DXILLibrary.pShaderBytecode =
                    scratch.AllocBytes(exported[i].Module.Bytecode);
                libraries[i].DXILLibrary.BytecodeLength =
                    (nuint)exported[i].Module.Bytecode.Length;
                libraries[i].NumExports = 1;
                libraries[i].pExports = exports + i;
            }

            // The hit groups. A shader index names a STAGE, so it reads out of the export
            // names above, and one past their end is ignored rather than trusted.
            D3D12_HIT_GROUP_DESC* hitGroups = (hitGroupNames.Count != 0)
                ? scratch.Alloc<D3D12_HIT_GROUP_DESC>(hitGroupNames.Count)
                : null;

            int hitIdx = 0;
            for (int i = 0; i < groups.Length; i++)
            {
                RayTracingShaderGroup group = groups[i];
                if ((group.Type != RayTracingShaderGroupType.TrianglesHitGroup)
                    && (group.Type != RayTracingShaderGroupType.ProceduralHitGroup))
                {
                    continue;
                }

                hitGroups[hitIdx].HitGroupExport =
                    scratch.AllocWide(hitGroupNames[hitIdx]);
                hitGroups[hitIdx].Type =
                    (group.Type == RayTracingShaderGroupType.TrianglesHitGroup)
                        ? D3D12_HIT_GROUP_TYPE.D3D12_HIT_GROUP_TYPE_TRIANGLES
                        : D3D12_HIT_GROUP_TYPE
                            .D3D12_HIT_GROUP_TYPE_PROCEDURAL_PRIMITIVE;

                hitGroups[hitIdx].ClosestHitShaderImport =
                    ExportNameAt(exports, exported.Count, group.ClosestHitShaderIndex);
                hitGroups[hitIdx].AnyHitShaderImport =
                    ExportNameAt(exports, exported.Count, group.AnyHitShaderIndex);
                hitGroups[hitIdx].IntersectionShaderImport =
                    ExportNameAt(exports, exported.Count, group.IntersectionShaderIndex);

                hitIdx++;
            }

            // The export name each group answers to, in the description's order.
            int namedHitGroup = 0;
            for (int i = 0; i < groups.Length; i++)
            {
                RayTracingShaderGroup group = groups[i];
                if (group.Type == RayTracingShaderGroupType.General)
                {
                    // A standalone shader is exported under its own entry point name.
                    m_groupExportNames.Add(
                        (group.GeneralShaderIndex != RayTracingShaderGroup.UnusedShader)
                            && (group.GeneralShaderIndex < exported.Count)
                                ? exported[(int)group.GeneralShaderIndex].Export
                                : string.Empty);
                }
                else
                {
                    m_groupExportNames.Add(hitGroupNames[namedHitGroup]);
                    namedHitGroup++;
                }
            }

            // Three singular subobjects beyond the libraries and hit groups.
            D3D12_RAYTRACING_SHADER_CONFIG* shaderConfig =
                scratch.Alloc<D3D12_RAYTRACING_SHADER_CONFIG>();
            shaderConfig->MaxPayloadSizeInBytes = (desc.MaxPayloadSize > 0)
                ? desc.MaxPayloadSize
                : 32;
            shaderConfig->MaxAttributeSizeInBytes = (desc.MaxAttributeSize > 0)
                ? desc.MaxAttributeSize
                : 8;

            D3D12_RAYTRACING_PIPELINE_CONFIG* pipelineConfig =
                scratch.Alloc<D3D12_RAYTRACING_PIPELINE_CONFIG>();
            pipelineConfig->MaxTraceRecursionDepth = desc.MaxRecursionDepth;

            D3D12_GLOBAL_ROOT_SIGNATURE* globalRootSig =
                scratch.Alloc<D3D12_GLOBAL_ROOT_SIGNATURE>();
            globalRootSig->pGlobalRootSignature = m_layout.Handle;

            D3D12_STATE_SUBOBJECT* subobjects =
                scratch.Alloc<D3D12_STATE_SUBOBJECT>(exported.Count + hitGroupNames.Count + 3);

            int soIdx = 0;
            for (int i = 0; i < exported.Count; i++)
            {
                subobjects[soIdx].Type =
                    D3D12_STATE_SUBOBJECT_TYPE.D3D12_STATE_SUBOBJECT_TYPE_DXIL_LIBRARY;
                subobjects[soIdx].pDesc = libraries + i;
                soIdx++;
            }

            for (int i = 0; i < hitGroupNames.Count; i++)
            {
                subobjects[soIdx].Type =
                    D3D12_STATE_SUBOBJECT_TYPE.D3D12_STATE_SUBOBJECT_TYPE_HIT_GROUP;
                subobjects[soIdx].pDesc = hitGroups + i;
                soIdx++;
            }

            subobjects[soIdx].Type = D3D12_STATE_SUBOBJECT_TYPE
                .D3D12_STATE_SUBOBJECT_TYPE_RAYTRACING_SHADER_CONFIG;
            subobjects[soIdx].pDesc = shaderConfig;
            soIdx++;

            subobjects[soIdx].Type = D3D12_STATE_SUBOBJECT_TYPE
                .D3D12_STATE_SUBOBJECT_TYPE_RAYTRACING_PIPELINE_CONFIG;
            subobjects[soIdx].pDesc = pipelineConfig;
            soIdx++;

            subobjects[soIdx].Type = D3D12_STATE_SUBOBJECT_TYPE
                .D3D12_STATE_SUBOBJECT_TYPE_GLOBAL_ROOT_SIGNATURE;
            subobjects[soIdx].pDesc = globalRootSig;
            soIdx++;

            D3D12_STATE_OBJECT_DESC stateObjDesc = default;
            stateObjDesc.Type =
                D3D12_STATE_OBJECT_TYPE.D3D12_STATE_OBJECT_TYPE_RAYTRACING_PIPELINE;
            stateObjDesc.NumSubobjects = (uint)soIdx;
            stateObjDesc.pSubobjects = subobjects;

            ID3D12StateObject* stateObject = null;
            Guid iid = ID3D12StateObject.IID_Guid;
            HRESULT hr = device5->CreateStateObject(&stateObjDesc, &iid,
                (void**)&stateObject);

            if (hr.Failed || (stateObject == null))
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"DxRayTracingPipeline: CreateStateObject failed (0x{(uint)hr.Value:X8})");
                return ErrorCode.Unknown;
            }

            m_stateObject = stateObject;

            // The properties interface is how a shader identifier is looked up. Its absence is
            // not fatal here; GetShaderIdentifier answers null instead.
            ID3D12StateObjectProperties* properties = null;
            Guid propsIid = ID3D12StateObjectProperties.IID_Guid;
            if (m_stateObject->QueryInterface(&propsIid, (void**)&properties).Succeeded)
            {
                m_properties = properties;
            }

            return Result.Ok;
        }
        finally
        {
            _ = device5->Release();
        }
    }

    /// The 32 byte shader identifier for an export, or null when it cannot be resolved.
    public void* GetShaderIdentifier(string exportName)
    {
        if (m_properties == null)
        {
            return null;
        }

        fixed (char* wide = exportName)
        {
            // A C# string is already null terminated in memory, which is what makes the pin
            // enough here where the Beef had to build a wide copy.
            return m_properties->GetShaderIdentifier(wide);
        }
    }

    public void Cleanup()
    {
        if (m_properties != null)
        {
            _ = m_properties->Release();
            m_properties = null;
        }

        if (m_stateObject != null)
        {
            _ = m_stateObject->Release();
            m_stateObject = null;
        }

        m_groupExportNames.Clear();
    }

    /// The wide name of export `index`, or null for the unused marker or one out of range.
    private static char* ExportNameAt(D3D12_EXPORT_DESC* exports, int count, uint index)
    {
        if ((index == RayTracingShaderGroup.UnusedShader) || (index >= count))
        {
            return null;
        }

        return (char*)exports[index].Name.Value;
    }

    /// Room for every name, bytecode and description this call keeps out of line, with slack
    /// for each one's alignment padding.
    private static nuint ScratchBytesFor(List<(DxShaderModule Module, string Export)> exported,
        List<string> hitGroupNames)
    {
        nuint total = 1024;

        foreach ((DxShaderModule module, string export) in exported)
        {
            total += (nuint)module.Bytecode.Length + 64;
            total += ((nuint)export.Length + 1) * sizeof(char);
            total += (nuint)sizeof(D3D12_EXPORT_DESC);
            total += (nuint)sizeof(D3D12_DXIL_LIBRARY_DESC);
            total += (nuint)sizeof(D3D12_STATE_SUBOBJECT) + 16;
        }

        foreach (string name in hitGroupNames)
        {
            total += ((nuint)name.Length + 1) * sizeof(char);
            total += (nuint)sizeof(D3D12_HIT_GROUP_DESC);
            total += (nuint)sizeof(D3D12_STATE_SUBOBJECT) + 16;
        }

        return total;
    }
}
