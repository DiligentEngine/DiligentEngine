using System.Reflection;
using Diligent.Core;
using Diligent.Models;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.ModelImporter.Tests;

/// A model's Scale and Up axis at import: each root node and the keys that move it are scaled and
/// turned before the import fans out, and the scale's note says how tall the model comes in.
[Collection("ModelImporter")]
public sealed class ModelImportFrameTests
{
    [Fact]
    public void ScaleAndUpAxisMoveEachRootNodeAndTheKeysThatMoveItAChildKeepsItsOwn()
    {
        Models.Model model = new Models.Model();
        ModelBone root = new ModelBone
        {
            Name = "Root",

            // One unit along the file's Z, its up.
            Translation = new Float3(0.0f, 0.0f, 1.0f),
        };
        _ = model.AddBone(root);
        ModelBone child = new ModelBone
        {
            Name = "Child",
            ParentIndex = root.Index,
            Translation = new Float3(0.0f, 0.0f, 1.0f),
        };
        _ = model.AddBone(child);
        ModelAnimation clip = new ModelAnimation();
        AnimationChannel moves = new AnimationChannel
        {
            TargetBone = root.Index,
            Path = AnimationPath.Translation,
        };
        moves.AddKeyframe(0.0f, new Float4(0.0f, 0.0f, 2.0f, 0.0f));
        clip.AddChannel(moves);
        AnimationChannel childMoves = new AnimationChannel
        {
            TargetBone = child.Index,
            Path = AnimationPath.Translation,
        };
        childMoves.AddKeyframe(0.0f, new Float4(0.0f, 0.0f, 2.0f, 0.0f));
        clip.AddChannel(childMoves);
        _ = model.AddAnimation(clip);

        ModelImportFrame.Apply(model, 2.0f, ModelUpAxis.Z);

        // Z up is turned to Y up, and every root length doubled.
        Assert.True(Near(root.Translation.X, 0.0f));
        Assert.True(Near(root.Translation.Y, 2.0f));
        Assert.True(Near(root.Translation.Z, 0.0f));
        Assert.True(Near(root.Scale.X, 2.0f));
        Assert.True(Near(moves.Keyframes[0].Value.Y, 4.0f));

        // A child sits in its parent's space, so it keeps its own transform and keys.
        Assert.True(Near(child.Translation.Z, 1.0f));
        Assert.True(Near(childMoves.Keyframes[0].Value.Z, 2.0f));

        // 1 and Y change nothing; a scale of zero is taken as 1.
        ModelImportFrame.Apply(model, 0.0f, ModelUpAxis.Y);
        Assert.True(Near(root.Translation.Y, 2.0f));
        Assert.True(Near(root.Scale.X, 2.0f));
    }

    [Fact]
    public void TheScalesNoteSaysHowTallTheModelComesIn()
    {
        ModelFileImporter importer = new ModelFileImporter();
        LoadedModel prepared = new LoadedModel();

        // 79 units tall, 4 deep.
        prepared.Model.Bounds = new AABB(new Float3(0.0f, 0.0f, 0.0f),
            new Float3(1.0f, 79.0f, 4.0f));
        ModelImportOptions options = new ModelImportOptions
        {
            Scale = 0.01f,
        };
        Assert.True(options.FindSetting("Scale", out FieldInfo? scale));
        Assert.True(options.FindSetting("Textures", out FieldInfo? textures));
        Assert.NotNull(scale);
        Assert.NotNull(textures);
        importer.DescribeSetting("fox.gltf", options, prepared, scale, out string effect,
            out string reason);
        Assert.Equal("Makes it 0.790 m tall", effect);
        Assert.Equal(string.Empty, reason);

        // Z up: the height is the file's Z.
        options.UpAxis = ModelUpAxis.Z;
        options.Scale = 1.0f;
        importer.DescribeSetting("fox.gltf", options, prepared, scale, out effect, out reason);
        Assert.Equal("Makes it 4.00 m tall", effect);

        importer.DescribeSetting("fox.gltf", options, prepared, textures, out effect, out reason);
        Assert.Equal(string.Empty, effect);
        importer.DescribeSetting("fox.gltf", options, null, scale, out effect, out reason);
        Assert.True(effect.Length == 0, "nothing read, nothing to say");
    }

    private static bool Near(float a, float b) => Abs(a - b) < 1e-4f;
}
