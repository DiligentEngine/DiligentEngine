using Diligent.Models;
using Xunit;

namespace Diligent.ModelImporter.Tests;

/// What an import calls the things it creates.
///
/// The names become FILE NAMES on disk, and they are also the keys the review dialog's decisions are
/// matched on, so both halves are pinned here.
[Collection("ModelImporter")]
public sealed class ImportedNameTests
{
    /// The FILE STEM comes first: an authored image name can disagree with the file it came from,
    /// and the file is what a person sees on disk and searches for.
    [Fact]
    public void ATextureIsNamedAfterItsFileThenItsAuthoredName()
    {
        ModelTexture named = new ModelTexture
        {
            Name = "BaseColor",
        };
        CheckTexture(named, 0, "BaseColor");

        ModelTexture fromUri = new ModelTexture
        {
            Uri = "textures/Default_albedo.jpg",
        };
        CheckTexture(fromUri, 3, "Default_albedo");

        // An embedded image with no identity at all falls back to its index.
        CheckTexture(new ModelTexture(), 7, "tex.7");
    }

    [Fact]
    public void ASubAssetKeepsItsAuthoredNameSanitised()
    {
        CheckAsset("Material_MR", "mat", 0, "Material_MR");
        CheckAsset("mesh_helmet_LP", "mesh", 3, "mesh_helmet_LP");

        // Path hostile characters heal, because the name becomes an envelope file name.
        CheckAsset("body/armor:v2", "mesh", 0, "body_armor_v2");
        CheckAsset("", "anim", 4, "anim.4");
    }

    /// A skin with no name of its own is simply "skeleton", which is also what the plan lists, so a
    /// decision about it reaches the instance the import claims.
    [Fact]
    public void ASkeletonIsNamedAfterItsSkin()
    {
        ModelSkin unnamed = new ModelSkin();
        Assert.Equal("skeleton", ImportedNames.ForSkeleton(unnamed));

        ModelSkin named = new ModelSkin
        {
            Name = "Armature",
        };
        Assert.Equal("Armature", ImportedNames.ForSkeleton(named));
    }

    private static void CheckTexture(ModelTexture texture, int index, string expected)
    {
        string name = ImportedNames.ForTexture(texture, index);
        Assert.True(name == expected, $"texture name was '{name}'");
    }

    private static void CheckAsset(string authored, string fallback, int index, string expected)
    {
        string name = ImportedNames.ForAsset(authored, fallback, index);
        Assert.True(name == expected, $"asset name was '{name}'");
    }
}
