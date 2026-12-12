using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Engine.Render;
using Diligent.Geometry.Pipeline;
using Diligent.GUI;
using Diligent.VFS;
using Diligent.VG.SVG;
using Xunit;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Core.Tests;

/// Types to ask for icons: a category on the base, an icon on one derived type only.
///
/// THE BEEF MARKED THESE `[AlwaysInclude]`, so its linker kept their type data (the base link, the
/// attribute) for a reflective ask. Nothing is needed here: a C# type the test names is referenced,
/// and the reflection the icons do reads its metadata.
[Category("Visual Effects")]
public class IconBase
{
}

public sealed class IconLight : IconBase
{
}

/// No icon of its own: it takes its base's.
public sealed class IconSpot : IconBase
{
}

public sealed class IconBare
{
}

/// A component is a struct: its chain (ValueType, Object) has no icons, so it falls back.
[Category("Physics")]
public struct IconBareComponent
{
}

/// The editor's own files and type icons: EditorResources reads text fresh, keeps images and SVGs,
/// and on a change sets the old aside, says which files changed and runs what tracks them again;
/// EditorIcons finds a type's icon up its bases, else a generic one, and its tint from the nearest
/// category it declares.
public sealed class EditorResourcesTests
{
    private const string Square =
        "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 16 16\"><rect x=\"2\" y=\"2\" width=\"12\" height=\"12\"/></svg>";

    private const string Circle =
        "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 16 16\"><circle cx=\"8\" cy=\"8\" r=\"6\"/><circle cx=\"8\" cy=\"8\" r=\"2\"/></svg>";

    [Fact]
    public void TextIsReadFreshAChangedSvgIsSetAsideAndAChangeRunsWhatTracksIt()
    {
        string root = Scratch("scratch_editor_resources");
        try
        {
            Write(root, "Editor/editor.css", "a { color: red; }");
            Write(root, "Editor/Icons/save.svg", Square);
            EditorResources resources = new EditorResources(root);

            StringBuilder text = new StringBuilder();
            Assert.True(resources.LoadText("Editor/editor.css", text));
            Assert.Equal("a { color: red; }", text.ToString());
            SVGDocument? square = resources.LoadSvg("Editor/Icons/save.svg");
            Assert.NotNull(square);

            // Kept: the GUI borrows it.
            Assert.Same(square, resources.LoadSvg("Editor/Icons/save.svg"));
            Assert.True(resources.Exists("Editor/Icons/save.svg"));
            Assert.False(resources.Exists("Editor/Icons/none.svg"));

            int runs = 0;

            // Lives until the case ends.
            using Effect watch = new Effect(() =>
            {
                resources.TrackChanges();
                runs++;
            });
            Assert.Equal(1, runs);

            // Nothing changed yet.
            Assert.False(resources.Poll());

            // Different sizes, so the sweep sees the change whatever the clock's resolution.
            Write(root, "Editor/editor.css", "a { color: blue; text-align: center; }");
            Write(root, "Editor/Icons/save.svg", Circle);
            Assert.True(resources.Poll());
            Assert.Equal(2, runs);
            Assert.Equal(2, resources.LastChanged.Count);
            _ = text.Clear();
            Assert.True(resources.LoadText("Editor/editor.css", text));
            Assert.Equal("a { color: blue; text-align: center; }", text.ToString());
            SVGDocument? circle = resources.LoadSvg("Editor/Icons/save.svg");
            Assert.NotNull(circle);

            // Loaded anew; the old one is still alive for what draws it.
            Assert.NotSame(square, circle);

            // The circle's two shapes.
            Assert.Equal(2, circle.Elements.Count);

            // The set-aside square is still whole.
            Assert.Single(square.Elements);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(root);
        }
    }

    /// The editor watches its own folder: a sweep walks every file it watches, and the data root
    /// beside Editor/ holds the sample projects. A file there still loads; its change is not one.
    [Fact]
    public void OnlyTheWatchedFolderIsSweptForChanges()
    {
        string root = Scratch("scratch_editor_resources_watched");
        try
        {
            Write(root, "Editor/editor.css", "a { color: red; }");
            Write(root, "SampleProjects/Game/Content/level.scene", "one");
            EditorResources resources = new EditorResources(root, "Editor");

            Write(root, "SampleProjects/Game/Content/level.scene", "two, longer");
            Write(root, "SampleProjects/Game/Content/new.scene", "new");

            // Outside the watched folder.
            Assert.False(resources.Poll());
            StringBuilder text = new StringBuilder();
            Assert.True(resources.LoadText("SampleProjects/Game/Content/level.scene", text));
            Assert.Equal("two, longer", text.ToString());

            Write(root, "Editor/editor.css", "a { color: blue; text-align: center; }");
            Assert.True(resources.Poll());
            Assert.Single(resources.LastChanged);
            Assert.Equal("Editor/editor.css", resources.LastChanged[0]);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(root);
        }
    }

    [Fact]
    public void ATypeHasItsOwnIconTintedByTheNearestCategory()
    {
        EditorIcons icons = new EditorIcons(Over(
        [
            "Editor/Icons/Types/IconLight.svg",
            "Editor/Icons/Types/IconBase.svg",
            "Editor/Icons/Types/Component.svg",
        ]));

        TypeIcon light = icons.For(typeof(IconLight), "Component");
        Assert.Equal("Editor/Icons/Types/IconLight.svg", light.Source);

        // Its base's category.
        Assert.Equal("cat-visualeffects", light.Class);

        // Asked again, the same answer.
        Assert.Same(light, icons.For(typeof(IconLight), "Component"));
    }

    [Fact]
    public void ATypeWithoutAnIconTakesItsBases()
    {
        EditorIcons icons = new EditorIcons(Over(
        [
            "Editor/Icons/Types/IconLight.svg",
            "Editor/Icons/Types/IconBase.svg",
            "Editor/Icons/Types/Component.svg",
        ]));

        TypeIcon spot = icons.For(typeof(IconSpot), "Component");
        Assert.Equal("Editor/Icons/Types/IconBase.svg", spot.Source);
        Assert.Equal("cat-visualeffects", spot.Class);
    }

    [Fact]
    public void ATypeWithNoIconUpItsChainTakesTheGenericOne()
    {
        EditorIcons icons = new EditorIcons(Over(
        [
            "Editor/Icons/Types/IconLight.svg",
            "Editor/Icons/Types/IconBase.svg",
            "Editor/Icons/Types/Component.svg",
        ]));

        TypeIcon bare = icons.For(typeof(IconBare), "Component");

        // The fallback.
        Assert.Equal("Editor/Icons/Types/Component.svg", bare.Source);

        // No category: the plain icon colour.
        Assert.Equal(string.Empty, bare.Class);

        // No icon anywhere.
        Assert.Equal(string.Empty, icons.For(typeof(IconBare), "Asset").Source);

        TypeIcon component = icons.For(typeof(IconBareComponent), "Component");

        // A struct's chain has no icons.
        Assert.Equal("Editor/Icons/Types/Component.svg", component.Source);
        Assert.Equal("cat-physics", component.Class);
    }

    /// The import window lists a file by the asset type its importer names: found by that full name
    /// and given its icon as For gives it; a name no type has takes the generic one.
    [Fact]
    public void ATypeFoundByItsFullNameAndANameNoTypeHasTakesTheGenericOne()
    {
        EditorIcons icons = new EditorIcons(Over(
            ["Editor/Icons/Types/IconLight.svg", "Editor/Icons/Types/Asset.svg"]));

        TypeIcon named = icons.ForTypeName("Diligent.Editor.Core.Tests.IconLight", "Asset");
        Assert.Equal("Editor/Icons/Types/IconLight.svg", named.Source);

        // As For finds it, category and all.
        Assert.Equal("cat-visualeffects", named.Class);

        // Asked again, the same answer.
        Assert.Same(named, icons.ForTypeName("Diligent.Editor.Core.Tests.IconLight", "Asset"));

        // By the FULL name only.
        Assert.Equal("Editor/Icons/Types/Asset.svg", icons.ForTypeName("IconLight", "Asset").Source);
        Assert.Equal("Editor/Icons/Types/Asset.svg",
            icons.ForTypeName("No.Such.Type", "Asset").Source);

        // No icon anywhere.
        Assert.Equal(string.Empty, icons.ForTypeName("No.Such.Type", "Missing").Source);

        // No name: the generic one.
        Assert.Equal("Editor/Icons/Types/Asset.svg", icons.ForTypeName(string.Empty, "Asset").Source);
        icons.Forget();

        // Found again after a Forget.
        Assert.Equal("Editor/Icons/Types/Asset.svg",
            icons.ForTypeName("No.Such.Type", "Asset").Source);
    }

    [Fact]
    public void ACategoryIsAClassOfItsLettersAndDigits()
    {
        Assert.Equal("cat-rendering", EditorIcons.CategoryClass("Rendering"));
        Assert.Equal("cat-ui", EditorIcons.CategoryClass("UI"));
        Assert.Equal("cat-vectorgraphics", EditorIcons.CategoryClass("Vector Graphics"));
        Assert.Equal(string.Empty, EditorIcons.CategoryClass("--"));
    }

    /// The icons in Data/Editor/Icons/Types are named for the engine's own types: a component and an
    /// asset find theirs by name.
    [Fact]
    public void TheEnginesTypesFindTheirIconsInTheEditorsData()
    {
        string dataRoot = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, dataRoot);
        EditorIcons icons =
            new EditorIcons(path => FileSystem.FileExists(IoPath.Join(dataRoot, path)));

        TypeIcon light = icons.For(typeof(LightComponent), "Component");
        Assert.Equal("Editor/Icons/Types/LightComponent.svg", light.Source);
        Assert.Equal("cat-rendering", light.Class);

        TypeIcon mesh = icons.For(typeof(StaticMeshAsset), "Asset");
        Assert.Equal("Editor/Icons/Types/StaticMeshAsset.svg", mesh.Source);
    }

    private static string Scratch(string name)
    {
        string path = IoPath.Join(FileSystem.CurrentDirectory, name);
        _ = FileSystem.RemoveDirectoryRecursive(path);
        _ = FileSystem.CreateDirectory(path);
        return path;
    }

    /// Written through a mount, which makes the folders on the way.
    private static void Write(string root, string relative, string text)
    {
        NativeFileSystem fs = new NativeFileSystem(root);
        Assert.True(fs.Save(relative, Encoding.UTF8.GetBytes(text)).IsOk);
    }

    /// An icon predicate over a fixed set of paths.
    private static Func<string, bool> Over(List<string> there) => path => there.Contains(path);
}
