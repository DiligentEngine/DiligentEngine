using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Text;
using Xunit;

namespace Dxc.Tests;

/// An include handler written in C#, which is the half of this binding DXC calls rather
/// than the half the engine calls.
///
/// [GeneratedComClass] is what makes a managed object into something with a vtable DXC can
/// call: the Beef laid that vtable out by hand, three IUnknown slots and a LoadSource, with
/// static functions taking the instance back as their first argument. Here the attribute is
/// the whole of it.
[GeneratedComClass]
internal sealed partial class TestIncludeHandler : IDxcIncludeHandler
{
    private readonly IDxcUtils m_utils;

    private readonly Dictionary<string, string> m_files;

    public TestIncludeHandler(IDxcUtils utils, Dictionary<string, string> files)
    {
        m_utils = utils;
        m_files = files;
    }

    /// Every name DXC asked for, in order, so a test can say what it went looking for.
    public List<string> Asked { get; } = [];

    public unsafe int LoadSource(nint filename, out IDxcBlob? source)
    {
        // A POINTER in DXC's own character width, not a marshalled string: DxcWide reads it.
        string asked = DxcWide.Read(filename) ?? string.Empty;
        Asked.Add(asked);
        source = null;

        // DXC asks with the path as written, prefixed by the current directory: match on the
        // file name alone, which is all this handler serves.
        string name = asked.Replace('\\', '/');
        int slash = name.LastIndexOf('/');
        if (slash >= 0)
        {
            name = name[(slash + 1)..];
        }

        if (!m_files.TryGetValue(name, out string? text))
        {
            return Hresult.ErrorFileNotFound;
        }

        byte[] utf8 = Encoding.UTF8.GetBytes(text);
        fixed (byte* bytes = utf8)
        {
            // CreateBlob COPIES, which is what makes this safe: the array is the test's and
            // goes away, while DXC keeps the blob for the rest of the compile.
            m_utils.CreateBlob((nint)bytes, (uint)utf8.Length, DXC_CP.DXC_CP_UTF8,
                out IDxcBlobEncoding? blob);
            source = blob;
        }

        return Hresult.S_OK;
    }
}

/// One compiler and one utils for the whole suite: creating them loads dxcompiler, and
/// nothing here mutates either.
public sealed class DxcFixture
{
    public DxcFixture()
    {
        if (Dxc.CreateCompiler(out IDxcCompiler3? compiler) == Hresult.S_OK)
        {
            Compiler = compiler;
        }

        if (Dxc.CreateUtils(out IDxcUtils? utils) == Hresult.S_OK)
        {
            Utils = utils;
        }
    }

    public IDxcCompiler3? Compiler { get; }

    public IDxcUtils? Utils { get; }

    /// Whether there is a compiler to test against.
    public bool Ready => (Compiler != null) && (Utils != null);

    /// Skips the calling case where this machine has no dxcompiler, and otherwise hands both
    /// over.
    public (IDxcCompiler3 Compiler, IDxcUtils Utils) Require()
    {
        if (!Ready)
        {
            Assert.Skip("no dxcompiler on this machine");
        }

        return (Compiler!, Utils!);
    }
}

/// The DXC binding against the dxcompiler the engine ships.
public unsafe class BindingTests : IClassFixture<DxcFixture>
{
    private const string PixelShader =
        "float4 main() : SV_Target { return float4(1, 0, 0, 1); }";

    /// SPIR-V's magic number, which says the bytes really are a module and not a DXIL
    /// container that happened to come back instead.
    private const uint SpirvMagic = 0x07230203;

    /// "DXBC", the four bytes a DXIL container opens with.
    private const uint DxilMagic = 0x43425844;

    private readonly DxcFixture m_fixture;

    public BindingTests(DxcFixture fixture) => m_fixture = fixture;

    private static readonly Guid ResultIid = typeof(IDxcResult).GUID;

    private static IDxcResult Compile(IDxcCompiler3 compiler, string source,
        IReadOnlyList<string> arguments, IDxcIncludeHandler? handler = null)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(source);
        using DxcArguments args = new DxcArguments(arguments);
        fixed (byte* bytes = utf8)
        {
            DxcBuffer buffer = default;
            buffer.Ptr = (nint)bytes;
            buffer.Size = (nuint)utf8.Length;
            buffer.Encoding = DXC_CP.DXC_CP_UTF8;

            int hr = compiler.Compile(&buffer, args.Pointer, args.Count, handler, ResultIid,
                out nint result);
            Assert.Equal(Hresult.S_OK, hr);
            Assert.NotEqual(0, result);
            return Dxc.Wrap<IDxcResult>(result);
        }
    }

    /// The compiler and utils are created at all, which is the one thing everything else
    /// stands on: a wrong CLSID or IID fails here and nowhere else.
    [Fact]
    public void TheCompilerAndUtilsAreCreated()
    {
        (IDxcCompiler3 compiler, IDxcUtils utils) = m_fixture.Require();
        Assert.NotNull(compiler);
        Assert.NotNull(utils);
    }

    /// A shader compiles to SPIR-V and the bytes are a SPIR-V module.
    ///
    /// The magic number is the point: a binding whose GetOutput slot was wrong would hand
    /// back some other blob, and a size alone would not notice.
    [Fact]
    public void AShaderCompilesToSpirv()
    {
        (IDxcCompiler3 compiler, _) = m_fixture.Require();

        IDxcResult result = Compile(compiler, PixelShader,
            ["-T", "ps_6_0", "-E", "main", "-spirv"]);
        result.GetStatus(out int status);
        Assert.Equal(Hresult.S_OK, status);

        Assert.True(result.HasOutput(DXC_OUT_KIND.DXC_OUT_OBJECT));
        Assert.Equal(DXC_OUT_KIND.DXC_OUT_OBJECT, result.PrimaryOutput());

        Guid blobIid = typeof(IDxcBlob).GUID;
        Assert.Equal(Hresult.S_OK, result.GetOutput(DXC_OUT_KIND.DXC_OUT_OBJECT, blobIid,
            out nint objPtr, out nint namePtr));
        IDxcBlob obj = Dxc.Wrap<IDxcBlob>(objPtr);

        ReadOnlySpan<byte> bytes = Blob.AsSpan(obj);
        Assert.True(bytes.Length > 0);

        // A SPIR-V module is words, so a length that is not a multiple of four is not one.
        Assert.Equal(0, bytes.Length % 4);
        Assert.Equal(SpirvMagic, MemoryMarshal.Read<uint>(bytes));

        // The name comes back as a wide blob, which is the parameter most easily got wrong:
        // it is the LAST one, so a shifted slot writes an object pointer into it.
        IDxcBlobWide? name = Dxc.WrapOrNull<IDxcBlobWide>(namePtr);
        if (name != null)
        {
            Assert.False(string.IsNullOrEmpty(Blob.AsString(name)));
        }
    }

    /// And to DXIL, which is a different output path through the same calls.
    [Fact]
    public void AShaderCompilesToDxil()
    {
        (IDxcCompiler3 compiler, _) = m_fixture.Require();

        IDxcResult result = Compile(compiler, PixelShader, ["-T", "ps_6_0", "-E", "main"]);
        result.GetStatus(out int status);
        Assert.Equal(Hresult.S_OK, status);

        Guid blobIid = typeof(IDxcBlob).GUID;
        Assert.Equal(Hresult.S_OK, result.GetOutput(DXC_OUT_KIND.DXC_OUT_OBJECT, blobIid,
            out nint objPtr, out nint _));
        ReadOnlySpan<byte> bytes = Blob.AsSpan(Dxc.Wrap<IDxcBlob>(objPtr));
        Assert.True(bytes.Length > 0);
        Assert.Equal(DxilMagic, MemoryMarshal.Read<uint>(bytes));
    }

    /// GetResult, the older single output call, hands back the same object as GetOutput.
    ///
    /// Both are checked because they are different vtable slots on different interfaces, and
    /// IDxcResult inherits the one from IDxcOperationResult: if the inherited slots were laid
    /// out wrong, this is where it shows.
    [Fact]
    public void GetResultAndGetOutputAgree()
    {
        (IDxcCompiler3 compiler, _) = m_fixture.Require();

        IDxcResult result = Compile(compiler, PixelShader,
            ["-T", "ps_6_0", "-E", "main", "-spirv"]);

        result.GetResult(out IDxcBlob? direct);
        Assert.NotNull(direct);

        Guid blobIid = typeof(IDxcBlob).GUID;
        Assert.Equal(Hresult.S_OK, result.GetOutput(DXC_OUT_KIND.DXC_OUT_OBJECT, blobIid,
            out nint objPtr, out nint _));
        IDxcBlob byKind = Dxc.Wrap<IDxcBlob>(objPtr);

        Assert.Equal(direct.GetBufferSize(), byKind.GetBufferSize());
        Assert.True(Blob.AsSpan(direct).SequenceEqual(Blob.AsSpan(byKind)));
    }

    /// A shader with an error in it returns S_OK from Compile and a FAILING status, with the
    /// diagnostic in the errors output.
    ///
    /// The two have to be told apart: a compile that ran and rejected the shader is a thing
    /// to report to whoever wrote it, not an exception, which is why Compile is PreserveSig.
    [Fact]
    public void ABadShaderReportsItsDiagnosticAndNotAnException()
    {
        (IDxcCompiler3 compiler, _) = m_fixture.Require();

        IDxcResult result = Compile(compiler, "float4 main() : SV_Target { return nope; }",
            ["-T", "ps_6_0", "-E", "main", "-spirv"]);
        result.GetStatus(out int status);
        Assert.True(Hresult.Failed(status), $"status was 0x{status:X8}");

        Assert.True(result.HasOutput(DXC_OUT_KIND.DXC_OUT_ERRORS));
        Guid utf8Iid = typeof(IDxcBlobUtf8).GUID;
        Assert.Equal(Hresult.S_OK, result.GetOutput(DXC_OUT_KIND.DXC_OUT_ERRORS, utf8Iid,
            out nint errorsPtr, out nint _));
        string? text = Blob.AsString(Dxc.Wrap<IDxcBlobUtf8>(errorsPtr));
        Assert.NotNull(text);
        Assert.Contains("nope", text, StringComparison.Ordinal);
    }

    /// OBJECT is 1 and ERRORS is 2, and asking for one through the other's interface returns
    /// E_NOINTERFACE rather than throwing or handing back the wrong blob.
    ///
    /// Written down as a test because the numbering is the easiest thing here to get
    /// backwards, and backwards is silent: the object asked for as UTF-8 text is an empty
    /// string, and the errors of a clean compile are an empty blob. Both look like success.
    [Fact]
    public void AnOutputAskedForThroughTheWrongInterfaceIsRefused()
    {
        (IDxcCompiler3 compiler, _) = m_fixture.Require();

        IDxcResult result = Compile(compiler, PixelShader,
            ["-T", "ps_6_0", "-E", "main", "-spirv"]);

        // The object is not text, so it has no UTF-8 interface.
        Guid utf8Iid = typeof(IDxcBlobUtf8).GUID;
        Assert.Equal(Hresult.E_NOINTERFACE, result.GetOutput(
            DXC_OUT_KIND.DXC_OUT_OBJECT, utf8Iid, out nint wrongPtr, out nint _));
        Assert.Equal(0, wrongPtr);

        // And an output the compile never produced is absent rather than empty.
        Assert.False(result.HasOutput(DXC_OUT_KIND.DXC_OUT_DISASSEMBLY));
    }

    /// An include handler written in C# is called, serves a file, and the shader that
    /// included it compiles.
    ///
    /// This is the one that proves the engine can put its own file system behind #include:
    /// a shader that includes a file no disk has still compiles, because the handler answered
    /// with bytes the test made up.
    [Fact]
    public void AManagedIncludeHandlerServesAFileNoDiskHas()
    {
        (IDxcCompiler3 compiler, IDxcUtils utils) = m_fixture.Require();

        Dictionary<string, string> files = new Dictionary<string, string>
        {
            ["colour.hlsli"] = "static const float4 kColour = float4(0, 1, 0, 1);",
        };
        TestIncludeHandler handler = new TestIncludeHandler(utils, files);

        IDxcResult result = Compile(compiler,
            "#include \"colour.hlsli\"\nfloat4 main() : SV_Target { return kColour; }",
            ["-T", "ps_6_0", "-E", "main", "-spirv"], handler);

        result.GetStatus(out int status);
        Assert.Equal(Hresult.S_OK, status);
        Assert.Single(handler.Asked);
        Assert.Contains("colour.hlsli", handler.Asked[0], StringComparison.Ordinal);

        Guid blobIid = typeof(IDxcBlob).GUID;
        Assert.Equal(Hresult.S_OK, result.GetOutput(DXC_OUT_KIND.DXC_OUT_OBJECT, blobIid,
            out nint objPtr, out nint _));
        Assert.Equal(SpirvMagic,
            MemoryMarshal.Read<uint>(Blob.AsSpan(Dxc.Wrap<IDxcBlob>(objPtr))));
    }

    /// A handler that refuses turns into DXC's own file not found diagnostic, pointing at
    /// the #include line, rather than an exception crossing the boundary.
    [Fact]
    public void AHandlerThatRefusesBecomesADiagnostic()
    {
        (IDxcCompiler3 compiler, IDxcUtils utils) = m_fixture.Require();

        TestIncludeHandler handler = new TestIncludeHandler(utils, []);

        IDxcResult result = Compile(compiler,
            "#include \"missing.hlsli\"\nfloat4 main() : SV_Target { return 1; }",
            ["-T", "ps_6_0", "-E", "main", "-spirv"], handler);

        result.GetStatus(out int status);
        Assert.True(Hresult.Failed(status));
        Assert.Single(handler.Asked);

        Guid utf8Iid = typeof(IDxcBlobUtf8).GUID;
        Assert.Equal(Hresult.S_OK, result.GetOutput(DXC_OUT_KIND.DXC_OUT_ERRORS, utf8Iid,
            out nint errorsPtr, out nint _));
        string? text = Blob.AsString(Dxc.Wrap<IDxcBlobUtf8>(errorsPtr));
        Assert.NotNull(text);
        Assert.Contains("missing.hlsli", text, StringComparison.Ordinal);
        Assert.Contains("not found", text, StringComparison.Ordinal);
    }

    /// An #include with no handler at all is an error, not a crash: a null handler reaches
    /// DXC as a null pointer, which is what the parameter allows.
    [Fact]
    public void AnIncludeWithNoHandlerIsAnError()
    {
        (IDxcCompiler3 compiler, _) = m_fixture.Require();

        IDxcResult result = Compile(compiler,
            "#include \"anything.hlsli\"\nfloat4 main() : SV_Target { return 1; }",
            ["-T", "ps_6_0", "-E", "main", "-spirv"]);

        result.GetStatus(out int status);
        Assert.True(Hresult.Failed(status));
    }

    /// Utils makes a blob that holds its own copy of the bytes, and hands out the default
    /// include handler.
    ///
    /// CreateDefaultIncludeHandler is slot seven of thirteen, so it is the method that says
    /// whether the whole interface is laid out right: a declaration missing one of the six
    /// before it would call CreateReadOnlyStreamFromBlob instead and hand back something that
    /// is not an include handler at all.
    [Fact]
    public void UtilsCopiesABlobAndHandsOutTheDefaultIncludeHandler()
    {
        (_, IDxcUtils utils) = m_fixture.Require();

        byte[] source = Encoding.UTF8.GetBytes("// a comment and nothing else");
        IDxcBlobEncoding? blob;
        fixed (byte* bytes = source)
        {
            utils.CreateBlob((nint)bytes, (uint)source.Length, DXC_CP.DXC_CP_UTF8, out blob);
        }

        Assert.NotNull(blob);

        // ONE BYTE LONGER than what was handed in, and that byte is a null: a blob made with
        // a text code page is terminated, which measuring says and the header does not. It
        // matters to whoever treats GetBufferSize as the length of the text, since it is the
        // length of the buffer.
        Assert.Equal((nuint)(source.Length + 1), blob.GetBufferSize());
        Assert.Equal(0, Blob.AsSpan(blob)[^1]);

        // Its own COPY: the blob still reads right after the array it came from is scribbled
        // over, which is the property the include handler depends on.
        Array.Clear(source);
        Assert.Equal("// a comment and nothing else",
            Encoding.UTF8.GetString(Blob.AsSpan(blob)[..^1]));

        blob.GetEncoding(out int known, out uint codePage);
        Assert.NotEqual(0, known);
        Assert.Equal(DXC_CP.DXC_CP_UTF8, codePage);

        utils.CreateDefaultIncludeHandler(out IDxcIncludeHandler? handler);
        Assert.NotNull(handler);

        // It is a real handler: asked for a file that is not there, it refuses rather than
        // doing something else entirely, which is what a wrong slot would do.
        nint name = DxcWide.Allocate("this-file-does-not-exist.hlsli");
        try
        {
            int hr = handler.LoadSource(name, out IDxcBlob? loaded);
            Assert.True(Hresult.Failed(hr), $"hr was 0x{hr:X8}");
            Assert.Null(loaded);
        }
        finally
        {
            DxcWide.Free(name);
        }
    }

    /// Utils converts a blob's text to UTF-8 and to wide, which are the two accessors the
    /// blob interfaces add past IDxcBlob.
    [Fact]
    public void UtilsConvertsABlobToUtf8AndToWide()
    {
        (_, IDxcUtils utils) = m_fixture.Require();

        byte[] source = Encoding.UTF8.GetBytes("float4 main() : SV_Target { return 0; }");
        IDxcBlobEncoding? blob;
        fixed (byte* bytes = source)
        {
            utils.CreateBlob((nint)bytes, (uint)source.Length, DXC_CP.DXC_CP_UTF8, out blob);
        }

        utils.GetBlobAsUtf8(blob!, out IDxcBlobUtf8? utf8);
        Assert.NotNull(utf8);
        Assert.Equal("float4 main() : SV_Target { return 0; }", Blob.AsString(utf8));
        Assert.Equal((nuint)source.Length, utf8.GetStringLength());

        utils.GetBlobAsWide(blob!, out IDxcBlobWide? wide);
        Assert.NotNull(wide);
        Assert.Equal("float4 main() : SV_Target { return 0; }", Blob.AsString(wide));

        // The LENGTH is in characters, not bytes: the same text is the same number of either
        // here, and a length in bytes would be twice it.
        Assert.Equal((nuint)source.Length, wide.GetStringLength());
    }

    /// A sub-blob points into its parent rather than copying, and a blob over pinned memory
    /// does not copy either: the first four slots of utils, which nothing else here calls.
    [Fact]
    public void ASubBlobAndAPinnedBlobSeeTheirParentsBytes()
    {
        (_, IDxcUtils utils) = m_fixture.Require();

        byte[] source = Encoding.UTF8.GetBytes("0123456789");
        fixed (byte* bytes = source)
        {
            utils.CreateBlobFromPinned((nint)bytes, (uint)source.Length,
                DXC_CP.DXC_CP_ACP, out IDxcBlobEncoding? pinned);
            Assert.NotNull(pinned);
            Assert.Equal((nuint)10, pinned.GetBufferSize());

            // Pinned means the SAME memory, so a change shows through.
            source[0] = (byte)'X';
            Assert.Equal((byte)'X', Blob.AsSpan(pinned)[0]);

            utils.CreateBlobFromBlob(pinned, 2, 4, out IDxcBlob? sub);
            Assert.NotNull(sub);
            Assert.Equal((nuint)4, sub.GetBufferSize());
            Assert.Equal("2345", Encoding.UTF8.GetString(Blob.AsSpan(sub)));
        }
    }

    /// Disassembling a compiled DXIL container gives text back, which is the compiler's
    /// second slot and the one a wrong vtable would reach instead of Compile.
    [Fact]
    public void ACompiledShaderDisassemblesToText()
    {
        (IDxcCompiler3 compiler, _) = m_fixture.Require();

        IDxcResult compiled = Compile(compiler, PixelShader, ["-T", "ps_6_0", "-E", "main"]);
        compiled.GetStatus(out int status);
        Assert.Equal(Hresult.S_OK, status);
        compiled.GetResult(out IDxcBlob? obj);
        Assert.NotNull(obj);

        DxcBuffer buffer = default;
        buffer.Ptr = (nint)obj.GetBufferPointer();
        buffer.Size = obj.GetBufferSize();
        buffer.Encoding = DXC_CP.DXC_CP_ACP;

        Assert.Equal(Hresult.S_OK,
            compiler.Disassemble(&buffer, ResultIid, out nint resultPtr));
        IDxcResult result = Dxc.Wrap<IDxcResult>(resultPtr);
        result.GetStatus(out int disassemblyStatus);
        Assert.Equal(Hresult.S_OK, disassemblyStatus);

        Guid utf8Iid = typeof(IDxcBlobUtf8).GUID;
        Assert.Equal(Hresult.S_OK, result.GetOutput(DXC_OUT_KIND.DXC_OUT_DISASSEMBLY,
            utf8Iid, out nint textPtr, out nint _));
        string? text = Blob.AsString(Dxc.Wrap<IDxcBlobUtf8>(textPtr));
        Assert.NotNull(text);
        Assert.Contains("define", text, StringComparison.Ordinal);
    }

    /// The outputs a compile produced can be walked by index, and the count agrees with
    /// what asking for each one says.
    [Fact]
    public void TheOutputsCanBeWalkedByIndex()
    {
        (IDxcCompiler3 compiler, _) = m_fixture.Require();

        IDxcResult result = Compile(compiler, PixelShader,
            ["-T", "ps_6_0", "-E", "main", "-spirv"]);

        uint count = result.GetNumOutputs();
        Assert.True(count > 0);

        bool sawObject = false;
        for (uint i = 0; i < count; i++)
        {
            DXC_OUT_KIND kind = result.GetOutputByIndex(i);
            if (kind == DXC_OUT_KIND.DXC_OUT_OBJECT)
            {
                sawObject = true;
            }

            // Every kind the walk names is one the result says it has, except NONE, which is
            // how DXC fills a slot it produced nothing for.
            if (kind != DXC_OUT_KIND.DXC_OUT_NONE)
            {
                Assert.True(result.HasOutput(kind), $"{kind} was walked but is not there");
            }
        }

        Assert.True(sawObject);
    }

    /// A wide string round trips at the platform's width, and the width is the one DXC uses.
    ///
    /// Two bytes per character on Windows and four elsewhere: this is the assumption the whole
    /// binding rests on, so it is asserted rather than left in a comment.
    [Fact]
    public void AWideStringRoundTripsAtThePlatformWidth()
    {
        Assert.Equal(OperatingSystem.IsWindows() ? 2 : 4, DxcWide.CharSize);

        nint text = DxcWide.Allocate("vertex main");
        try
        {
            Assert.Equal("vertex main", DxcWide.Read(text));

            // The units really are that wide: the second character sits one unit along, and
            // the bytes between it and the first are the padding a narrower read would stop
            // at.
            Assert.Equal('e', (char)Marshal.ReadInt16(text, DxcWide.CharSize));
        }
        finally
        {
            DxcWide.Free(text);
        }

        Assert.Equal(0, DxcWide.Allocate(null));
        Assert.Null(DxcWide.Read(0));

        // Freeing nothing is allowed, so a caller's finally needs no test of its own.
        DxcWide.Free(0);
    }

    /// An argument array survives the call, and an empty one is allowed.
    [Fact]
    public void ArgumentsAreBuiltAndFreed()
    {
        using (DxcArguments args = new DxcArguments(["-T", "ps_6_0", "-E", "main"]))
        {
            Assert.Equal(4u, args.Count);
            Assert.NotEqual(0, args.Pointer);

            // Each pointer is a wide string, in order.
            nint* array = (nint*)args.Pointer;
            Assert.Equal("-T", DxcWide.Read(array[0]));
            Assert.Equal("ps_6_0", DxcWide.Read(array[1]));
            Assert.Equal("-E", DxcWide.Read(array[2]));
            Assert.Equal("main", DxcWide.Read(array[3]));
        }

        using DxcArguments empty = new DxcArguments([]);
        Assert.Equal(0u, empty.Count);
        Assert.NotEqual(0, empty.Pointer);
    }
}
