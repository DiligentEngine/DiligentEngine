using System;
using Diligent.Animation.Pipeline;
using Diligent.Animation.Resource;
using Diligent.Audio.Pipeline;
using Diligent.Audio.Resource;
using Diligent.Behavior.Pipeline;
using Diligent.Behavior.Resource;
using Diligent.Content;
using Diligent.Core.Reflection;
using Diligent.Engine.Animation;
using Diligent.Engine.Audio;
using Diligent.Engine.Render;
using Diligent.Fonts.Pipeline;
using Diligent.Fonts.Resource;
using Diligent.Geometry;
using Diligent.Geometry.Pipeline;
using Diligent.GUI.Pipeline;
using Diligent.GUI.Resources;
using Diligent.Heightfield.Pipeline;
using Diligent.Heightfield.Resource;
using Diligent.Imaging.Resource;
using Diligent.Imaging.Pipeline;
using Diligent.Input.Pipeline;
using Diligent.Input.Resource;
using Diligent.Materials.Pipeline;
using Diligent.Materials.Resource;
using Diligent.ModelImporter;
using Diligent.Models.Resource;
using Diligent.Physics.Pipeline;
using Diligent.Physics.Resource;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.PropertyAnimation.Pipeline;
using Diligent.PropertyAnimation.Resource;
using Diligent.Render.Pipeline;
using Diligent.Scenes.Pipeline;
using Diligent.Scenes.Resource;
using Diligent.Sequencing.Pipeline;
using Diligent.Sequencing.Resource;
using Diligent.Shaders.Pipeline;
using Diligent.Shaders.Resource;
using Diligent.Textures.Pipeline;
using Diligent.Textures.Resource;
using Diligent.VG.Pipeline;
using Diligent.VG.Resource;

namespace Diligent.Pipeline.Registration;

/// The pipeline's COMPOSITION ROOT as a library.
///
/// Every host that cooks or imports, the cooker, the export packager, the editor, the headless MCP
/// server, needs the SAME set of builders, importers and type registrations. Restating that set in
/// each host's main duplicates it verbatim, and a builder added to two of three copies is a silent
/// gap: the cook works in the editor and is missing from the export. This library links every
/// pipeline module, which is its whole job and the deliberate fan in point, and the hosts call its
/// entry points instead of keeping a list.
///
/// The counts are tripwires the tests assert against: a new builder or importer bumps the matching
/// constant DELIBERATELY, and a lost registration then fails the test loudly.
///
/// THE SCRIPT HALF IS GONE, by the port's own decision: the host language IS the script language,
/// so there is no script surface to populate, no per language cook to stand up and no script asset
/// to build or import. The Beef's `RegisterPipelineTypes` ended by making a `ScriptSurface` and
/// publishing it to the language cooks, and `Teardown` released it; neither exists here, and the
/// three script builders, the two script importers and the script creators are not registered
/// because the modules that held them are not ported.
public static class PipelineRegistration
{
    /// The GUI's asset kinds: a document and a style sheet (Diligent.GUI.Pipeline).
    public const int GuiAssetKinds = 2;

    /// 26 and the GUI's two, the behaviour class builder joining with its cook. The Beef had
    /// 28 + the GUI's: its three script builders (a script assembly, a script class and a
    /// native behavior) go with the scripting, and a behaviour class takes the place of
    /// one of them.
    public const int BuilderCount = 26 + GuiAssetKinds;

    /// The Beef had 11: the script file and script assembly importers go with the scripting.
    public const int ImporterCount = 9;

    /// The creators every build has: 28 and the GUI's two, the behaviour class
    /// joining when its cook landed, the materials domain contributing one
    /// per built-in shading rather than one creator. The Beef had 28 + the GUI's, plus three per
    /// script language and a project creator for each whose classes build together; the script
    /// creators go with the scripting, and so does the count that depended on how many languages
    /// were loaded.
    public const int CreatorCount = 28 + GuiAssetKinds;

    /// Registers every asset, product and resource type into the global serializable registry. A
    /// headless cook needs these because reading constructs a cooked product BY TYPE NAME. Once at
    /// startup, before a cook is planned. Touches no BuilderRegistry, which is RegisterAllBuilders,
    /// and registers nothing editor only, which stays host side.
    public static void RegisterPipelineTypes()
    {
        // The resource tier: every product a cooked file names.
        AnimationResources.RegisterAll();
        AudioResources.RegisterAll();
        BehaviorResources.RegisterAll();
        BehaviorPipeline.RegisterAll();
        FontResources.RegisterAll();
        GeometryResources.RegisterAll();
        HeightfieldResources.RegisterAll();
        ImageResources.RegisterAll();
        InputResources.RegisterAll();
        MaterialResources.RegisterAll();
        ModelResources.RegisterAll();
        PhysicsResources.RegisterAll();
        PropertyAnimationResources.RegisterAll();
        SequenceResources.RegisterAll();
        RenderProfileResources.RegisterAll();
        RenderSequenceTracks.Register();
        AnimationSequenceTracks.Register();
        AudioSequenceTracks.Register();
        SceneResources.RegisterAll();
        ShaderResources.RegisterAll();
        TextureResources.RegisterAll();
        VGResources.RegisterAll();
        GuiResources.RegisterAll();

        // The pipeline tier: every asset a source file is.
        AnimationPipeline.RegisterAll();
        AudioPipeline.RegisterAll();
        FontsPipeline.RegisterAll();
        GeometryPipeline.RegisterAll();
        HeightfieldPipeline.RegisterAll();
        ImagePipeline.RegisterAll();
        InputPipeline.RegisterAll();
        MaterialsPipeline.RegisterAll();
        ModelImporterPipeline.RegisterAll();
        PhysicsPipeline.RegisterAll();
        PropertyAnimationPipeline.RegisterAll();
        SequencePipeline.RegisterAll();
        RenderPipeline.RegisterAll();
        ShadersPipeline.RegisterAll();
        TexturePipeline.RegisterAll();
        VGPipeline.RegisterAll();
        GuiPipeline.RegisterAll();
    }

    /// Registers the pipeline's REFLECT CATALOGS, which describe the authored types an agent
    /// edits: the asset envelope itself, the import options base, the model, texture and audio
    /// import options, and the collision settings physics adds to a model import.
    ///
    /// SEPARATE FROM RegisterPipelineTypes on purpose, though both are composition. That one
    /// fills the serializable registry, without which a cooked file cannot be READ; this one
    /// fills a type catalog, without which a tool cannot SAY WHAT A TYPE IS. A cook needs the
    /// first and not the second, and a host serving the reflection tools needs both.
    ///
    /// The engine's own catalogs ride on the domains (EngineComposition); these six projects
    /// are pipeline libraries with no domain, so the pipeline's composition root answers for
    /// them, as it does for their builders and importers.
    public static void RegisterReflectionCatalogs(TypeCatalog? catalog = null)
    {
        PipelineCoreReflection.RegisterAll(catalog);
        PipelineImporterReflection.RegisterAll(catalog);
        ModelImporterReflection.RegisterAll(catalog);
        TexturePipelineReflection.RegisterAll(catalog);
        AudioPipelineReflection.RegisterAll(catalog);
        PhysicsPipelineReflection.RegisterAll(catalog);
    }

    /// Fills `registry` with every asset builder the engine ships. Independent of
    /// RegisterPipelineTypes, though a cook needs both. `dataRoot` is the engine's data root: a
    /// custom shader's cook compiles against its shader library (`Shaders/`).
    public static void RegisterAllBuilders(BuilderRegistry registry, string dataRoot)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _ = registry.Register(new TextureAssetBuilder());
        _ = registry.Register(new RenderTextureAssetBuilder());
        _ = registry.Register(new FontAssetBuilder());
        _ = registry.Register(new ImageAssetBuilder());
        _ = registry.Register(new HeightfieldAssetBuilder());
        _ = registry.Register(new StaticMeshAssetBuilder());
        _ = registry.Register(new SkinnedMeshAssetBuilder());
        _ = registry.Register(new SkeletonAssetBuilder());
        _ = registry.Register(new AnimationClipAssetBuilder());
        _ = registry.Register(new AnimationGraphAssetBuilder());
        _ = registry.Register(new PropertyAnimationClipAssetBuilder());
        _ = registry.Register(new SequenceAssetBuilder());
        _ = registry.Register(new MaterialAssetBuilder());
        _ = registry.Register(new ShaderAssetBuilder(dataRoot));
        _ = registry.Register(new InputMapAssetBuilder());
        _ = registry.Register(new ModelManifestAssetBuilder());
        // The collision cook asks the project's physics backend; Jolt is the engine's own.
        Diligent.Physics.JoltPhysics.Register();
        _ = registry.Register(new CollisionShapeAssetBuilder());
        _ = registry.Register(new PhysicalMaterialAssetBuilder());
        _ = registry.Register(new EnvironmentProfileAssetBuilder());
        _ = registry.Register(new PostProcessProfileAssetBuilder());
        _ = registry.Register(new RenderQualityAssetBuilder());
        _ = registry.Register(new VectorImageAssetBuilder());
        _ = registry.Register(new GuiDocumentAssetBuilder());
        _ = registry.Register(new GuiStyleSheetAssetBuilder());
        _ = registry.Register(new AudioClipAssetBuilder());
        _ = registry.Register(new AudioBusLayoutAssetBuilder());
        _ = registry.Register(new SoundCueAssetBuilder());

        // The behaviour class cook: a game's own C# project built, described and written
        // as the class an entity's slot names (decision 34's third part).
        _ = registry.Register(new BehaviorClassAssetBuilder());
    }

    /// What the pipeline makes once an import has landed, beyond what the importer itself made: a
    /// model's prefab (and its scene, when asked). A host without the editor's import listeners
    /// (the stdio MCP host) runs this after every import so a model gets the same assets there as
    /// in the editor, whose scene module runs the same generation.
    public static void AfterImport(Instance? primary, ImportOptions? options) =>
        _ = ModelPrefab.GenerateForImport(primary, options, out _, out _);

    /// Fills `registry` with every New Asset creator the engine ships, each pipeline domain its
    /// own. Registration order is the menus' order: the uncategorised items first, then each
    /// category's in turn.
    public static void RegisterAllCreators(AssetCreatorRegistry registry)
    {
        SceneCreators.Register(registry);
        InputCreators.Register(registry);
        MaterialCreators.Register(registry);
        AnimationCreators.Register(registry);
        PropertyAnimationCreators.Register(registry);
        SequenceCreators.Register(registry);
        GeometryCreators.Register(registry);
        PhysicsCreators.Register(registry);
        RenderCreators.Register(registry);
        AudioCreators.Register(registry);
        GuiCreators.Register(registry);
        ShaderCreators.Register(registry);
        HeightfieldCreators.Register(registry);
        TextureCreators.Register(registry);
        BehaviorCreators.Register(registry);
    }

    /// Fills `registry` with every OS file importer the engine ships, the drag and drop and MCP
    /// import surface.
    public static void RegisterAllImporters(ImporterRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _ = registry.Register(new TextureFileImporter());
        _ = registry.Register(new ModelFileImporter());
        _ = registry.Register(new VectorImageFileImporter());
        _ = registry.Register(new GuiFileImporter());
        _ = registry.Register(new ShaderFileImporter());
        _ = registry.Register(new AudioFileImporter());
        _ = registry.Register(new FontAssetImporter());
        _ = registry.Register(new ImageFileImporter());
        _ = registry.Register(new HeightfieldFileImporter());

        // What physics adds to a model's import: its collision shapes and their colliders.
        PhysicsModelContributors.Register();
    }
}
