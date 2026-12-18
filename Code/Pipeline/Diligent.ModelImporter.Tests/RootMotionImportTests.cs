using System;
using Diligent.Animation.Pipeline;
using Diligent.Content;
using Diligent.Core;
using Diligent.Models;
using Diligent.Pipeline.Importer;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.ModelImporter.Tests;

/// The import side of root motion: the armature node (the skeleton's parent) animated in the file
/// keeps its channels as model tracks (bone minus one), the clip names its skeleton and the
/// armature's rest for the root motion cook, and root motion settings authored on a clip survive a
/// re-import while a clip new to it takes the import's option.
[Collection("ModelImporter")]
public sealed class RootMotionImportTests
{
    private static Quaternion Turn =>
        Quaternion.FromAxisAngle(new Float3(0, 1, 0), 0.5f);

    [Fact]
    public void AClipKeepsTheArmaturesChannelsItsSkeletonAndRestAndAReImportKeepsItsRootMotionLoopingAndEvents()
    {
        using ImportFixture fixture = new ImportFixture("scratch_model_root_motion");
        string dropped = fixture.WriteDroppedFile("walker.glb", "x");
        ModelFileImporter importer = new ModelFileImporter();

        LoadedModel prepared = new LoadedModel();
        Prepare(prepared.Model, false);
        Result<Instance> imported = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, null, prepared, null);
        Assert.True(imported.IsOk);
        Group group = imported.Value.OwningGroup;
        {
            AnimationClipAsset? walk = ReadClip(group, "Walk");
            Assert.NotNull(walk);
            int modelTracks = 0;
            foreach (int bone in walk.Source.TrackBone)
            {
                modelTracks += (bone < 0) ? 1 : 0;
            }

            Assert.True(modelTracks == 1, "the armature's translation");
            Assert.Equal(2, walk.Source.TrackBone.Count);
            Assert.NotEqual(Guid.Empty, walk.Skeleton);
            Instance? skeleton = group.GetInstance("skeleton");
            Assert.NotNull(skeleton);
            Assert.Equal(skeleton.Id, walk.Skeleton);
            Assert.True(Abs(Dot(walk.RestRotation, Turn)) > 1.0f - 1.0e-5f);
            Assert.False(walk.Source.RootMotionAny, "off unless asked");
            Assert.False(walk.Source.IsLooping, "a model file does not say: a clip plays once");
            Assert.Empty(walk.Source.EventTime);

            // Authored on the clip, kept by a re-import: its root motion, its looping and its
            // events (the file has neither), an event held inside the clip.
            walk.Source.RootHorizontal = true;
            walk.Source.RootBone = "Hips";
            walk.Source.IsLooping = true;
            walk.Source.EventTime.Add(0.0f);
            walk.Source.EventName.Add("step");
            walk.Source.EventTime.Add(walk.Source.Duration + 5.0f);
            walk.Source.EventName.Add("past");
            Assert.True(group.GetInstance("Walk")!.WriteObject(walk).IsOk);
        }

        ModelImportOptions options = new ModelImportOptions
        {
            RootMotion = true,
        };
        LoadedModel again = new LoadedModel();
        Prepare(again.Model, true);
        Result<Instance> reimported = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, options, again, null);
        Assert.True(reimported.IsOk);
        {
            AnimationClipAsset? kept = ReadClip(group, "Walk");
            Assert.NotNull(kept);
            Assert.True(kept.Source.RootHorizontal);
            Assert.False(kept.Source.RootYaw, "the clip's, not the option's");
            Assert.Equal("Hips", kept.Source.RootBone);
            Assert.True(kept.Source.IsLooping);
            Assert.Equal(2, kept.Source.EventTime.Count);
            Assert.Equal(2, kept.Source.EventName.Count);
            Assert.Equal("step", kept.Source.EventName[0]);
            Assert.Equal(0.0f, kept.Source.EventTime[0]);
            Assert.Equal("past", kept.Source.EventName[1]);
            Assert.True(kept.Source.EventTime[1] == kept.Source.Duration,
                "held inside the clip");
        }

        {
            // A clip new to the import takes the option.
            AnimationClipAsset? run = ReadClip(group, "Run");
            Assert.NotNull(run);
            Assert.True(run.Source.RootHorizontal);
            Assert.True(run.Source.RootYaw);
            Assert.False(run.Source.IsLooping, "not authored: as imported");
        }

        // Its own settings in the review (the import window's clip details): they start as the clip
        // has them, and what is set there is what the clip gets; a clip not set keeps its own.
        ModelImportOptions reviewed = new ModelImportOptions();
        ImportPlanEntry walkEntry =
            new ImportPlanEntry(ImportResourceKind.AnimationClip, "Walk", "Walk");
        reviewed.Selection.Add(walkEntry);
        walkEntry.SetSettings(importer.PartSettings(dropped, reviewed, walkEntry,
            fixture.RootGroup));
        ClipImportSettings? own = walkEntry.Settings as ClipImportSettings;
        Assert.NotNull(own);
        Assert.True(own.Travel, "as the clip has it");
        Assert.False(own.Turn);
        Assert.False(own.Vertical);
        Assert.True(own.Loop, "as the clip has it");
        own.Travel = false;
        own.Vertical = true;
        own.Loop = false;
        LoadedModel third = new LoadedModel();
        Prepare(third.Model, true);
        Assert.True(importer.Import(dropped, fixture.Context, fixture.RootGroup, reviewed, third,
            null).IsOk);
        {
            AnimationClipAsset? walkSet = ReadClip(group, "Walk");
            Assert.NotNull(walkSet);
            Assert.False(walkSet.Source.RootHorizontal);
            Assert.True(walkSet.Source.RootVertical);
            Assert.False(walkSet.Source.RootYaw);
            Assert.False(walkSet.Source.IsLooping, "set in the review");
            Assert.True(walkSet.Source.RootBone == "Hips",
                "what the review does not set stays");
        }

        {
            AnimationClipAsset? runAfter = ReadClip(group, "Run");
            Assert.NotNull(runAfter);
            Assert.True(runAfter.Source.RootHorizontal, "not set in the review: its own");
            Assert.True(runAfter.Source.RootYaw);
            Assert.False(runAfter.Source.IsLooping, "not set in the review: its own");
        }

        // A part of another kind has no settings of its own; root motion among the file's settings
        // is only their default.
        ImportPlanEntry body = new ImportPlanEntry(ImportResourceKind.Mesh, "Body", "");
        Assert.Null(importer.PartSettings(dropped, reviewed, body, null));
        Assert.True(importer.SettingIsPerPart("RootMotion"));
        Assert.False(importer.SettingIsPerPart("Scale"));
    }

    private static void Prepare(Models.Model model, bool withRun)
    {
        ModelBone armature = new ModelBone
        {
            Name = "Armature",
            Rotation = Turn,
        };
        _ = model.AddBone(armature);
        ModelBone hips = new ModelBone
        {
            Name = "Hips",
            ParentIndex = 0,
        };
        _ = model.AddBone(hips);
        ModelSkin skin = new ModelSkin
        {
            Name = "skeleton",
        };
        skin.AddJoint(1, Float4x4.Identity());
        _ = model.AddSkin(skin);
        ReadOnlySpan<string> names = ["Walk", "Run"];
        foreach (string name in names)
        {
            if (string.Equals(name, "Run", StringComparison.Ordinal) && !withRun)
            {
                continue;
            }

            ModelAnimation animation = new ModelAnimation
            {
                Name = name,
            };
            AnimationChannel onHips = new AnimationChannel
            {
                TargetBone = 1,
                Path = AnimationPath.Translation,
            };
            onHips.AddKeyframe(0.0f, new Float4(0, 1, 0, 0));
            onHips.AddKeyframe(1.0f, new Float4(0, 1, 0.1f, 0));
            animation.AddChannel(onHips);
            AnimationChannel onArmature = new AnimationChannel
            {
                TargetBone = 0,
                Path = AnimationPath.Translation,
            };
            onArmature.AddKeyframe(0.0f, new Float4(0, 0, 0, 0));
            onArmature.AddKeyframe(1.0f, new Float4(0, 0, 2, 0));
            animation.AddChannel(onArmature);
            animation.CalculateDuration();
            _ = model.AddAnimation(animation);
        }
    }

    private static AnimationClipAsset? ReadClip(Group group, string name)
    {
        Instance? instance = group.GetInstance(name);
        Assert.True(instance != null, $"no clip '{name}'");
        return instance.ReadObject() as AnimationClipAsset;
    }
}
