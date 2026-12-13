using System;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;
using Xunit;

namespace Terrain.Tests;

/// What the terrain plugin's Editor part registers, and the counterpart that takes each back as
/// the plugin unloads: the brushes, their panels, the splatmap thumbnails, the pages and the
/// import previews.
public class TerrainEditorRegistrationTests
{
    private static readonly string[] BrushIds =
    [
        "terrain.sculpt", "terrain.splat", "terrain.hole", "vegetation.paint",
        "vegetation.scatter",
    ];

    /// The scene view's terrain and vegetation brushes, their panels and the splatmap thumbnails
    /// go as the plugin unloads, and come back as it loads again.
    [Fact]
    public void TheSceneToolsGoAndComeBack()
    {
        EditorContext context = new EditorContext();
        ThumbnailService thumbnails = new ThumbnailService();
        context.Thumbnails = thumbnails;
        try
        {
            ViewportToolPanelRegistry panels = ViewportToolPanelRegistry.Global;

            // From nothing of the plugin's (another test may have left its brushes registered).
            TerrainEditor.UnregisterSceneTools(context);
            VegetationEditor.UnregisterViewportTools();
            VegetationEditor.UnregisterToolPanels();
            int providers = ViewportToolProviderRegistry.Count;

            TerrainEditor.RegisterSceneTools(context);
            VegetationEditor.RegisterViewportTools();
            VegetationEditor.RegisterToolPanels();
            Assert.Equal(providers + 2, ViewportToolProviderRegistry.Count);
            Assert.Equal(1, thumbnails.GeneratorCount);
            foreach (string id in BrushIds)
            {
                Assert.NotNull(panels.FindByToolId(id));
            }

            VegetationEditor.UnregisterToolPanels();
            VegetationEditor.UnregisterViewportTools();
            TerrainEditor.UnregisterSceneTools(context);
            Assert.Equal(providers, ViewportToolProviderRegistry.Count);
            Assert.Equal(0, thumbnails.GeneratorCount);
            foreach (string id in BrushIds)
            {
                Assert.Null(panels.FindByToolId(id));
            }

            // Loading again restores them.
            TerrainEditor.RegisterSceneTools(context);
            VegetationEditor.RegisterViewportTools();
            VegetationEditor.RegisterToolPanels();
            Assert.Equal(providers + 2, ViewportToolProviderRegistry.Count);
            Assert.NotNull(panels.FindByToolId("terrain.sculpt"));
            Assert.NotNull(panels.FindByToolId("vegetation.paint"));

            // The service is this test's.
            TerrainEditor.UnregisterSceneTools(context);
            TerrainEditor.RegisterViewportTools();
            TerrainEditor.RegisterToolPanels();
        }
        finally
        {
            context.Thumbnails = null;
        }
    }

    /// The Terrain and Vegetation Mask pages and the splatmap's and mask's import previews go by
    /// the keys their registration answered.
    [Fact]
    public void ThePagesAndPreviewsGoByTheirKeys()
    {
        EditorContext context = new EditorContext();
        AssetPageServicesSource services = new AssetPageServicesSource();
        ulong terrain = TerrainEditor.Register(context, services);
        ulong mask = VegetationEditor.Register(context, services);
        Assert.NotEqual(0u, terrain);
        Assert.NotEqual(0u, mask);
        Assert.NotEqual(mask, terrain);
        Assert.NotNull(context.Pages.FindFactory(typeof(TerrainAsset)));
        Assert.NotNull(context.Pages.FindFactory(typeof(VegetationMaskAsset)));
        Assert.True(PreviewFor(context, typeof(SplatmapAsset)));
        Assert.True(PreviewFor(context, typeof(VegetationMaskAsset)));

        VegetationEditor.Unregister(context, mask);
        Assert.Null(context.Pages.FindFactory(typeof(VegetationMaskAsset)));
        Assert.False(PreviewFor(context, typeof(VegetationMaskAsset)));
        Assert.NotNull(context.Pages.FindFactory(typeof(TerrainAsset)));
        Assert.True(PreviewFor(context, typeof(SplatmapAsset)));

        TerrainEditor.Unregister(context, terrain);
        Assert.Null(context.Pages.FindFactory(typeof(TerrainAsset)));
        Assert.False(PreviewFor(context, typeof(SplatmapAsset)));
    }

    private static bool PreviewFor(EditorContext context, Type type)
    {
        IImportPreviewFactory? found = context.ImportPreviews.Find(type);
        return (found != null) && (found.AssetType == type);
    }
}
