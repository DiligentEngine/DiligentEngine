using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.RHI;
using Diligent.Shaders;
using Diligent.VFS;
using FileMode = Diligent.Core.IO.FileMode;

namespace Diligent.Samples.Framework;

/// Where an RHI sample's shaders come from: their files under Data/Samples/RHI, each naming its
/// entry points in its own comments (// entry: vertex VSMain), compiled with DXC as the sample
/// starts; or, where there is no shader compiler (Android), the pack Tools.ShaderPack --entries
/// cooks from the same files (Data/Samples/RHI/shaders.dpak).
///
/// Opened by SampleApp before the sample's OnInit, closed after its OnShutdown.
public sealed class SampleShaders : IDisposable
{
    /// The pack's name in the folder.
    public const string PackFileName = "shaders.dpak";

    /// The data mount the files are in; not owned.
    private IFileSystem? m_data;
    private string m_folder = string.Empty;
    private ShaderCompiler? m_compiler;
    private CookedShaderPack? m_pack;

    public bool HasCompiler => m_compiler != null;

    public bool HasPack => m_pack != null;

    /// folder (in data, the data mount) holds the samples' shader files (Samples/RHI). Its
    /// shaders.dpak, if there is one, is read too, for when no compiler is: a cooked pack never
    /// wins over the files. data outlives this.
    public void Open(IFileSystem data, string folder)
    {
        Close();
        m_data = data;
        m_folder = folder;

        ShaderCompiler compiler = new ShaderCompiler();
        if (compiler.Initialize().IsOk)
        {
            m_compiler = compiler;
        }
        else
        {
            compiler.Dispose();
        }

        string packPath = string.Create(CultureInfo.InvariantCulture,
            $"{folder}/{PackFileName}");
        IStream? stream = data?.Open(packPath, FileMode.Read);
        if (stream == null)
        {
            return;
        }

        try
        {
            CookedShaderPack pack = new CookedShaderPack();
            if (pack.Read(stream).IsOk)
            {
                m_pack = pack;
            }
            else
            {
                Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"SampleShaders: '{packPath}' could not be read"));
            }
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }

    public void Close()
    {
        m_compiler?.Dispose();
        m_compiler = null;
        m_pack = null;
    }

    public void Dispose() => Close();

    /// The module for one entry of file (relative to the folder,
    /// "Sample001_Triangle/Shader.hlsl").
    public Result<ShaderModuleHandle> Load(IDevice device, string file,

        // QUALIFIED: Diligent.RHI has its own ShaderStage, a set of stages.
        Shaders.ShaderStage stage, string entryPoint, string label, string shaderModel)
    {
        ArgumentNullException.ThrowIfNull(device);

        if (m_compiler != null)
        {
            string path = string.Create(CultureInfo.InvariantCulture, $"{m_folder}/{file}");
            IStream? stream = m_data?.Open(path, FileMode.Read);
            try
            {
                List<byte> bytes = [];
                if (stream != null)
                {
                    int size = (int)stream.Size();
                    for (int i = 0; i < size; i++)
                    {
                        bytes.Add(0);
                    }
                }

                if ((stream == null)
                    || (stream.Read(CollectionsMarshal.AsSpan(bytes)) != bytes.Count))
                {
                    Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"SampleShaders: no shader file '{path}'"));
                    return ErrorCode.NotFound;
                }

                return ShaderHelpers.CompileToModule(m_compiler, device,
                    CollectionsMarshal.AsSpan(bytes), stage, entryPoint, label, shaderModel);
            }
            finally
            {
                (stream as IDisposable)?.Dispose();
            }
        }

        string name = ShaderPackCooker.EntryShaderName(file, entryPoint);
        if (m_pack == null)
        {
            Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"SampleShaders: no shader compiler and no cooked pack for '{name}'"));
            return ErrorCode.NotFound;
        }

        CookedShaderFormat format = (device.Type == DeviceType.DX12)
            ? CookedShaderFormat.Dxil
            : CookedShaderFormat.SpirV;
        if (!m_pack.Find(name, stage, ShaderFlags.None, format)
            .TryGetValue(out ReadOnlyMemory<byte> blob))
        {
            Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"SampleShaders: '{name}' is not in the cooked pack (Tools.ShaderPack --entries)"));
            return ErrorCode.NotFound;
        }

        ShaderModuleDesc desc = new ShaderModuleDesc
        {
            Code = blob,
            Label = label,
            EntryPoint = entryPoint,
        };

        return device.CreateShaderModule(desc);
    }
}
