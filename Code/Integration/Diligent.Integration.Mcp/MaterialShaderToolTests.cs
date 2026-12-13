using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Pipeline.Registration;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Integration.Mcp.McpCalls;

namespace Diligent.Integration.Mcp;

/// material_set_shader does what the material page's Shader row does: a material put on a cooked
/// custom shader is saved in the shader's layout (so its cook has nothing to drop), and put back
/// on the built-in PBR it has PBR's layout again. Its effect groups follow the shader's vertex
/// variants, read from the engine's shader library: a shader that declares WIND gives the
/// material its Wind group, one that does not takes it away.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "The tools read settings, options and scene components by reflection; a suite is never trimmed.")]
public class MaterialShaderToolTests
{
    [Fact]
    public void AMaterialIsLaidOutByItsShaderAndSaved()
    {
        string dir = Scratch("mcp_material_shader_project");
        try
        {
            PipelineRegistration.RegisterPipelineTypes();
            BuilderRegistry builders = new BuilderRegistry();
            ImporterRegistry importers = new ImporterRegistry();
            PipelineRegistration.RegisterAllBuilders(builders, DataRoot.FindDataRoot());
            PipelineRegistration.RegisterAllImporters(importers);
            AssetCreatorRegistry creators = new AssetCreatorRegistry();
            PipelineRegistration.RegisterAllCreators(creators);

            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            EditorLogBuffer logBuffer = new EditorLogBuffer();
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            InlineProjectOperations operations = new InlineProjectOperations(session, builders,
                string.Empty, string.Empty);

            // The engine's shader library: where the effects' tables (wind.hlsli's Wind) are read
            // from.
            EngineToolPaths paths = new EngineToolPaths
            {
                ShaderLibrary = DataRoot.DataPath(DataRoot.FindDataRoot(), "Engine/Shaders"),
            };

            EngineTools.Register(server, session, builders, importers, creators, logBuffer,
                paths, operations);
            ProjectOpenTools.Register(server, session, owner);
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Shaded"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            // A lit surface shader (the lava starter: CrackColor, Speed, Glow, Cracks,
            // MainSampler), cooked.
            JsonValue lava = CallOk(server, "asset_create",
                With(With(Obj(), "creator", "Lit Surface Shader"), "name", "Lava"));

            // A low-level shader whose vertex stage does not declare WIND (the starter's, WIND
            // struck).
            JsonValue still = CallOk(server, "asset_create",
                With(With(Obj(), "creator", "Low-Level Shader"), "name", "Still"));
            {
                // In its group's folder.
                string path = session.Project!.SourceFile("Shaders/Still.hlsl");
                string text = System.IO.File.ReadAllText(path);
                const string Declared = "// variants(vertex): SKINNED INSTANCED WIND";
                Assert.Contains(Declared, text);
                text = text.Replace(Declared, "// variants(vertex): SKINNED INSTANCED");
                Assert.True(WriteFile(path, System.Text.Encoding.UTF8.GetBytes(text)).IsOk);
            }

            JsonValue cooked = CallOk(server, "asset_cook", Obj());
            if (cooked.Get("failed")!.AsInt() != 0)
            {
                Assert.Skip("the shader did not cook here (no DXC?)");
                return;
            }

            JsonValue material = CallOk(server, "asset_create",
                With(With(Obj(), "creator", "PBR Material"), "name", "Rock"));
            string materialId = material.Get("guid")!.AsString();

            // A guid that is not a shader asset is refused.
            string refused = CallErr(server, "material_set_shader",
                With(With(Obj(), "material", materialId), "shader", materialId));
            Assert.Contains("no shader asset", refused);

            JsonValue onLava = CallOk(server, "material_set_shader",
                With(With(Obj(), "material", materialId), "shader",
                    lava.Get("guid")!.AsString()));
            Assert.Equal(5, onLava.Get("properties")!.Count);
            Assert.Equal("Lava", onLava.Get("shaderName")!.AsString());

            // A surface shader declares WIND: the material gains the Wind group (a new material
            // had none).
            Assert.Equal(1, onLava.Get("effects")!.Count);
            Assert.Equal("Wind", onLava.Get("effects")!.At(0)!.Get("name")!.AsString());

            // Saved: the material's own asset holds the shader's layout, none of PBR's.
            JsonValue read = CallOk(server, "asset_data_read",
                With(Obj(), "guid", materialId));
            string xml = read.Get("xml")!.AsString();
            Assert.Contains("<string>CrackColor</string>", xml);
            Assert.DoesNotContain("<string>BaseColor</string>", xml);

            // Back on the built-in PBR: PBR's thirteen properties again (its wind is the Wind
            // effect's group, not three of them).
            JsonValue onPbr = CallOk(server, "material_set_shader",
                With(With(Obj(), "material", materialId), "shader", "pbr"));
            Assert.Equal(13, onPbr.Get("properties")!.Count);
            Assert.Equal("forward", onPbr.Get("shaderName")!.AsString());

            // Its Wind group: the effect's three parameters, its gate at nought (still).
            Assert.Equal(1, onPbr.Get("effects")!.Count);
            JsonValue wind = onPbr.Get("effects")!.At(0)!;
            Assert.Equal("Wind", wind.Get("name")!.AsString());
            Assert.Equal("WIND", wind.Get("flag")!.AsString());
            Assert.Equal(3, wind.Get("properties")!.Count);
            Assert.Equal("Strength", wind.Get("properties")!.At(0)!.Get("name")!.AsString());
            Assert.Equal(0.0, wind.Get("properties")!.At(0)!.Get("value")!.AsNumber(-1.0));
            Assert.Equal("Speed", wind.Get("properties")!.At(1)!.Get("name")!.AsString());

            // On a shader whose vertex stage does not declare WIND: no group.
            JsonValue onStill = CallOk(server, "material_set_shader",
                With(With(Obj(), "material", materialId), "shader",
                    still.Get("guid")!.AsString()));
            Assert.Equal("Still", onStill.Get("shaderName")!.AsString());
            Assert.Equal(0, onStill.Get("effects")!.Count);
            JsonValue readStill = CallOk(server, "asset_data_read",
                With(Obj(), "guid", materialId));
            Assert.DoesNotContain("<string>Wind</string>", readStill.Get("xml")!.AsString());

            // On the built-in Phong: its eleven (six values, four maps, the sampler).
            JsonValue onPhong = CallOk(server, "material_set_shader",
                With(With(Obj(), "material", materialId), "shader", "phong"));
            Assert.Equal(11, onPhong.Get("properties")!.Count);
            Assert.Equal("phong", onPhong.Get("shaderName")!.AsString());

            // Phong declares WIND as PBR does: the group again, at the effect's defaults.
            Assert.Equal(1, onPhong.Get("effects")!.Count);
            Assert.Equal("Wind", onPhong.Get("effects")!.At(0)!.Get("name")!.AsString());

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }
}
