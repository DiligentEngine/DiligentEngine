using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Animation;
using Diligent.Animation.Pipeline;
using Diligent.Animation.Resource;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Render;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.Animation.Tests;

/// The skeleton page over its markup (Data/Editor/SkeletonPage.xml) and a scratch project, without
/// a host (no preview): the bones a tree under their parents, read from the asset; the chosen
/// bone's facts and the skeleton's, read only; a search keeping a bone found and the bones above it;
/// a rotation said in degrees about an axis. And the bones the previews draw.
public class SkeletonPageTests
{
    [Fact]
    public void TheBonesATreeUnderTheirParentsReadFromTheAssetItsFactsReadOnly()
    {
        using Bed bed = new Bed();
        Assert.NotNull(bed.Page.ShownSkeleton);
        Assert.Equal("Hips\n  Spine\n    Chest\n  LegL\n  LegR\nProp", bed.Page.Tree());
        Assert.Equal("6", bed.Page.Fact("Bones"));
        Assert.Equal("2", bed.Page.Fact("Roots"));
        Assert.Equal("2 below its root", bed.Page.Fact("Deepest chain"));

        // The first bone chosen to start; another chosen, its facts follow.
        Assert.Equal(0, bed.Page.ChosenBone);
        Assert.Equal("None: a root", bed.Row("parent"));
        Assert.Equal("3", bed.Row("children"));

        bed.Page.ChooseBone(1);
        Assert.Equal("Spine", bed.Row("name"));
        Assert.Equal("1", bed.Row("index"));
        Assert.Equal("Hips", bed.Row("parent"));
        Assert.Equal("0, 0.2, 0", bed.Row("position"));
        Assert.Equal("90° about 0, 1, 0", bed.Row("rotation"));
        Assert.Equal("1, 1, 1", bed.Row("scale"));

        bed.Page.ChooseBone(-1);
        Assert.Equal("None chosen", bed.Row("name"));
        Assert.Equal(string.Empty, bed.Row("parent"));

        // Read only, every one of them.
        List<PropertyInfo> rows = [];
        bed.Page.BoneRows.GetProperties(string.Empty, rows);
        Assert.Equal(7, rows.Count);
        foreach (PropertyInfo info in rows)
        {
            Assert.True(info.ReadOnly);
        }
    }

    [Fact]
    public void ASearchKeepsABoneFoundAndTheBonesAboveIt()
    {
        using Bed bed = new Bed();
        bed.Page.Search("leg");
        Assert.Equal("Hips\n  LegL\n  LegR", bed.Page.Tree());
        bed.Page.Search("chest");
        Assert.Equal("Hips\n  Spine\n    Chest", bed.Page.Tree());
        bed.Page.Search("nothing like it");
        Assert.Equal(string.Empty, bed.Page.Tree());
        bed.Page.Search("  ");
        Assert.Equal("Hips\n  Spine\n    Chest\n  LegL\n  LegR\nProp", bed.Page.Tree());
    }

    [Fact]
    public void ARotationSaidInDegreesAboutAnAxis()
    {
        Assert.Equal("None", SkeletonEditorPage.DescribeRotation(Quaternion.Identity));
        Assert.Equal("180° about 1, 0, 0", SkeletonEditorPage.DescribeRotation(
            Quaternion.FromAxisAngle(new Float3(1.0f, 0.0f, 0.0f), System.MathF.PI)));

        // The shorter way round: -90 about +Y is 90 about -Y.
        Assert.Equal("90° about 0, -1, 0", SkeletonEditorPage.DescribeRotation(
            Quaternion.FromAxisAngle(new Float3(0.0f, 1.0f, 0.0f), -System.MathF.PI * 0.5f)));
    }

    /// Each bone under its parent in the skeleton's order, its node's bone kept; a search keeps a
    /// bone found and the bones above it.
    [Fact]
    public void TheBoneTreeHasEachBoneUnderItsParentAndASearchKeepsWhatItFindsAndThoseAboveIt()
    {
        Skeleton skeleton = new Skeleton(5);
        string[] names = ["root", "hips", "spine", "leg_l", "prop"];

        // Prop: a second root.
        int[] parents = [-1, 0, 1, 1, -1];
        for (int b = 0; b < 5; b++)
        {
            skeleton.Bones[b].Name = names[b];
            skeleton.Bones[b].ParentIndex = parents[b];
        }

        TreeModel model = new TreeModel();
        List<int> rows = [];
        AnimationPreview.FillBoneTree(model, rows, skeleton);

        // Depth first under each root, siblings in the skeleton's order: root, hips, spine, leg_l,
        // prop.
        Assert.Equal(5, rows.Count);
        for (int b = 0; b < 5; b++)
        {
            Assert.Equal(b, rows[b]);
        }

        AnimationPreview.FillBoneTree(model, rows, skeleton, "LEG");

        // leg_l and the bones above it, any case.
        Assert.Equal(3, rows.Count);
        Assert.Equal(0, rows[0]);
        Assert.Equal(1, rows[1]);
        Assert.Equal(3, rows[2]);
    }

    // Further cases (the old wireframe test, on the previews' shared drawing).
    [Fact]
    public void TheBonesDrawOneLinePerChildBoneAtWorldJoints()
    {
        Skeleton skeleton = Rig();

        List<BoneTransform> poses = [];
        foreach (Bone bone in skeleton.Bones)
        {
            poses.Add(bone.LocalBindPose);
        }

        List<Float4x4> world = [];
        DebugDraw draw = new DebugDraw();
        AnimationPreview.DrawSkeletonBones(draw, skeleton, CollectionsMarshal.AsSpan(poses), world,
            Float4x4.Identity());

        Assert.Equal(4, world.Count);

        // Head sits two units up: the spine's unit plus its own.
        Float3 head = AnimationPreview.JointPosition(world[2]);
        Assert.True(System.Math.Abs(head.Y - 2.0f) < 1e-4f);

        // Two child bones give two lines; every joint a cross of three lines.
        Assert.Equal((2 + (4 * 3)) * 2, draw.LineVertices.Length);

        // Too few poses: nothing drawn.
        draw.Clear();
        AnimationPreview.DrawSkeletonBones(draw, skeleton,
            CollectionsMarshal.AsSpan(poses)[..2], world, Float4x4.Identity());
        Assert.False(draw.HasAnyDraws);
    }

    /// Root -> Spine -> Head, plus a second root; the spine rises one unit per bone.
    private static Skeleton Rig()
    {
        Skeleton skeleton = new Skeleton(4);
        skeleton.Bones[0].Name = "Root";
        skeleton.Bones[1].Name = "Spine";
        skeleton.Bones[1].ParentIndex = 0;
        skeleton.Bones[1].LocalBindPose.Position = new Float3(0, 1, 0);
        skeleton.Bones[2].Name = "Head";
        skeleton.Bones[2].ParentIndex = 1;
        skeleton.Bones[2].LocalBindPose.Position = new Float3(0, 1, 0);
        skeleton.Bones[3].Name = "Prop";
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
        return skeleton;
    }

    /// Markup under the data root, with the elements the editor's window registers.
    private static Node? LoadMarkup(string relative)
    {
        string data = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, data);

        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(CorePath.Join(data, relative), bytes).IsOk);

        ElementTypes.RegisterGuiElements();
        Toolkit.RegisterToolkitElements();
        MarkupLoader loader = new MarkupLoader(ElementSet.All());
        return loader.LoadFromString(System.Text.Encoding.UTF8.GetString([.. bytes]));
    }

    /// A scratch project holding one skeleton: Hips (Spine, Chest under it; LegL, LegR) and a second
    /// root, Prop.
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_skeleton_page_project";

        internal Bed()
        {
            AnimationPipeline.RegisterAll();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);

            Instance? instance = Project.SourceDb.RootGroup.CreateInstance("Rig",
                typeof(SkeletonAsset).FullName!);
            Assert.NotNull(instance);

            SkeletonAsset asset = new SkeletonAsset();
            SkeletonSource source = asset.Source;
            source.Name = "rig";

            void AddBone(string name, int parent, Float3 at, Quaternion turn)
            {
                source.BoneName.Add(name);
                source.ParentIndex.Add(parent);
                source.Translation.Add(at);
                source.Rotation.Add(turn);
                source.Scale.Add(new Float3(1.0f, 1.0f, 1.0f));
                source.InverseBindPose.Add(Float4x4.Identity());
            }

            AddBone("Hips", -1, new Float3(0.0f, 1.0f, 0.0f), Quaternion.Identity);
            AddBone("Spine", 0, new Float3(0.0f, 0.2f, 0.0f),
                Quaternion.FromAxisAngle(new Float3(0.0f, 1.0f, 0.0f), System.MathF.PI * 0.5f));
            AddBone("Chest", 1, new Float3(0.0f, 0.25f, 0.0f), Quaternion.Identity);
            AddBone("LegL", 0, new Float3(0.1f, -0.1f, 0.0f), Quaternion.Identity);
            AddBone("LegR", 0, new Float3(-0.1f, -0.1f, 0.0f), Quaternion.Identity);
            AddBone("Prop", -1, new Float3(0.5f, 1.0f, 0.0f), Quaternion.Identity);
            Assert.True(instance.WriteObject(asset).IsOk);

            Page = new SkeletonEditorPage(Context,
                new AssetPageServices { LoadMarkup = LoadMarkup }, instance);
            Assert.False(Page.LoadFailed);
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal SkeletonEditorPage Page { get; }

        internal string Row(string path) => Page.BoneRows.GetValue(path, 0).AsString;

        public void Dispose()
        {
            Page.OnClose();
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
