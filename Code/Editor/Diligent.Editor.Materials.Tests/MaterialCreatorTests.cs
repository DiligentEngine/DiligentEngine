using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Materials.Pipeline;
using Diligent.Pipeline.Core;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Materials.Tests;

/// The material creators (Materials.Pipeline) over a real project, run as File > New runs them.
public class MaterialCreatorTests
{
    [Fact]
    public void PbrAndUnlitPresetsLandInMaterialsWithTheRightShader()
    {
        MaterialsPipeline.RegisterAll();

        string dir = CorePath.Join(System.IO.Directory.GetCurrentDirectory(),
            "scratch_editor_mat_creator_test");
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        try
        {
            Assert.True(EditorProject.Create(dir, "P").IsOk);
            EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            try
            {
                AssetCreatorRegistry creators = new AssetCreatorRegistry();
                MaterialCreators.Register(creators);

                AssetCreator? pbrCreator = creators.FindByLabel("PBR Material");
                AssetCreator? unlitCreator = creators.FindByLabel("Unlit Material");
                Assert.NotNull(pbrCreator);
                Assert.NotNull(unlitCreator);

                Group root = project.SourceDb.RootGroup;

                // No database: nothing.
                Assert.Null(pbrCreator.Create(null, null, string.Empty));

                // PBR: the lit property set on the "forward" shader; lands in Materials/ (unique
                // names).
                Instance? pbr = pbrCreator.Create(null, root, string.Empty);
                Assert.NotNull(pbr);
                Assert.Equal("Materials/Material", pbr.GetPath());
                Assert.True(AssetTypeNames.Matches(pbr.TypeName, "MaterialAsset"));

                MaterialAsset? asset = pbr.ReadObject() as MaterialAsset;
                Assert.NotNull(asset);
                Assert.Equal("forward", asset.Source.ShaderName);
                Assert.Equal("Material", asset.Source.Name);
                Assert.True(HasProperty(asset, "Metallic"));
                Assert.True(HasProperty(asset, "BaseColor"));
                Assert.True(HasProperty(asset, "AlbedoMap"));

                // The packed defaults are readable by name: Roughness is the preset's 0.5.
                Assert.Equal(0.5f, MaterialSourceEdit.ReadFloat(asset.Source, "Roughness"));

                // Unlit: BaseColor + AlbedoMap only, on the "unlit" shader.
                Instance? unlit = unlitCreator.Create(null, root, string.Empty);
                Assert.NotNull(unlit);
                Assert.Equal("Materials/Material.2", unlit.GetPath());

                MaterialAsset? unlitAsset = unlit.ReadObject() as MaterialAsset;
                Assert.NotNull(unlitAsset);
                Assert.Equal("unlit", unlitAsset.Source.ShaderName);
                Assert.False(HasProperty(unlitAsset, "Metallic"));
                Assert.True(HasProperty(unlitAsset, "BaseColor"));
                Assert.True(HasProperty(unlitAsset, "AlbedoMap"));

                // A browser group wins over the default folder.
                Group? props = project.SourceDb.RootGroup.CreateGroup("Props");
                Instance? inProps = pbrCreator.Create(props, root, string.Empty);
                Assert.NotNull(inProps);
                Assert.Equal("Props/Material", inProps.GetPath());
            }
            finally
            {
                project.Dispose();
            }
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    private static bool HasProperty(MaterialAsset asset, string name)
    {
        foreach (string n in asset.Source.PropertyNames)
        {
            if (n == name)
            {
                return true;
            }
        }

        return false;
    }
}
