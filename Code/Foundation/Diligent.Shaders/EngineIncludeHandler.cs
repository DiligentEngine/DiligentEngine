namespace Diligent.Shaders;

using global::System;
using global::System.Collections.Generic;
using global::System.Runtime.InteropServices.Marshalling;
using global::System.Text;
using Dxc;

/// The one include handler every compile gives DXC.
///
/// The preprocessor forms each candidate path itself, as it always has (a quoted include: the
/// includer's directory first, then each -I directory in order) and asks for it; this handler
/// serves the candidate from the caller's IShaderIncludeResolver when one is set (no disk
/// access, a miss is not found), else from disk through DXC's default handler. Either way an
/// "effect" block in the served text is expanded before DXC sees it, so an effect's include
/// works on the cook's disk route and the editor's resolver route alike. A text without an
/// effect block is served as it was read.
///
/// The Beef built the COM object by hand: a vtable of four function pointers, the three
/// IUnknown slots as static functions taking the instance back as their first argument, and a
/// reference count it maintained. [GeneratedComClass] is all of that here, so what is left is
/// the handler itself.
[GeneratedComClass]
internal sealed partial class EngineIncludeHandler : IDxcIncludeHandler
{
    private readonly IDxcUtils m_utils;

    /// Null: from disk.
    private readonly IShaderIncludeResolver? m_resolver;

    /// DXC's default handler, owned by the compiler.
    private readonly IDxcIncludeHandler? m_disk;

    public EngineIncludeHandler(IDxcUtils utils, IShaderIncludeResolver? resolver,
        IDxcIncludeHandler? disk)
    {
        m_utils = utils;
        m_resolver = resolver;
        m_disk = disk;
    }

    public unsafe int LoadSource(nint filename, out IDxcBlob? source)
    {
        source = null;
        if ((filename == 0) || ((m_resolver == null) && (m_disk == null)))
        {
            return Hresult.E_INVALIDARG;
        }

        // Every candidate the preprocessor forms is normalised the same way before the
        // resolver sees it: DXC writes the includer's directory as a "./" prefix, and on
        // Windows it separates with backslashes.
        string path = (DxcWide.Read(filename) ?? string.Empty).Replace('\\', '/');
        while (path.StartsWith("./", StringComparison.Ordinal))
        {
            path = path[2..];
        }

        if (m_resolver != null)
        {
            StringBuilder resolved = new StringBuilder();
            if (!m_resolver.LoadInclude(path, resolved))
            {
                // Not found, so the preprocessor reports the miss.
                return Hresult.ErrorFileNotFound;
            }

            return Serve(resolved.ToString(), path, out source);
        }

        int read = m_disk!.LoadSource(filename, out IDxcBlob? diskBlob);
        if ((read != Hresult.S_OK) || (diskBlob == null))
        {
            return (read != Hresult.S_OK) ? read : Hresult.E_FAIL;
        }

        ReadOnlySpan<byte> bytes = Blob.AsSpan(diskBlob);
        if ((bytes.Length >= 3) && (bytes[0] == 0xEF) && (bytes[1] == 0xBB)
            && (bytes[2] == 0xBF))
        {
            // A UTF-8 byte order mark.
            bytes = bytes[3..];
        }

        string text = Encoding.UTF8.GetString(bytes);
        if (!ShaderProperties.HasEffect(text))
        {
            // Exactly what DXC's own handler read.
            source = diskBlob;
            return Hresult.S_OK;
        }

        return Serve(text, path, out source);
    }

    /// The text as DXC compiles it: effect blocks expanded (a block with errors becomes
    /// "#error" lines at their lines in this file, which fail the compile naming them).
    private unsafe int Serve(string text, string fileName, out IDxcBlob? source)
    {
        source = null;
        string served = text;
        if (ShaderProperties.HasEffect(text))
        {
            List<ShaderEffectBlock> blocks = [];
            StringBuilder expanded = new StringBuilder();
            ShaderProperties.ExpandEffects(text, fileName, expanded, blocks);
            served = expanded.ToString();
        }

        byte[] utf8 = Encoding.UTF8.GetBytes(served);
        IDxcBlobEncoding? blob;
        fixed (byte* pinned = utf8)
        {
            // CreateBlob COPIES, so the array may go once this returns.
            m_utils.CreateBlob((nint)pinned, (uint)utf8.Length, DXC_CP.DXC_CP_UTF8, out blob);
        }

        if (blob == null)
        {
            return Hresult.E_FAIL;
        }

        source = blob;
        return Hresult.S_OK;
    }
}
