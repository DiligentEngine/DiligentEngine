namespace Diligent.Shaders;

using global::System;
using global::System.Collections.Generic;
using global::System.Globalization;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.VFS;

/// Builds and owns a ready to use ShaderSystem for a device.
///
/// This exists so the pack versus development decision is made ONCE, in one place, and every
/// consumer resolves shaders the same way. The two modes:
///
///   development  DXC plus a file provider over the data mount's Shaders folder, compiling
///                on demand with hot reload
///   shipped      the cooked Shaders/shaders.dpak read from that same mount, prebuilt blobs
///                in the device's format, no compiler at all
///
/// BOTH read through the application's data mount and nothing else. There is no probing
/// beside the executable and none of the working directory: the application resolves the data
/// root once and hands the mount down.
///
/// DEVELOPMENT WINS whenever both a compiler and a source root exist. A stray pack next to
/// the binaries must never quietly take over a working development setup, because that kills
/// hot reload with one log line and nothing else. Losing it has to be a choice: the
/// environment override, or a Shaders/.pack-first marker in the data root, which an editor
/// distribution ships (its sources there to cook an export's pack from, the pack its own
/// start). The development tree never has the marker, so its hot reload stays.
///
/// IDisposable where the Beef had a destructor: it owns the shader system, which owns GPU
/// modules, and the ORDER of the teardown is the whole point of Shutdown.
public sealed class ShaderSystemHost : IDisposable
{
    /// The layout under the data root, spelled once.
    public const string ShaderFolder = "Engine/Shaders";

    public const string ShaderPackFile = "shaders.dpak";

    public const string ShaderPackPath = "Engine/Shaders/shaders.dpak";

    /// A data root that ships the sources AND a pack and wants the pack.
    public const string ShaderPackFirstMarker = "Engine/Shaders/.pack-first";

    /// Set in the environment to test a shipped configuration on a development machine.
    private const string PackEnvironmentVariable = "OPTION_USE_SHADER_PACK";

    private ShaderCompiler? m_compiler;

    private CookedShaderPack? m_pack;

    private FileShaderSourceProvider? m_provider;

    private ShaderSystem? m_shaders;

    /// BORROWED: the application owns the data mount and outlives this.
    private IFileSystem? m_dataFileSystem;

    public ShaderSystem? System => m_shaders;

    public bool IsReady => m_shaders != null;

    /// Whether prebuilt blobs are being served rather than compiled on demand.
    public bool UsingPack => m_pack != null;

    /// The cooked variant count in pack mode, zero otherwise. For diagnostics.
    public int PackVariantCount => m_pack?.Count ?? 0;

    /// Builds the shader system for a device from the application's data mount, BORROWED for
    /// the host's lifetime.
    ///
    /// Returns an error only when NEITHER a compiler nor a pack is available, since nothing
    /// could then resolve a shader.
    public Result Initialize(Diligent.RHI.IDevice device, IFileSystem? dataFileSystem,
        ShaderPackPolicy policy = ShaderPackPolicy.Automatic)
    {
        // DXC is OPTIONAL: it is only needed in development. A shipped build with a cooked
        // pack renders with no compiler at all.
        ShaderCompiler compiler = new ShaderCompiler();
        if (!compiler.Initialize().IsOk)
        {
            compiler.Dispose();
        }
        else
        {
            m_compiler = compiler;
        }

        m_dataFileSystem = dataFileSystem;

        // Sources present means stage files, not the folder: a dist stages ONLY the cooked
        // pack under Shaders/, and an editor dist ships DXC too, so judging by the folder
        // alone put that dist in development mode over an empty corpus.
        bool haveSources = (dataFileSystem != null) && HasShaderSources(dataFileSystem);
        bool devPossible = (m_compiler != null) && haveSources;
        bool wantPack = WantPack(policy, devPossible);
        bool havePack = wantPack && LoadPack();

        if ((m_compiler == null) && !havePack)
        {
            return ErrorCode.Unknown;
        }

        m_shaders = (m_compiler != null)
            ? new ShaderSystem(m_compiler, device)
            : new ShaderSystem(device);

        if (havePack)
        {
            m_shaders.SetCookedPack(m_pack);
            string andCompile = (m_compiler != null)
                ? ", and registered sources still compile"
                : string.Empty;
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Diligent.Shaders: cooked pack with {m_pack!.Count} variants{andCompile}"));

            // A registered source (a project's custom shader in an editor dist) includes the
            // engine's .hlsli files, so with a compiler and the sources at hand they resolve
            // through the provider. The engine's own shaders still come from the pack.
            if ((m_compiler != null) && haveSources)
            {
                AttachIncludeResolver();
            }

            return Result.Ok;
        }

        if (wantPack)
        {
            Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Diligent.Shaders: pack mode was requested but no usable {ShaderPackPath} was found in the data root, so this falls back to compiling on demand"));
        }

        AttachFileProvider();
        return Result.Ok;
    }

    /// Resolves a variant to a GPU module, or an invalid handle when nothing is ready.
    public ShaderModuleHandle GetVariant(string name, ShaderStage stage, ShaderFlags flags) =>
        m_shaders?.GetVariant(name, stage, flags) ?? ShaderModuleHandle.Invalid;

    public void Shutdown()
    {
        // The shader system goes FIRST: it owns the cached GPU modules and destroys them
        // through the device, which must still be alive.
        m_shaders?.Dispose();
        m_shaders = null;
        m_provider = null;
        m_pack = null;
        m_compiler?.Dispose();
        m_compiler = null;
    }

    public void Dispose() => Shutdown();

    /// True when Shaders/ holds at least one .hlsl stage file or .hlsli include, the
    /// development corpus; false for a missing folder or one holding only the cooked pack.
    private static bool HasShaderSources(IFileSystem dataFileSystem)
    {
        if (!dataFileSystem.Exists(ShaderFolder))
        {
            return false;
        }

        if (dataFileSystem is not IEnumerableFileSystem enumerable)
        {
            // A mount that cannot list: the folder is the only evidence.
            return true;
        }

        List<DirEntry> entries = [];
        if (!enumerable.Enumerate(ShaderFolder, entries).IsOk)
        {
            return false;
        }

        foreach (DirEntry entry in entries)
        {
            if (entry.IsDirectory)
            {
                continue;
            }

            if (entry.Name.EndsWith(".hlsl", StringComparison.Ordinal)
                || entry.Name.EndsWith(".hlsli", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private bool WantPack(ShaderPackPolicy policy, bool devPossible)
    {
        switch (policy)
        {
            case ShaderPackPolicy.ForcePack:
                return true;

            case ShaderPackPolicy.ForceDev:
                return false;

            default:
                if (!devPossible)
                {
                    return true;
                }

                // Development works, so only a distribution's marker or an explicit
                // environment override chooses the pack. An UNSET variable is not an empty
                // one: the Beef read it into a string and took the error as the answer, which
                // in C# is a null.
                if ((m_dataFileSystem != null)
                    && m_dataFileSystem.Exists(ShaderPackFirstMarker))
                {
                    return true;
                }

                string? value =
                    Environment.GetEnvironmentVariable(PackEnvironmentVariable);
                return !string.IsNullOrEmpty(value);
        }
    }

    private void AttachFileProvider()
    {
        FileShaderSourceProvider provider = new FileShaderSourceProvider();
        if ((m_dataFileSystem == null)
            || !provider.Initialize(m_dataFileSystem, ShaderFolder).IsOk)
        {
            // No source folder: only an explicit RegisterSource will resolve anything.
            Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Diligent.Shaders: no {ShaderFolder} folder in the data root, so only explicitly registered shaders will resolve"));
            return;
        }

        m_provider = provider;
        m_shaders!.SetSourceProvider(m_provider);

        // The provider is the include resolver too, so an #include is read back through the
        // same mount the sources came from.
        m_shaders.SetIncludeResolver(m_provider);
    }

    /// The file provider as the include resolver only, beside a pack that serves the sources.
    private void AttachIncludeResolver()
    {
        FileShaderSourceProvider provider = new FileShaderSourceProvider();
        if (!provider.Initialize(m_dataFileSystem!, ShaderFolder).IsOk)
        {
            return;
        }

        m_provider = provider;
        m_shaders!.SetIncludeResolver(m_provider);
    }

    /// Reads the cooked pack from the data mount, and from nowhere else.
    ///
    /// No probing beside the executable and none of the working directory: a dist stages its
    /// pack inside its own data root, so the mount is the only place it can be.
    private bool LoadPack()
    {
        if ((m_dataFileSystem == null) || !m_dataFileSystem.Exists(ShaderPackPath))
        {
            return false;
        }

        IStream? stream = m_dataFileSystem.Open(ShaderPackPath, FileMode.Read);
        if (stream == null)
        {
            return false;
        }

        try
        {
            CookedShaderPack pack = new CookedShaderPack();

            // An empty pack is treated as no pack: it would resolve nothing, and falling back
            // to development is better than failing every lookup.
            if (pack.Read(stream).IsOk && !pack.IsEmpty)
            {
                m_pack = pack;
                return true;
            }

            return false;
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }
}
