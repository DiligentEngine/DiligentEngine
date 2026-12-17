using System;
using System.Threading;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Engine.Animation;
using Diligent.Engine.Models;
using Diligent.Engine.Render;
using Diligent.Image.IO;
using Diligent.Models;
using Diligent.Models.Resource;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.VFS;
using Xunit;

using static Diligent.Core.Math;
using CorePath = Diligent.Core.IO.Path;
using IoPath = System.IO.Path;

namespace Diligent.Editor.ModelPreview.Tests;

/// A model file opened for viewing without a project (the import window's model preview). It opens
/// into its own cache folder and binds, with its stats counted from the file; opened again it binds
/// what was cooked before, stats included. The bound model goes into a scene as entities, a skinned
/// one playing its first clip, and its clips are driven. Also covered: the record beside the cooked
/// files, which files open by extension, the materials and textures listed, and the loose texture
/// rule. No GPU.
public sealed class ModelPreviewTests
{
    private const string Fox = "Tests/Models/FoxNested/glTF/Fox.gltf";

    [Fact]
    public void AModelFileIsOneOpenedByItsExtension()
    {
        Assert.True(ModelLibrary.IsModelFile("a/b/Fox.gltf"));
        Assert.True(ModelLibrary.IsModelFile("Fox.GLB"));
        Assert.True(ModelLibrary.IsModelFile("/x/Unit.FBX"));
        Assert.True(ModelLibrary.IsModelFile("crate.obj"));
        Assert.False(ModelLibrary.IsModelFile("texture.png"));
        Assert.False(ModelLibrary.IsModelFile("fbx"));
        Assert.False(ModelLibrary.IsModelFile("folder.fbx/readme"));
    }

    [Fact]
    public void TheRecordBesideACookedModelReadsBackAsItWasWritten()
    {
        ModelStats stats = new ModelStats
        {
            Meshes = 3,
            Vertices = 1234,
            Triangles = 999,
            Materials = 2,
            Textures = 1,
            Bones = 24,
            Skins = 1,
            Size = new Float3(1.5f, 2.0f, 0.25f),
        };
        stats.Clips.Add("Run");
        stats.ClipSeconds.Add(0.75f);
        stats.Clips.Add("Idle and look");
        stats.ClipSeconds.Add(3.0f);
        Guid model = Guid.Parse("12345678-9abc-def0-0fed-cba987654321");

        ModelStats read = new ModelStats();
        Assert.True(ModelLibrary.ReadRecord(ModelLibrary.WriteRecord(model, stats),
            out Guid readModel, read));
        Assert.Equal(model, readModel);
        Assert.Equal(3u, read.Meshes);
        Assert.Equal(1234u, read.Vertices);
        Assert.Equal(999u, read.Triangles);
        Assert.Equal(2u, read.Materials);
        Assert.Equal(1u, read.Textures);
        Assert.Equal(24u, read.Bones);
        Assert.Equal(1u, read.Skins);
        Assert.True(Near(read.Size.Y, 2.0f));
        Assert.Equal(2, read.Clips.Count);

        // A name with spaces survives.
        Assert.Equal("Idle and look", read.Clips[1]);
        Assert.True(Near(read.ClipSeconds[0], 0.75f));

        // No model guid: the model cooks again.
        ModelStats ignored = new ModelStats();
        Assert.False(ModelLibrary.ReadRecord("meshes 3\n", out _, ignored));
    }

    [Fact]
    public void ASkinnedGltfOpensIntoItsCacheCountedAndBindsAgainFromIt()
    {
        string fox = TestModel(Fox);
        string cache = FreshCache("scratch_model_preview_cache");
        try
        {
            string folder;
            uint triangles;
            int clips;
            {
                using OpenModel open = new OpenModel();
                Assert.Equal(ModelOpenOutcome.Opened, open.Open(fox, cache, null));
                Assert.True(open.IsOpen);
                ModelStats first = open.Stats;
                folder = open.CacheFolder;
                Assert.True(first.Meshes > 0);
                Assert.True(first.Triangles > 0);
                Assert.True(first.Bones > 0);
                Assert.NotEmpty(first.Clips);
                Assert.True(open.Model!.Meshes.Count > 0);
                Assert.NotNull(open.Model.Skeleton.Get);
                triangles = first.Triangles;
                clips = first.Clips.Count;
            }

            Assert.True(FileSystem.FileExists(CorePath.Join(folder, OpenModel.RecordName)));

            // Opened again: bound from the cache with the same stats, nothing cooked.
            using OpenModel again = new OpenModel();
            Assert.Equal(ModelOpenOutcome.FromCache, again.Open(fox, cache, null));
            Assert.Equal(folder, again.CacheFolder);
            Assert.Equal(triangles, again.Stats.Triangles);
            Assert.Equal(clips, again.Stats.Clips.Count);
            Assert.Equal(clips, again.Model!.Animations.Count);

            // A missing file gets no folder, and does not open.
            Assert.Equal(string.Empty, ModelLibrary.CacheFolderFor(cache, "/no/such/model.fbx"));
            using OpenModel missing = new OpenModel();
            Assert.Equal(ModelOpenOutcome.NotFound, missing.Open("/no/such/model.fbx", cache, null));
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(cache);
        }
    }

    [Fact]
    public void TheBoundModelGoesIntoASceneASkinnedOnePlayingItsFirstClip()
    {
        string fox = TestModel(Fox);
        string cache = FreshCache("scratch_model_preview_scene");
        try
        {
            using OpenModel open = new OpenModel();
            Assert.False(open.IsOpen);
            Assert.Equal(ModelOpenOutcome.Opened, open.Open(fox, cache, null));

            using Scene level = new Scene("preview");
            _ = level.AddSystem<MeshComponentManager>();
            AnimationScene.AddAnimationSceneManagers(level);
            InstantiateOptions options = new InstantiateOptions();
            options.RootTransform.Scale = new Float3(0.5f, 0.5f, 0.5f);
            ModelInstance instance = new ModelInstance();
            ModelInstances.Instantiate(level, open.Model!, "Fox", options, instance);
            Assert.True(level.IsValid(instance.Root));
            Assert.True(Near(level.GetLocalTransform(instance.Root).Scale.X, 0.5f));
            Assert.NotEmpty(instance.Skinned);
            Assert.True(instance.Animated);
            SkeletalAnimationComponentManager? animators =
                level.GetSystem<SkeletalAnimationComponentManager>();
            Assert.NotNull(animators);
            ref readonly SkeletalAnimationComponent animator = ref animators!.Get(instance.Root);
            Assert.False(System.Runtime.CompilerServices.Unsafe.IsNullRef(in animator));
            Assert.NotNull(animator.MeshEntities);
            Assert.Equal(instance.Skinned.Count, animator.MeshEntities.Count);

            // A skinned mesh sits in its skeleton's space: at identity under the skeleton's parent
            // node (the root when it has none), as the project's model prefab places it.
            ModelResource model = open.Model!;
            Assert.True(model.SkeletonParentNode >= -1);
            foreach (EntityHandle skinned in instance.Skinned)
            {
                Transform local = level.GetLocalTransform(skinned);
                Assert.True(Near(local.Position.X, 0.0f));
                Assert.True(Near(local.Scale.Y, 1.0f));
                if (model.SkeletonParentNode == -1)
                {
                    Assert.Equal(instance.Root, level.GetParent(skinned));
                }
                else
                {
                    Assert.Equal(model.Nodes[model.SkeletonParentNode].Name,
                        level.GetEntityName(level.GetParent(skinned)));
                }
            }

            // Without the animation managers it still shows, unanimated, and the same when asked not
            // to animate.
            using Scene still = new Scene("still");
            _ = still.AddSystem<MeshComponentManager>();
            ModelInstance plain = new ModelInstance();
            ModelInstances.Instantiate(still, open.Model!, "Fox", new InstantiateOptions(), plain);
            Assert.True(still.IsValid(plain.Root));
            Assert.False(plain.Animated);
            InstantiateOptions frozen = new InstantiateOptions { Animate = false };
            ModelInstance held = new ModelInstance();
            ModelInstances.Instantiate(level, open.Model!, "Fox2", frozen, held);
            Assert.False(held.Animated);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(cache);
        }
    }

    [Fact]
    public void TheAnimationBarPicksAClipPausesStepsScrubsLoopsAndSpeedsUp()
    {
        string fox = TestModel(Fox);
        string cache = FreshCache("scratch_model_preview_playback");
        try
        {
            using OpenModel open = new OpenModel();
            Assert.Equal(ModelOpenOutcome.Opened, open.Open(fox, cache, null));
            using Scene level = new Scene("preview");
            _ = level.AddSystem<MeshComponentManager>();
            AnimationScene.AddAnimationSceneManagers(level);
            ModelInstance instance = new ModelInstance();
            ModelInstances.Instantiate(level, open.Model!, "Fox", new InstantiateOptions(),
                instance);
            ClipPlayback playback = new ClipPlayback(level, instance.Root, open.Model!);
            Assert.True(playback.HasClips);
            Assert.Equal(3, playback.ClipCount);

            // Instantiate plays the first.
            Assert.Equal(0, playback.Selected);
            Assert.Equal("Walk", playback.ClipName(1));

            // The manager builds the player and starts the clip.
            level.Update(0.1f);
            Assert.NotNull(playback.Player);
            Assert.True(playback.Playing);

            // A selected clip plays from its start on the next update.
            playback.Select(1);
            level.Update(0.0f);
            Assert.Same(open.Model!.Animations[1].Get, playback.Player!.CurrentClip);
            Assert.True(Near(playback.Time, 0.0f));

            // While paused, time stands still; a scrub and a step move it and stay paused.
            playback.SetPlaying(false);
            level.Update(0.5f);
            Assert.True(Near(playback.Time, 0.0f));
            playback.Scrub(0.4f);
            Assert.True(Near(playback.Time, 0.4f));
            playback.Step(1);
            Assert.True(Near(playback.Time, 0.4f + (1.0f / ClipPlayback.StepFps)));
            Assert.False(playback.Playing);
            playback.Scrub(1000.0f);

            // Clamped to the clip.
            Assert.True(Near(playback.Time, playback.Duration));
            playback.Stop();
            Assert.True(Near(playback.Time, 0.0f));
            Assert.False(playback.Playing);

            // Twice the speed advances twice the time.
            playback.SetSpeed(2.0f);
            playback.SetPlaying(true);
            level.Update(0.1f);
            Assert.True(Near(playback.Time, 0.2f));
            playback.SetSpeed(1.0f);

            // Without looping it stops at the end, and playing again starts it over.
            playback.SetLooping(false);
            level.Update(playback.Duration + 1.0f);
            Assert.False(playback.Playing);
            Assert.True(Near(playback.Time, playback.Duration));
            playback.SetPlaying(true);
            Assert.True(playback.Playing);
            Assert.True(Near(playback.Time, 0.0f));

            // With looping it starts over past the end.
            playback.SetLooping(true);
            level.Update(playback.Duration + 0.25f);
            Assert.True(playback.Playing);
            Assert.True(Near(playback.Time, 0.25f, 0.01f));
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(cache);
        }
    }

    [Fact]
    public void AMaterialWithoutItsTextureTakesTheImageBesideTheModel()
    {
        string folder = FreshCache("scratch_model_preview_loose");
        try
        {
            Imaging.Image pixel = new Imaging.Image(2, 2, Imaging.PixelFormat.RGBA8);
            foreach (string name in new[] { "Body.png", "Knight.png", "aaa.png" })
            {
                Assert.True(ImageIO.SaveImage(pixel, CorePath.Join(folder, name),
                    ImageFileFormat.PNG).IsOk);
            }

            string path = CorePath.Join(folder, "Knight.fbx");

            Models.Model model = new Models.Model();
            int own = model.AddTexture(new ModelTexture());

            // Takes the image named like it (ignoring case); no image named like it: takes the
            // model's; already linked: left alone.
            int body = Material(model, "body", -1);
            int cloak = Material(model, "Cloak", -1);
            int kept = Material(model, "Sword", own);
            Assert.Equal(2u, ModelLibrary.ApplyLooseTextures(model, path));
            Assert.Equal("Body.png",
                model.Textures[model.Materials[body].BaseColorTextureIndex].Uri);
            Assert.Equal("Knight.png",
                model.Textures[model.Materials[cloak].BaseColorTextureIndex].Uri);
            Assert.Equal(own, model.Materials[kept].BaseColorTextureIndex);

            // With neither name's image present, nothing: the other images beside it are not its,
            // and the material keeps its own colour (a model of plain colours among a game's
            // sources).
            Models.Model other = new Models.Model();
            int jacket = Material(other, "Jacket", -1);
            other.Materials[jacket].BaseColorFactor = new Float4(0.95f, 0.4f, 0.1f, 1.0f);
            Assert.Equal(0u,
                ModelLibrary.ApplyLooseTextures(other, CorePath.Join(folder, "Rider.glb")));
            Assert.Equal(-1, other.Materials[jacket].BaseColorTextureIndex);
            Assert.Equal(0, other.Textures.Length);
            Assert.True(Near(other.Materials[jacket].BaseColorFactor.X, 0.95f));

            // A folder without images: nothing is applied.
            Models.Model bare = new Models.Model();
            _ = Material(bare, string.Empty, -1);
            Assert.Equal(0u, ModelLibrary.ApplyLooseTextures(bare, "/no/such/folder/x.fbx"));
            Assert.Equal(-1, bare.Materials[0].BaseColorTextureIndex);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(folder);
        }
    }

    /// The materials and textures listed: they round-trip through the record (names with spaces, a
    /// texture inside the file with no file name) and are counted from a known model (the Fox: one
    /// PBR material whose base color is its one texture, an image beside the file).
    [Fact]
    public void TheMaterialsAndTexturesAreListedKeptInTheRecordCountedFromTheFile()
    {
        ModelStats stats = new ModelStats();
        stats.TextureList.Add(new ModelTextureInfo
        {
            Name = "Body Skin",
            Width = 1024,
            Height = 512,
            File = "skin.png",
        });
        stats.TextureList.Add(new ModelTextureInfo { Name = "inside", Width = 64, Height = 64 });
        ModelMaterialInfo coat = new ModelMaterialInfo { Name = "Fur coat", Shading = "Phong" };
        coat.Slots.Add(new ModelMaterialInfo.Slot { SlotName = "base color", Texture = 0 });
        coat.Slots.Add(new ModelMaterialInfo.Slot { SlotName = "normal", Texture = 1 });
        stats.MaterialList.Add(coat);
        stats.MaterialList.Add(new ModelMaterialInfo { Name = "Bare", Shading = "PBR" });

        ModelStats read = new ModelStats();
        Assert.True(ModelLibrary.ReadRecord(
            ModelLibrary.WriteRecord(Guid.Parse("00000001-0000-0000-0000-000000000002"), stats),
            out _, read));
        Assert.Equal(2, read.TextureList.Count);
        Assert.Equal("Body Skin", read.TextureList[0].Name);
        Assert.Equal(1024u, read.TextureList[0].Width);
        Assert.Equal(512u, read.TextureList[0].Height);
        Assert.Equal("skin.png", read.TextureList[0].File);
        Assert.Equal(string.Empty, read.TextureList[1].File);
        Assert.Equal(2, read.MaterialList.Count);
        Assert.Equal("Fur coat", read.MaterialList[0].Name);
        Assert.Equal("Phong", read.MaterialList[0].Shading);
        Assert.Equal(2, read.MaterialList[0].Slots.Count);
        Assert.Equal("normal", read.MaterialList[0].Slots[1].SlotName);
        Assert.Equal(1u, read.MaterialList[0].Slots[1].Texture);
        Assert.Empty(read.MaterialList[1].Slots);

        // Counted from the Fox.
        string fox = TestModel(Fox);
        Models.Model model = new Models.Model();
        ModelStats counted = new ModelStats();
        Assert.Equal(ModelOpenOutcome.Opened, OpenModel.LoadFile(fox, true, model, counted));
        Assert.Single(counted.MaterialList);
        Assert.Equal("fox_material", counted.MaterialList[0].Name);
        Assert.Equal("PBR", counted.MaterialList[0].Shading);
        Assert.Single(counted.MaterialList[0].Slots);
        Assert.Equal("base color", counted.MaterialList[0].Slots[0].SlotName);
        Assert.Single(counted.TextureList);
        Assert.Equal("Texture.png", counted.TextureList[0].File);
        Assert.True(counted.TextureList[0].Width > 0);
    }

    /// A cook told to stop says so and clears its folder, so the next open cooks afresh; Cook and
    /// Bind are Finish's two halves.
    ///
    /// THE BEEF TOOK A REFERENCE on the cache here ("as a worker's cook keeps it") and released it
    /// after. Holding the cache in a local is that reference here, and the collector keeps it while
    /// the local does.
    [Fact]
    public void ACookToldToStopSaysSoAndClearsItsFolderCookAndBindAreFinishsTwoHalves()
    {
        string fox = TestModel(Fox);
        string cache = FreshCache("scratch_model_viewer_cook_cancel");
        try
        {
            Models.Model model = new Models.Model();
            ModelStats stats = new ModelStats();
            Assert.Equal(ModelOpenOutcome.Opened, OpenModel.LoadFile(fox, true, model, stats));

            string folder;
            {
                using OpenModel open = new OpenModel();
                Assert.Equal(ModelOpenBegun.NeedsFile,
                    open.Begin(fox, cache, null, out ModelOpenOutcome outcome));
                folder = open.CacheFolder;
                ModelCache? kept = open.Cache;
                Assert.NotNull(kept);
                using CancellationTokenSource cancel = new CancellationTokenSource();
                cancel.Cancel();
                Assert.Equal(ModelOpenOutcome.Cancelled,
                    OpenModel.Cook(kept, model, stats, out Guid _, cancel.Token));

                // Nothing half made is left for the next open.
                Assert.False(FileSystem.DirectoryExists(folder));
                Assert.False(open.IsOpen);

                // A cook after it on the same cache makes the folder again, and cooks.
                Assert.Equal(ModelOpenOutcome.Opened,
                    OpenModel.Cook(kept, model, stats, out Guid _,
                        TestContext.Current.CancellationToken));
                Assert.True(FileSystem.DirectoryExists(folder));

                // The next open, below, finds no record and cooks.
                _ = FileSystem.RemoveDirectoryRecursive(folder);
            }

            // The next open finds no record and cooks; split, as a window runs it, it binds what Cook
            // made.
            using OpenModel reopened = new OpenModel();
            Assert.Equal(ModelOpenBegun.NeedsFile,
                reopened.Begin(fox, cache, null, out ModelOpenOutcome begun));
            Assert.Equal(ModelOpenOutcome.Opened,
                OpenModel.Cook(reopened.Cache!, model, stats, out Guid cooked,
                    TestContext.Current.CancellationToken));
            Assert.True(FileSystem.FileExists(CorePath.Join(folder, OpenModel.RecordName)));
            ModelStats bound = new ModelStats { Triangles = stats.Triangles };
            Assert.Equal(ModelOpenOutcome.Opened, reopened.Bind(cooked, bound));
            Assert.True(reopened.IsOpen);
            Assert.Equal(stats.Triangles, reopened.Stats.Triangles);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(cache);
        }
    }

    /// A part of the bound model found by the name the import's plan gives it, as its type.
    [Fact]
    public void APartOfTheBoundModelFoundByTheNameTheImportsPlanGivesItAsItsType()
    {
        string fox = TestModel(Fox);
        string cache = FreshCache("scratch_model_viewer_parts");
        try
        {
            using OpenModel open = new OpenModel();
            open.LooseTextures = false;
            Assert.Equal(ModelOpenOutcome.Opened, open.Open(fox, cache, null));

            // Fox.gltf: the mesh "fox1" and the material "fox_material", named as the plan names
            // them.
            ResourceHandle? mesh = open.FindPart("fox1", typeof(Geometry.StaticMesh));
            Assert.NotNull(mesh);

            // The model's own (a skinned mesh, as a mesh).
            Assert.Same(open.Model!.Meshes[0].Get, mesh.Product);
            ResourceHandle? material = open.FindPart("fox_material", typeof(Materials.Material));
            Assert.NotNull(material);
            Assert.IsType<Materials.Material>(material.Product, false);

            // A mesh is not a material, and only the whole name finds a part.
            Assert.Null(open.FindPart("fox1", typeof(Materials.Material)));
            Assert.Null(open.FindPart("fox", typeof(Geometry.StaticMesh)));
            Assert.Null(open.FindPart("no_such_part", typeof(Geometry.StaticMesh)));
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(cache);
        }
    }

    private static int Material(Models.Model into, string name, int texture)
    {
        ModelMaterial material = new ModelMaterial { Name = name };
        material.BaseColorTextureIndex = texture;
        return into.AddMaterial(material);
    }

    private static string TestModel(string relative)
    {
        string root = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, root);
        return DataRoot.DataPath(root, relative);
    }

    /// A fresh folder under the test's working directory.
    private static string FreshCache(string name)
    {
        string path = IoPath.Join(FileSystem.CurrentDirectory, name);
        _ = FileSystem.RemoveDirectoryRecursive(path);
        Assert.True(FileSystem.CreateDirectory(path));
        return path;
    }

    private static bool Near(float a, float b, float tolerance = 0.001f) =>
        Abs(a - b) <= tolerance;
}
