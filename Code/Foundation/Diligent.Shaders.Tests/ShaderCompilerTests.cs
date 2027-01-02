namespace Diligent.Shaders.Tests;

using global::System;
using global::System.Runtime.InteropServices;
using global::System.Text;
using Xunit;

/// DXC driving a real compile.
///
/// Every CompileOptions here is `new`, never `default`: a C# struct runs its field
/// initialisers only for `new`, so a defaulted one would have a null shader model and no
/// compile would run at all. The Beef's `.()` is `new CompileOptions()`.
public class ShaderCompilerTests
{
    private const string VertexHlsl = """
        float4 main(uint id : SV_VertexID) : SV_Position {
            return float4(0.0, 0.0, 0.0, 1.0);
        }
        """;

    private const uint SpirvMagic = 0x07230203;

    private static ShaderCompiler? MakeCompiler()
    {
        ShaderCompiler compiler = new ShaderCompiler();
        if (!compiler.Initialize().IsOk)
        {
            compiler.Dispose();
            return null;
        }

        return compiler;
    }

    private static byte[] AsBytes(string text) => Encoding.UTF8.GetBytes(text);

    /// The "OpDecorate id Location n" instructions in a SPIR-V blob, one per stage interface
    /// variable, inputs and outputs alike, that survived the compile.
    private static int CountLocationDecorations(ReadOnlySpan<byte> bytes)
    {
        const uint OpDecorate = 71;
        const uint DecorationLocation = 30;

        ReadOnlySpan<uint> words = MemoryMarshal.Cast<byte, uint>(bytes);
        int count = 0;
        int total = words.Length;

        // Past the five word header.
        int w = 5;
        while (w < total)
        {
            uint wordCount = words[w] >> 16;
            uint opcode = words[w] & 0xFFFF;
            if (wordCount == 0)
            {
                break;
            }

            if ((opcode == OpDecorate) && (wordCount >= 4) && ((w + 2) < total)
                && (words[w + 2] == DecorationLocation))
            {
                count++;
            }

            w += (int)wordCount;
        }

        return count;
    }

    /// PreserveInterface keeps a declared but unread fragment input in the interface.
    ///
    /// Optimisation otherwise strips it, and a stage whose input list is SHORTER than the
    /// vertex stage's output list is a Vulkan interface error rather than a subset: the
    /// interface is matched by location, so the pairing has to be exact.
    [Fact]
    public void PreserveInterfaceKeepsAnUnreadFragmentInput()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            const string Ps = """
                struct In { float4 pos : SV_Position; float3 a : TEXCOORD0; float2 b : TEXCOORD1; };
                float4 main(In i) : SV_Target0 { return float4(i.b, 0, 1); }
                """;

            int[] locations = new int[2];
            for (int pass = 0; pass < 2; pass++)
            {
                CompileOptions options = new CompileOptions();
                options.PreserveInterface = pass == 1;

                CompileResult result = compiler.Compile(AsBytes(Ps), ShaderStage.Fragment,
                    "main", ShaderTarget.SPIRV, options);
                Assert.True(result.Success, "the fragment shader compiled");
                locations[pass] = CountLocationDecorations(result.Bytecode!);
            }

            Assert.Equal(2, locations[0]);
            Assert.Equal(3, locations[1]);
        }
    }

    /// HLSL in, SPIR-V out, checked by its magic word rather than merely by a non-empty
    /// buffer: a blob whose first word is not the magic is not something a driver accepts.
    [Fact]
    public void HlslCompilesToSpirv()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            CompileResult result = compiler.Compile(AsBytes(VertexHlsl), ShaderStage.Vertex,
                "main", ShaderTarget.SPIRV, new CompileOptions());

            Assert.True(result.Success, "the vertex shader compiled");
            Assert.NotNull(result.Bytecode);
            Assert.True(result.Bytecode.Length >= 4);
            Assert.Equal(SpirvMagic, MemoryMarshal.Read<uint>(result.Bytecode));
        }
    }

    /// Nonsense HLSL is REPORTED, not crashed on, and the messages say something.
    [Fact]
    public void ACompileErrorIsReported()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            CompileResult result = compiler.Compile(AsBytes("this is not valid hlsl @#$"),
                ShaderStage.Vertex, "main", ShaderTarget.SPIRV, new CompileOptions());

            Assert.False(result.Success, "the bad source did not compile");
            Assert.Null(result.Bytecode);

            // The point of the result carrying messages: a shader typo must arrive as a
            // diagnostic rather than an unexplained refusal.
            Assert.False(string.IsNullOrEmpty(result.Messages),
                "the failure explains itself");
        }
    }

    /// A compile error names the file its author knows, with the line, so an editor or a cook
    /// log can point at it; without a name DXC reports a placeholder.
    [Fact]
    public void ACompileErrorNamesTheSourcesFileAndLine()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            const string Broken = """
                float4 main() : SV_Target0 {
                    return float4(1, 0, 0, 1) * Sped;
                }
                """;
            CompileOptions options = new CompileOptions();
            options.SourceName = "Toon.hlsl";
            CompileResult result = compiler.Compile(AsBytes(Broken), ShaderStage.Fragment,
                "main", ShaderTarget.SPIRV, options);
            Assert.False(result.Success);
            Assert.Contains("Toon.hlsl:2:", result.Messages!, StringComparison.Ordinal);
            Assert.Contains("Sped", result.Messages!, StringComparison.Ordinal);
        }
    }

    /// A compile that succeeds still runs when asked for DXIL rather than SPIR-V, and the two
    /// blobs differ: the target is not being ignored.
    [Fact]
    public void TheTargetSelectsTheBytecode()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            CompileResult spirv = compiler.Compile(AsBytes(VertexHlsl), ShaderStage.Vertex,
                "main", ShaderTarget.SPIRV, new CompileOptions());
            Assert.True(spirv.Success);

            CompileResult dxil = compiler.Compile(AsBytes(VertexHlsl), ShaderStage.Vertex,
                "main", ShaderTarget.DXIL, new CompileOptions());

            // DXIL signing needs dxil.dll, which is Windows only, so a failure here is a
            // platform fact rather than a defect. What must hold either way is that the two
            // paths did not produce the SAME blob.
            if (!dxil.Success)
            {
                Assert.Skip("no DXIL signing on this platform");
            }

            Assert.NotEqual(SpirvMagic, MemoryMarshal.Read<uint>(dxil.Bytecode!));
        }
    }

    /// A define reaches the preprocessor: the shader fails to compile without it and succeeds
    /// with it, which nothing but a real define could produce.
    [Fact]
    public void DefinesReachThePreprocessor()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            const string Source = """
                #ifndef WANTED
                #error WANTED was not defined
                #endif
                float4 main() : SV_Position { return float4(0, 0, 0, 1); }
                """;

            CompileResult without = compiler.Compile(AsBytes(Source), ShaderStage.Vertex,
                "main", ShaderTarget.SPIRV, new CompileOptions());
            Assert.False(without.Success, "the guard fires when the define is absent");

            CompileOptions options = new CompileOptions();
            options.Defines = [new ShaderDefine("WANTED", "1")];
            CompileResult with = compiler.Compile(AsBytes(Source), ShaderStage.Vertex, "main",
                ShaderTarget.SPIRV, options);
            Assert.True(with.Success, "and not when it is present");
        }
    }

    /// The compiler refuses to work rather than crashing when it was never initialized, which
    /// is the shape a caller hits after a failed Initialize.
    [Fact]
    public void AnUninitializedCompilerRefuses()
    {
        using ShaderCompiler compiler = new ShaderCompiler();
        CompileResult result = compiler.Compile(AsBytes(VertexHlsl), ShaderStage.Vertex,
            "main", ShaderTarget.SPIRV, new CompileOptions());

        Assert.False(result.Success);
        Assert.False(string.IsNullOrEmpty(result.Messages), "and says why");
    }

    /// Initialize twice is a no-op rather than a second set of leaked interfaces.
    [Fact]
    public void InitializeIsIdempotent()
    {
        ShaderCompiler? compiler = MakeCompiler();
        if (compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        using (compiler)
        {
            Assert.True(compiler.Initialize().IsOk, "a second Initialize succeeds");
            Assert.True(compiler.IsInitialized);

            CompileResult result = compiler.Compile(AsBytes(VertexHlsl), ShaderStage.Vertex,
                "main", ShaderTarget.SPIRV, new CompileOptions());
            Assert.True(result.Success, "and the compiler still works");
        }
    }
}
