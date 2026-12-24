using System;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Runtime.Client;
using Diligent.Scenes.Resource;

namespace Diligent.Editor.Scene;

/// Opens a scene or prefab document in a SceneEditorPage: the same page, saving as the document it
/// opened.
public sealed class SceneEditorPageFactory : IEditorPageFactory
{
    private readonly Type m_type;

    /// Makes each page's services (its own).
    private readonly Func<SceneEditorPageServices> m_services;

    public SceneEditorPageFactory(Type type, Func<SceneEditorPageServices> services)
    {
        m_type = type;
        m_services = services;
    }

    public Type PrimaryType => m_type;

    /// The page reads its scene's components by reflection; a factory is reached through the
    /// registry's interface, which cannot carry the attribute.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches SceneEditorPage.SceneEditorPage, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new SceneEditorPage(context, m_services(), instance);
}

/// Wires the scene editor into the editor: its services (the document types, the export's scene
/// seams, a model import's prefab and scene), the thumbnail generators, the scene and prefab pages,
/// the inspector's extras for the engine's own components, the scene actions and the MCP live tools.
public static class SceneEditor
{
    /// `context`, `host` and `app` borrowed; they outlive the pages.
    [RequiresUnreferencedCode("Reaches SceneEditor.PageServices, which reflects; see open question 6.")]
    public static void Register(EditorContext context, IApplicationHost host,
        EditorApplication app)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(app);

        SceneServices.Register(context, host);

        // The pictures of meshes, materials, prefabs, scenes and effects: the generators queue,
        // the application's thumbnail stage renders.
        if (context.Thumbnails != null)
        {
            SceneThumbnailGenerators.Register(context.Thumbnails, context);
        }

        // The factories own one maker each.
        _ = context.Pages.Register(new SceneEditorPageFactory(typeof(SceneDocument),
            () => PageServices(host, app)));
        _ = context.Pages.Register(new SceneEditorPageFactory(typeof(PrefabDocument),
            () => PageServices(host, app)));

        // What the inspector shows under the engine's own components besides their rows.
        BuiltinInspectorExtras.Register();

        // The scene editor's actions: the Scene menu, the keys and the page's bar are served from
        // them; the palette and the MCP bridge read them.
        SceneActions.Register(context);

        // Its MCP tools, served by the editor's host over whichever scene page a call addresses.
        context.RegisterMcpToolContribution(server => SceneMcpTools.Register(server, context));
    }

    /// What a page asks of the editor, made for each page (the page's).
    [RequiresUnreferencedCode("Reaches EditorApplication.RefServices and EditorApplication.TypeIcons, which reflect; see open question 6.")]
    private static SceneEditorPageServices PageServices(IApplicationHost host,
        EditorApplication app)
    {
        EditorWindow window = app.Window;
        SceneEditorPageServices services = new SceneEditorPageServices
        {
            Host = host,
            Gui = window.Host,
            LoadMarkup = window.LoadMarkup,
            Refs = app.RefServices(),
            Icons = app.TypeIcons(),
            Pick = app.ShowPicker,
            CreateAsset = app.ShowCreateAsset,
        };

        // The page's run joins the game's runs.
        services.Runs = app.EmbeddedApplication?.Runs;
        return services;
    }
}
