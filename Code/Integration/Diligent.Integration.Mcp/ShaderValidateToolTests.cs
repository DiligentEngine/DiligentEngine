using Diligent.Editor.Mcp;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Shaders;
using Diligent.Shaders.Pipeline;
using Diligent.VFS;
using Xunit;
using static Diligent.Integration.Mcp.McpCalls;

namespace Diligent.Integration.Mcp;

/// shader_validate: the New Shader starter checks clean against the engine's shader library, with
/// its properties and both stages' variants reported; a broken shader comes back with the file,
/// line and column of its error.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "The tools read settings, options and scene components by reflection; a suite is never trimmed.")]
public class ShaderValidateToolTests
{
    [Fact]
    public void TheStarterChecksCleanAndABrokenShaderReportsItsLine()
    {
        using (ShaderCompiler compiler = new ShaderCompiler())
        {
            if (compiler.Initialize().IsError)
            {
                Assert.Skip("no DXC runtime");
                return;
            }
        }

        string dataRoot = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, dataRoot);
        McpServer server = new McpServer();
        ShaderValidateTool.Register(server, DataRoot.DataPath(dataRoot, "Engine/Shaders"));

        JsonValue good = CallOk(server, "shader_validate",
            With(With(Obj(), "source", ShaderCreators.Starter), "name", "Lava.hlsl"));
        Assert.True(good.Get("valid")!.AsBool(), good.Get("errors")!.ToString());
        Assert.Equal(0, good.Get("errors")!.Count);
        JsonValue properties = good.Get("properties")!;
        Assert.Equal(6, properties.Count);
        Assert.Equal("BaseColor", properties.At(0)!.Get("name")!.AsString());
        Assert.Equal("Color", properties.At(0)!.Get("type")!.AsString());
        Assert.Equal(2, properties.At(1)!.Get("range")!.Count);
        Assert.Null(properties.At(0)!.Get("range"));

        // SKINNED INSTANCED WIND, and ALPHA_TEST GBUFFER DITHER.
        Assert.Equal(4, good.Get("vertexVariants")!.Count);
        Assert.Equal(4, good.Get("fragmentVariants")!.Count);
        Assert.Equal("ALPHA_TEST", good.Get("fragmentVariants")!.At(0)!.AsString());
        Assert.Equal("lowLevel", good.Get("kind")!.AsString());

        // A surface shader: its kind and its Vertex().
        JsonValue lava = CallOk(server, "shader_validate",
            With(Obj(), "source", ShaderCreators.LitSurfaceStarter));
        Assert.True(lava.Get("valid")!.AsBool(), lava.Get("errors")!.ToString());
        Assert.Equal("lit", lava.Get("kind")!.AsString());
        Assert.False(lava.Get("hasVertex")!.AsBool());
        Assert.Equal(5, lava.Get("properties")!.Count);

        JsonValue bad = CallOk(server, "shader_validate",
            With(With(Obj(), "source",
                "properties\n{\n    float Glow = 1;\n}\n"
                + "float4 VSMain(uint id : SV_VertexID) : SV_Position { return 0; }\n"
                + "float4 PSMain() : SV_Target0 { return Glw; }\n"), "name", "Bad.hlsl"));
        Assert.False(bad.Get("valid")!.AsBool());
        Assert.True(bad.Get("errors")!.Count >= 1);
        JsonValue error = bad.Get("errors")!.At(0)!;
        Assert.Equal("Bad.hlsl", error.Get("file")!.AsString());
        Assert.Equal(6.0, error.Get("line")!.AsNumber());
        Assert.True(error.Get("column")!.AsNumber() > 0.0);
    }
}
