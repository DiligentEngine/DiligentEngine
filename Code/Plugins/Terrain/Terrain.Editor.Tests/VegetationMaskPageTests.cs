using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Image.IO;
using Diligent.Imaging;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Terrain.Tests;

/// The vegetation mask page over its markup (Data/Editor/ImagePage.xml) and a scratch project,
/// without a host: a painted mask's planes one at a time, the density under the pointer, its size
/// read only; a plane added keeping those painted; a blank mask; an imported one's planes its
/// image's channels.
public class VegetationMaskPageTests
{
    [Fact]
    [RequiresUnreferencedCode("The page reads the asset's fields by reflection.")]
    public void APaintedMasksPlanesOneAtATimeTheDensityUnderThePointerItsSizeReadOnly()
    {
        using Bed bed = new Bed();
        VegetationMaskPage page = bed.Open(bed.Grass);
        Assert.False(page.LoadFailed);
        Assert.True(page.Painted);
        Assert.False(page.Imported);
        Assert.Equal(2u, page.PlaneCount);
        Assert.NotNull(page.PlaneChoice);
        Assert.Equal(0, page.PlaneChoice.SelectedIndex);
        Assert.True(page.DensityAt(0, 0, out byte first));
        Assert.Equal(255, first);

        // One texel of eight.
        Assert.Equal("13%", page.Fact("Covered"));

        page.ShowPlane(1);
        Assert.Equal(1u, page.ShownPlane);
        Assert.Equal(1, page.PlaneChoice.SelectedIndex);
        Assert.True(page.DensityAt(3, 1, out byte last));

        // The ramp's last.
        Assert.Equal(210, last);

        // Off the mask.
        Assert.False(page.DensityAt(4, 0, out byte off));
        Assert.Equal(0, off);
        Assert.True(page.Preview!.View.HasImage);

        Assert.True(ReadOnly(page, "Width"));
        Assert.True(ReadOnly(page, "Height"));
        Assert.False(ReadOnly(page, "PlaneCount"));
        Assert.NotEmpty(page.Notice("size"));
        Assert.Equal("Yes", page.Fact("Painted"));
        page.OnClose();
    }

    [Fact]
    [RequiresUnreferencedCode("The page reads the asset's fields by reflection.")]
    public void APlaneAddedKeepsThosePaintedOneUndoStep()
    {
        using Bed bed = new Bed();
        VegetationMaskPage page = bed.Open(bed.Grass);
        page.ShowPlane(1);
        page.Edit("PlaneCount", new PropertyWrite(new Variant((long)3)));
        Assert.Equal(3u, page.PlaneCount);

        // The plane shown stays.
        Assert.Equal(1u, page.ShownPlane);
        Assert.True(page.DensityAt(3, 1, out byte kept));
        Assert.Equal(210, kept);
        page.ShowPlane(2);
        Assert.True(page.DensityAt(0, 0, out byte fresh));

        // A new plane starts empty.
        Assert.Equal(0, fresh);

        page.Commands.Undo();
        Assert.Equal(2u, page.PlaneCount);

        // What is left of it.
        Assert.Equal(1u, page.ShownPlane);
        page.OnClose();
    }

    [Fact]
    [RequiresUnreferencedCode("The page reads the asset's fields by reflection.")]
    public void ABlankMaskSaysNothingIsPaintedAndKeepsItsSizeEditable()
    {
        using Bed bed = new Bed();
        VegetationMaskPage page = bed.Open(bed.Fresh);
        Assert.False(page.Painted);
        Assert.False(page.Preview!.View.HasImage);
        Assert.False(ReadOnly(page, "Width"));
        Assert.Empty(page.Notice("size"));
        Assert.Equal("Not yet", page.Fact("Painted"));
        page.OnClose();
    }

    /// The cook keeps an imported mask's first PlaneCount channels (at most four), so its plane
    /// count stays editable.
    [Fact]
    [RequiresUnreferencedCode("The page reads the asset's fields by reflection.")]
    public void AnImportedMasksPlanesAreItsImagesChannelsItsSizeReadOnly()
    {
        using Bed bed = new Bed();
        VegetationMaskPage page = bed.Open(bed.Field);
        Assert.True(page.Imported);
        Assert.Equal(4u, page.PlaneCount);
        page.ShowPlane(2);
        Assert.True(page.DensityAt(1, 0, out byte blue));

        // The second texel's blue.
        Assert.Equal(70, blue);
        Assert.True(ReadOnly(page, "Width"));
        Assert.False(ReadOnly(page, "PlaneCount"));
        Assert.Equal("2 x 1", page.Fact("Source Size"));
        page.OnClose();
    }

    private static bool ReadOnly(VegetationMaskPage page, string path)
    {
        List<PropertyInfo> rows = [];
        page.Properties!.GetProperties(string.Empty, rows);
        foreach (PropertyInfo info in rows)
        {
            if (info.Name == path)
            {
                return info.ReadOnly;
            }
        }

        Assert.Fail($"no row {path}");
        return false;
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

    /// A project with a painted mask ("Grass": 4 x 2, two planes, the second a ramp), a blank one
    /// ("Fresh") and one imported from a 2 x 1 image ("Field", four planes).
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_vegetation_mask_page_project";

        [RequiresUnreferencedCode("Writes the assets through the serializable registry.")]
        internal Bed()
        {
            // The instances' type, written and read back.
            VegetationPipeline.RegisterAll();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);

            string typeName = typeof(VegetationMaskAsset).FullName!;
            Group top = Project.SourceDb.RootGroup!;
            Instance? grass = top.CreateInstance("Grass", typeName);
            Instance? fresh = top.CreateInstance("Fresh", typeName);
            Instance? field = top.CreateInstance("Field", typeName);
            Assert.NotNull(grass);
            Assert.NotNull(fresh);
            Assert.NotNull(field);
            Grass = grass;
            Fresh = fresh;
            Field = field;

            VegetationMaskAsset mask = new VegetationMaskAsset
            {
                Width = 4,
                Height = 2,
                PlaneCount = 2,
            };

            Assert.True(Grass.WriteObject(mask).IsOk);
            Assert.True(Fresh.WriteObject(mask).IsOk);
            byte[] densities = new byte[16];
            for (int i = 0; i < 8; i++)
            {
                // Plane 2: a ramp; plane 1: nothing.
                densities[8 + i] = (byte)(i * 30);
            }

            densities[0] = 255;
            Assert.True(Grass.WriteData(VegetationMaskSource.DensityStream, densities).IsOk);

            Diligent.Imaging.Image picture = new Diligent.Imaging.Image(2, 1,
                PixelFormat.RGBA8);
            Span<byte> rgba = picture.PixelData;
            byte[] texels = [10, 20, 30, 40, 50, 60, 70, 80];
            for (int i = 0; i < 8; i++)
            {
                rgba[i] = texels[i];
            }

            string sources = Project.SourcesRoot();

            // There already, or made.
            _ = FileSystem.CreateDirectory(sources);
            Assert.True(ImageIO.SaveImage(picture, CorePath.Join(sources, "field.png"),
                ImageFileFormat.PNG).IsOk);
            VegetationMaskAsset imported = new VegetationMaskAsset
            {
                // The cook keeps this many of its channels.
                PlaneCount = 4,
            };

            imported.FileName.Set("field.png");
            Assert.True(Field.WriteObject(imported).IsOk);
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal Instance Grass { get; }

        internal Instance Fresh { get; }

        internal Instance Field { get; }

        /// The page over `instance`.
        [RequiresUnreferencedCode("The page reads the asset's fields by reflection.")]
        internal VegetationMaskPage Open(Instance instance) =>
            new VegetationMaskPage(Context, new AssetPageServices { LoadMarkup = LoadMarkup },
                instance);

        public void Dispose()
        {
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
