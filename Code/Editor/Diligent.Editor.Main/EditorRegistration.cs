using System;
using System.Diagnostics;
using Diligent.Core.Logging;
using Diligent.Editor.App;
using Diligent.Editor.Audio;
using Diligent.Editor.Core;
using Diligent.Editor.Fonts;
using Diligent.Editor.Generic;
using Diligent.Editor.Geometry;
using Diligent.Editor.GUI;
using Diligent.Editor.Heightfield;
using Diligent.Editor.Image;
using Diligent.Editor.Input;
using Diligent.Editor.Materials;
using Diligent.Editor.Physics;
using Diligent.Editor.Play;
using Diligent.Editor.Render;
using Diligent.Editor.Scene;
using Diligent.Editor.Shaders;
using Diligent.Editor.Spline;
using Diligent.Editor.Texture;
using Diligent.Engine.Render;
using Diligent.Pipeline.Registration;
using Diligent.Runtime.Client;
using Diligent.Editor.Animation;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Main;

/// The ASSEMBLY point: every per subsystem editor module is linked here and registered on the
/// app's context, since the editor core and app libraries never link the engine subsystems. Runs
/// once during the app's startup, against the embedded host so every page resolves to the runtime
/// context.
///
/// Each page library's Register is called here, and with them the thumbnail generators they fold in
/// (counted below).
public static class EditorRegistration
{
    /// The thumbnail generators the domains fold in: four drawn from an image (heightfield,
    /// texture, font, audio clip), seven staged in a scene (mesh, material, prefab, scene,
    /// skeleton, model manifest, collision shape). A plugin's come with it when a project enables
    /// it (the splat map's from the terrain plugin, the particle effect's from the particles one).
    private const int ThumbnailGenerators = 4;
    private const int SceneThumbnailGenerators = 7;

    /// `meshScenes`: plain meshes drawn from retained mesh scenes (false: --no-mesh-scene).
    ///
    /// THE SCRIPT PAGE IS GONE: the Beef also registered `ScriptEditor` here with the embedded
    /// runtime's script surface (the script asset's page, its API browser and its language
    /// service), and `Editor.Script` is dropped with the scripting. Everything else a domain
    /// registers is here, in the Beef's order.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The editor's pages read their assets by reflection; the editor is not trimmed.")]
    public static void RegisterEditors(EditorApplication app, IApplicationHost host,
        bool meshScenes = true)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(host);

        EditorContext context = app.Context;
        RenderSubsystem? render = host.Subsystems.GetSubsystem<RenderSubsystem>();

        // Every page's scenes and every Game tab draw through this one render subsystem.
        if ((render != null) && !meshScenes)
        {
            render.MeshScenes = false;
            GlobalLogger.Log(LogLevel.Information,
                $"Editor: mesh scenes off: plain meshes draw from extraction");
        }

        app.SetSceneRenderer(render);

        // The pipeline's composition root first: every asset and product type, which the creators
        // below enumerate.
        PipelineRegistration.RegisterPipelineTypes();

        // The scene editor: its pages, its actions, its MCP live tools, and its services (the
        // document types, the export's scene seams, a model import's prefab and scene).
        SceneEditor.Register(context, host, app);
        PhysicsSceneEditor.Register(); // the collider gizmos, the collision groups, physics' notes

        // Play in editor: the Game tabs (Play, Play New Instance), the game-audio preference, the
        // PIE tools.
        PlayInEditor.Register(context, host, app);

        // The scene view's tools by domain; the bar shows them in this order.
        SplineEditor.RegisterViewportTools();

        // The asset pages, each asking the application's one source for its services when it is
        // made; the fallback catches an asset with no page of its own, the bespoke ones win by
        // type.
        AssetPageServicesSource pageServices = app.PageServicesSource;
        ImageEditor.Register(context, pageServices);

        // And its thumbnails.
        HeightfieldEditor.Register(context, pageServices);
        TextureEditor.Register(context, pageServices);
        FontEditor.Register(context, pageServices);

        // Static and skinned.
        MeshEditor.Register(context, pageServices);
        CollisionShapeEditor.Register(context, pageServices);
        MaterialEditor.Register(context, pageServices);

        // Every profile asset.
        SettingsProfileEditor.Register(context, pageServices);

        // The clip and the cue, and the clip's thumbnails.
        AudioEditor.Register(context, pageServices);
        InputEditor.Register(context, pageServices);

        // A check's include path.
        ShaderEditor.Register(context, pageServices,
            CorePath.Join(app.DataRoot, "Engine/Shaders"));

        // The GUI's documents and sheets.
        GuiEditor.Register(context, pageServices);
        AnimationClipEditor.Register(context, pageServices);
        SkeletonEditor.Register(context, pageServices);
        AnimationGraphEditor.Register(context, pageServices);

        // THE MODEL FILE'S IMPORT PREVIEW comes with the mesh page here: MeshEditor.Register
        // registers it, where the Beef's mesh registration did the same.
        GenericAssetPageFactory.Register(context, pageServices);

        // The thumbnail generators' tripwire: each domain's registration above registers its
        // generators too; bump a count when a domain gains one, so one that stops registering
        // fails here rather than as icons where pictures were.
        Debug.Assert(context.Thumbnails != null, "the app made the thumbnail service");
        Debug.Assert(context.Thumbnails!.GeneratorCount == ThumbnailGenerators,
            "the image thumbnail generators");
        Debug.Assert(context.Thumbnails.SceneGeneratorCount == SceneThumbnailGenerators,
            "the scene thumbnail generators");

        // File > New: every pipeline domain's creators.
        PipelineRegistration.RegisterAllCreators(context.Creators);

        // The cook service routes through the same builder and importer sets the cook CLI has; the
        // importers are what a drop onto the editor and the MCP asset_import use.
        PipelineRegistration.RegisterAllBuilders(app.Builders, app.DataRoot);
        PipelineRegistration.RegisterAllImporters(context.Importers);
    }
}
