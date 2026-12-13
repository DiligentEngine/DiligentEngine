using System;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;

namespace Terrain;

/// The terrain editor's composition on the GUI: the scene view's brushes (sculpt, paint layers,
/// cut holes), their panels, the splatmap thumbnails and the Terrain asset page. Each
/// registration has its counterpart, which the terrain plugin's Editor part calls as it unloads.
public static class TerrainEditor
{
    private static TerrainViewportToolProvider? s_provider;

    /// The splatmap thumbnails while registered (the service's); null while not.
    private static SplatmapThumbnailGenerator? s_thumbnails;

    /// The terrain's part of the scene view: its brushes, their panels and the splatmap
    /// thumbnails. The brushes and panels are process wide.
    public static void RegisterSceneTools(EditorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        RegisterViewportTools();
        RegisterToolPanels();
        if ((context.Thumbnails != null) && (s_thumbnails == null))
        {
            s_thumbnails = new SplatmapThumbnailGenerator();
            context.Thumbnails.RegisterGenerator(s_thumbnails);
        }
    }

    /// Takes the scene view's part back: pages opened after offer no terrain brush, and
    /// splatmaps fall back to their icon.
    public static void UnregisterSceneTools(EditorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        UnregisterViewportTools();
        TerrainToolPanels.Unregister();
        if (s_thumbnails != null)
        {
            context.Thumbnails?.RemoveGenerator(s_thumbnails);
        }

        s_thumbnails = null;
    }

    /// The terrain page and the splatmap's import preview; a page asks `services` (borrowed:
    /// the editor's, or a test's, which outlives the context) for its services when it is made.
    /// The factory's key, for Unregister.
    public static ulong Register(EditorContext context, AssetPageServicesSource services)
    {
        ArgumentNullException.ThrowIfNull(context);

        ulong key = context.Pages.Register(new TerrainEditorPageFactory(services));
        ImageFilePreviewFactory.Register(context, typeof(SplatmapAsset));
        return key;
    }

    /// Removes the page factory `key` names and the splatmap's import preview.
    public static void Unregister(EditorContext context, ulong key)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.RemovePageFactory(key);
        context.ImportPreviews.Remove(typeof(SplatmapAsset));
    }

    /// The brushes into every viewport tool set, once for the process.
    public static void RegisterViewportTools()
    {
        s_provider ??= new TerrainViewportToolProvider();
        ViewportToolProviderRegistry.Register(s_provider);
    }

    /// Takes the brushes back: pages opened after offer none.
    public static void UnregisterViewportTools()
    {
        if (s_provider != null)
        {
            ViewportToolProviderRegistry.Unregister(s_provider);
        }
    }

    /// The brushes' panels, once for the process.
    public static void RegisterToolPanels() => TerrainToolPanels.Register();
}
