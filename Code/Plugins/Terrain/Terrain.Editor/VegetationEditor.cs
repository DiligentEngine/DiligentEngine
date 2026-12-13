using System;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;

namespace Terrain;

/// The vegetation editor's composition: the scene view's brushes (paint vegetation, paint
/// props) and their panels, process wide, and the vegetation mask's page. Each registration has
/// its counterpart, which the terrain plugin's Editor part calls as it unloads.
public static class VegetationEditor
{
    private static VegetationViewportToolProvider? s_provider;

    /// The vegetation mask page and the mask's import preview; a page asks `services`
    /// (borrowed: the editor's, or a test's, which outlives the context) for its services when
    /// it is made. The factory's key, for Unregister.
    public static ulong Register(EditorContext context, AssetPageServicesSource services)
    {
        ArgumentNullException.ThrowIfNull(context);

        ulong key = context.Pages.Register(new VegetationMaskPageFactory(services));
        ImageFilePreviewFactory.Register(context, typeof(VegetationMaskAsset));
        return key;
    }

    /// Removes the page factory `key` names and the mask's import preview.
    public static void Unregister(EditorContext context, ulong key)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.RemovePageFactory(key);
        context.ImportPreviews.Remove(typeof(VegetationMaskAsset));
    }

    /// The brushes' panels, once for the process.
    public static void RegisterToolPanels() => VegetationToolPanels.Register();

    /// Takes the brushes' panels back.
    public static void UnregisterToolPanels() => VegetationToolPanels.Unregister();

    /// Both brushes into every viewport tool set, once for the process.
    public static void RegisterViewportTools()
    {
        s_provider ??= new VegetationViewportToolProvider();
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
}
