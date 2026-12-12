using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.ModelImporter;
using Diligent.Pipeline.Importer;
using Diligent.VFS;
using Xunit;
using IoPath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Geometry.Tests;

/// The import window's preview of a model file, without a host (no view): the file is read on the
/// editor's task pool, cooked into its cache folder and bound, and its facts and clips show; opened
/// again it binds from the cache at once. It takes the frame hooks the window drives. A file the
/// loaders cannot read opens nothing and says so.
[Collection("ModelFilePreview")]
public class ModelFilePreviewTests
{
    [Fact]
    public void ReadOffTheMainThreadCookedAndBoundItsFactsAndClipsShownOpenedAgainFromTheCache()
    {
        string cache = FreshCache("scratch_model_file_preview");
        try
        {
            string fox = TestModel("Tests/Models/FoxNested/glTF/Fox.gltf");
            using TaskPool tasks = new TaskPool(1);

            // No host: no view.
            AssetPageServices services = new AssetPageServices();

            ModelFilePreview preview = new ModelFilePreview(fox, cache, tasks, services);
            try
            {
                // The window drives its frames.
                Assert.True(preview is IImportPreviewFrames);

                int changed = 0;
                preview.SetOnChanged(() => changed++);

                // Still reading.
                Assert.False(preview.IsOpen);
                Assert.Empty(preview.Facts);
                tasks.Finish();

                // Cooked; its parts now load on the pool, a few a frame.
                Assert.True(preview.IsLoading);
                Assert.False(preview.IsOpen);
                preview.FinishLoading();
                Assert.Equal(1, changed);
                Assert.True(preview.IsOpen);

                // Fox.gltf: one mesh of 576 triangles, one material and texture, 24 bones, three
                // clips.
                IReadOnlyList<string> facts = preview.Facts;
                Assert.Equal(6, facts.Count);
                Assert.Equal("Meshes 1", facts[0]);
                Assert.Equal("Triangles 576", facts[1]);
                Assert.Equal("Materials 1", facts[2]);
                Assert.Equal("Textures 1", facts[3]);
                Assert.Equal("Bones 24", facts[4]);
                Assert.Equal("Clips 3", facts[5]);
                Assert.Equal(3, preview.Clips.Count);
                Assert.Equal("Survey", preview.Clips[0]);
            }
            finally
            {
                preview.Close();
            }

            // Opened again, it loads what the first open cooked, with no read and no cook: its
            // parts load on the pool, never on the window's thread.
            ModelFilePreview again = new ModelFilePreview(fox, cache, tasks, services);
            try
            {
                Assert.True(again.IsLoading);
                Assert.False(again.IsOpen);
                again.FinishLoading();
                Assert.True(again.IsOpen);
                Assert.Equal(6, again.Facts.Count);
            }
            finally
            {
                again.Close();
            }

            // A file the loaders cannot read: nothing opens, no facts.
            string junk = IoPath.Join(cache, "junk.glb");
            Assert.True(FileSystem.WriteFile(junk,
                Encoding.UTF8.GetBytes("not a model")).IsOk);

            ModelFilePreview broken = new ModelFilePreview(junk, cache, tasks, services);
            try
            {
                tasks.Finish();
                Assert.False(broken.IsOpen);
                Assert.Empty(broken.Facts);
            }
            finally
            {
                broken.Close();
            }
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(cache);
        }
    }

    /// Given the importer's read, it cooks that on the pool, never on the window's thread, and
    /// reads nothing itself.
    [Fact]
    public void GivenTheImportersReadItCooksThatOnThePoolAndReadsNothingItself()
    {
        string cache = FreshCache("scratch_model_file_preview_read");
        try
        {
            string fox = TestModel("Tests/Models/FoxNested/glTF/Fox.gltf");
            ModelFileImporter importer = new ModelFileImporter();
            LoadedModel? loaded = importer.PrepareOnWorker(fox) as LoadedModel;
            Assert.NotNull(loaded);

            using TaskPool tasks = new TaskPool(1);
            AssetPageServices services = new AssetPageServices();
            ModelFilePreview preview = new ModelFilePreview(fox, cache, tasks, services,
                loaded.Model);
            try
            {
                // Its cook is a task: the window's thread goes on, with no read of its own.
                Assert.False(preview.IsOpen);
                Assert.Equal(1, tasks.InFlight);
                tasks.Finish();

                // Its parts, then the bind.
                preview.FinishLoading();
                Assert.True(preview.IsOpen);
                Assert.Equal(6, preview.Facts.Count);
            }
            finally
            {
                preview.Close();
            }
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(cache);
        }
    }

    /// StopReading ends its cook before the import may change the importer's model; it then never
    /// opens.
    [Fact]
    public void StopReadingEndsItsCookBeforeTheImportMayChangeTheImportersModel()
    {
        string cache = FreshCache("scratch_model_file_preview_stop");
        try
        {
            string fox = TestModel("Tests/Models/FoxNested/glTF/Fox.gltf");
            ModelFileImporter importer = new ModelFileImporter();
            LoadedModel? loaded = importer.PrepareOnWorker(fox) as LoadedModel;
            Assert.NotNull(loaded);

            using TaskPool tasks = new TaskPool(1);
            AssetPageServices services = new AssetPageServices();
            ModelFilePreview preview = new ModelFilePreview(fox, cache, tasks, services,
                loaded.Model);
            try
            {
                preview.StopReading();

                // Ended (cancelled, or finished just before), only its hand-back left.
                Assert.True(tasks.InFlight <= 1);
                tasks.Finish();

                // A stopped preview's completion does not run.
                Assert.False(preview.IsOpen);
            }
            finally
            {
                preview.Close();
            }
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(cache);
        }
    }

    /// A texture part shows its picture in place of the model, from the importer's read; the whole
    /// file brings the model back, and a texture it has no picture of keeps the model.
    [Fact]
    public void ATexturePartShowsItsPictureFromTheImportersReadTheWholeFileBringsItBack()
    {
        string cache = FreshCache("scratch_model_file_preview_texture");
        try
        {
            string fox = TestModel("Tests/Models/FoxNested/glTF/Fox.gltf");
            ModelFileImporter importer = new ModelFileImporter();
            object? prepared = importer.PrepareOnWorker(fox);
            LoadedModel? loaded = prepared as LoadedModel;
            Assert.NotNull(loaded);

            ImportOptions options = importer.CreateOptions();
            ImportPlan plan = new ImportPlan();
            importer.DescribeImport(fox, options, prepared, plan);

            ImportPlanEntry? texture = null;
            foreach (ImportPlanEntry entry in plan.Entries)
            {
                if (entry.Kind == ImportResourceKind.Texture)
                {
                    texture = entry;
                }
            }

            Assert.NotNull(texture);

            using TaskPool tasks = new TaskPool(1);
            AssetPageServices services = new AssetPageServices();
            ModelFilePreview preview = new ModelFilePreview(fox, cache, tasks, services,
                loaded.Model);
            try
            {
                Assert.False(preview.ShowsPicture);

                // The importer read it: its pixels are here.
                Assert.True(preview.ShowPart(texture));
                Assert.True(preview.ShowsPicture);
                preview.ShowWhole();
                Assert.False(preview.ShowsPicture);

                // No picture of that name: the model stays.
                ImportPlanEntry missing = new ImportPlanEntry(ImportResourceKind.Texture,
                    "no_such_texture", "no_such_texture");
                Assert.False(preview.ShowPart(missing));
                Assert.False(preview.ShowsPicture);
                tasks.Finish();

                // Cooked into the cache, for the open after.
                preview.FinishLoading();
            }
            finally
            {
                preview.Close();
            }

            // Opened again, from the preview's cache (no cook): the picture still comes from the
            // read.
            ModelFilePreview again = new ModelFilePreview(fox, cache, tasks, services,
                loaded.Model);
            try
            {
                Assert.True(again.IsLoading);
                Assert.True(again.ShowPart(texture));
                Assert.True(again.ShowsPicture);
                again.FinishLoading();
            }
            finally
            {
                again.Close();
            }
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(cache);
        }
    }

    /// The skeleton's details show its bones in a tree; a bone chosen there is the one drawn apart.
    [Fact]
    public void TheSkeletonsDetailsShowItsBonesInATreeABoneChosenThereIsTheOneDrawnApart()
    {
        string cache = FreshCache("scratch_model_file_preview_bones");
        try
        {
            string fox = TestModel("Tests/Models/FoxNested/glTF/Fox.gltf");
            ModelFileImporter importer = new ModelFileImporter();
            object? prepared = importer.PrepareOnWorker(fox);
            LoadedModel? loaded = prepared as LoadedModel;
            Assert.NotNull(loaded);

            ImportOptions options = importer.CreateOptions();
            ImportPlan plan = new ImportPlan();
            importer.DescribeImport(fox, options, prepared, plan);

            ImportPlanEntry? skeleton = null;
            ImportPlanEntry? mesh = null;
            foreach (ImportPlanEntry entry in plan.Entries)
            {
                if (entry.Kind == ImportResourceKind.Skeleton)
                {
                    skeleton = entry;
                }

                if (entry.Kind == ImportResourceKind.Mesh)
                {
                    mesh = entry;
                }
            }

            Assert.NotNull(skeleton);
            Assert.NotNull(mesh);

            using TaskPool tasks = new TaskPool(1);
            AssetPageServices services = new AssetPageServices();
            ModelFilePreview preview = new ModelFilePreview(fox, cache, tasks, services,
                loaded.Model);
            try
            {
                // Not before the model is in.
                Assert.Null(preview.PartView(skeleton));
                tasks.Finish();
                preview.FinishLoading();
                Assert.True(preview.IsOpen);

                // The bones' tree; a mesh has no view of its own.
                Assert.NotNull(preview.PartView(skeleton));
                Assert.Null(preview.PartView(mesh));
                Assert.Equal(-1, preview.ChosenBone);
                preview.ChooseBone(3);
                Assert.Equal(3, preview.ChosenBone);
            }
            finally
            {
                preview.Close();
            }
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(cache);
        }
    }

    /// It draws the model as it will import: a material left out (all, or one) as the default, a
    /// texture left out (all, or one) not drawn.
    [Fact]
    public void ItDrawsTheModelAsItWillImportAMaterialAsTheDefaultATextureNotDrawn()
    {
        string cache = FreshCache("scratch_model_file_preview_default_material");
        try
        {
            string fox = TestModel("Tests/Models/FoxNested/glTF/Fox.gltf");
            ModelFileImporter importer = new ModelFileImporter();
            object? prepared = importer.PrepareOnWorker(fox);
            LoadedModel? loaded = prepared as LoadedModel;
            Assert.NotNull(loaded);

            ModelImportOptions? options = importer.CreateOptions() as ModelImportOptions;
            Assert.NotNull(options);
            options.ImportMaterials = false;

            using TaskPool tasks = new TaskPool(1);
            AssetPageServices services = new AssetPageServices();
            ModelFilePreview preview = new ModelFilePreview(fox, cache, tasks, services,
                loaded.Model, options);
            try
            {
                tasks.Finish();
                preview.FinishLoading();
                Assert.True(preview.IsOpen);

                // As it will import: no materials.
                Assert.True(preview.DrawsDefaultMaterial);
                options.ImportMaterials = true;
                preview.OnSettingsChanged();
                Assert.False(preview.DrawsDefaultMaterial);
                options.ImportMaterials = false;
                preview.OnSettingsChanged();
                Assert.True(preview.DrawsDefaultMaterial);

                // One material left out in the review (the plan as the window keeps it in the
                // settings).
                options.ImportMaterials = true;

                ImportPlan plan = new ImportPlan();
                importer.DescribeImport(fox, options, prepared, plan);
                options.Selection.CopyFrom(plan);
                foreach (ImportPlanEntry entry in options.Selection.Entries)
                {
                    if (entry.Kind == ImportResourceKind.Material)
                    {
                        entry.Enabled = false;
                    }
                }

                preview.OnSettingsChanged();
                Assert.True(preview.DrawsDefaultMaterial);
                Assert.False(preview.DrawsWithoutTextures);

                // (One texture left out is found by its texture, which a preview without a device
                // has none of: that case is the editor's to check.) All textures left out by the
                // setting; then nothing left out.
                options.Selection.CopyFrom(plan);
                options.ImportTextures = false;
                preview.OnSettingsChanged();
                Assert.True(preview.DrawsWithoutTextures);
                options.ImportTextures = true;
                preview.OnSettingsChanged();
                Assert.False(preview.DrawsWithoutTextures);
                Assert.False(preview.DrawsDefaultMaterial);
            }
            finally
            {
                preview.Close();
            }
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(cache);
        }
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
        FileSystem.CreateDirectory(path);
        return path;
    }
}
