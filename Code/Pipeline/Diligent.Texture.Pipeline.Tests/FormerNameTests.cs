namespace Diligent.Texture.Pipeline.Tests;

using Diligent.Core.Serialization;
using Xunit;

/// The stored types moved here from a namespace of another name; what was saved under the former
/// names still reads.
public class FormerNameTests
{
    [Fact]
    public void WhatWasSavedUnderTheFormerNamesReadsAsTheseTypes()
    {
        TexturePipeline.RegisterAll();

        Moved(
            "Diligent.Textures.Pipeline.TextureAsset",
            "Diligent.Texture.Pipeline.TextureAsset");
        Moved(
            "Diligent.Textures.Pipeline.RenderTextureAsset",
            "Diligent.Texture.Pipeline.RenderTextureAsset");
    }

    /// A header naming `former` is read as `current`, and a payload stored under its id is taken.
    private static void Moved(string former, string current)
    {
        Assert.True(SerializableRenames.TryCurrentName(former, out string? now));
        Assert.Equal(current, now);
        Assert.True(SerializableRenames.IsFormerId(TypeId.Of(former), TypeId.Of(current)));
    }
}
