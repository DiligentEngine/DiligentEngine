using System;
using Diligent.Content;
using Diligent.Core.Logging;
using Diligent.Core;
using Diligent.Fonts.Pipeline;
using Diligent.Geometry;
using Diligent.Geometry.Pipeline;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Render.Pipeline;
using Diligent.Textures.Pipeline;
using Diligent.VFS;

namespace Diligent.Editor.Project;

/// The starter content a new project is seeded with: the one function both the editor's New Project
/// and the MCP project_create run. A project made over MCP had none, so its exported game showed no
/// text: the engine's built-in font is not in a dist. And the content an older project gains on its
/// upgrade: its first quality level.
public static class ProjectSeed
{
    /// A project saved before the quality levels (manifest version 10 or before) carried its scene
    /// pass's MSAA count, a quality level's now. Writes the project's first level, Quality/Default,
    /// at that count with every effect at High, lists it as the default and saves the manifest. The
    /// antialiasing a scene or profile asked for is not carried over: their loads say which asked
    /// for one, for the level to take it.
    public static void UpgradeToQualityLevels(EditorProject project, uint msaaSamples)
    {
        ArgumentNullException.ThrowIfNull(project);
        string typeName = typeof(RenderQualityAsset).FullName!;
        Group? group = GroupNamed(project.SourceDb.RootGroup, "Quality");
        Instance? instance = group?.GetInstance("Default") ?? group?.CreateInstance("Default", typeName);
        RenderQualityAsset asset = new RenderQualityAsset();
        asset.Values.Label = "Default";
        asset.Values.MsaaSamples = msaaSamples;
        if ((instance == null) || (instance.TypeName != typeName)
            || instance.WriteObject(asset).IsError)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Project: the upgrade to quality levels could not write Quality/Default: the project runs at the engine's own highest level until it lists one");
            return;
        }

        project.Settings.QualityLevelIds.Add(instance.Id);
        project.Settings.DefaultQualityId = instance.Id;
        if (project.SaveSettings().IsError)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Project: the upgrade to quality levels wrote Quality/Default but not the manifest");
            return;
        }

        GlobalLogger.Log(LogLevel.Information,
            $"Project: upgraded to quality levels: Quality/Default at {msaaSamples}x MSAA is the game's level; antialiasing is the level's now, so give it the one the scenes asked for (their loads say which)");
    }

    /// Seeds `project` from the engine data root's Assets/: Roboto as a distance-field font set as
    /// the default UI font, a 1K sky (CC0) as the default sky, and every primitive (the cube,
    /// sphere, plane, cylinder, cone and torus). The settings are the caller's to save.
    public static void SeedStarterContent(EditorProject project, string dataRoot)
    {
        ArgumentNullException.ThrowIfNull(project);
        Group? root = project.SourceDb.RootGroup;
        ImportContext importContext = new ImportContext(project.SourcesRoot())
        {
            CodeRoot = project.CodeRoot(),
        };

        // The UI font, the one a shipped game binds. A distance-field font, so a 72 px title and a
        // 14 px caption both draw clean from its one bake.
        {
            string source = DataRoot.DataPath(dataRoot, "Engine/Fonts/roboto/Roboto-Regular.ttf");

            // In the group it is added to.
            importContext.Folder = "Fonts";
            Result<string> copied = ImportPaths.CopyIntoSources(importContext, source);
            if (copied.TryGetValue(out string? copiedName) && (copiedName != null))
            {
                Instance? instance = GroupNamed(root, "Fonts")
                    ?.CreateInstance("Roboto", typeof(FontAsset).FullName!);
                if (instance != null)
                {
                    FontAsset asset = new FontAsset
                    {
                        Family = "Roboto",
                        Mode = FontBakeMode.DistanceField,
                    };
                    asset.FileName.Set(copiedName);
                    if (instance.WriteObject(asset).IsOk)
                    {
                        project.Settings.DefaultUiFontId = instance.Id;
                    }
                }
            }
            else
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Editor: starter font missing ({source}), the new project has no default UI font");
            }
        }

        // The default sky: Kloofendal 48d Partly Cloudy (Pure Sky) at 1K, CC0 (its licence beside
        // it), an equirectangular skybox texture. A 1024 x 512 HDR of 1.4 MB: the 4096 x 2048 one
        // (10 MB, nearly 3 s to cook) was more than a starting sky needs.
        {
            string source = DataRoot.DataPath(dataRoot,
                "Templates/kloofendal_48d_partly_cloudy_puresky/kloofendal_48d_partly_cloudy_puresky_1k.hdr");

            // In the group it is added to.
            importContext.Folder = "Environment";
            Result<string> copied = ImportPaths.CopyIntoSources(importContext, source);
            if (copied.TryGetValue(out string? copiedName) && (copiedName != null))
            {
                Instance? instance = GroupNamed(root, "Environment")
                    ?.CreateInstance("Sky", typeof(TextureAsset).FullName!);
                if (instance != null)
                {
                    TextureAsset asset = new TextureAsset();
                    asset.FileName.Set(copiedName);
                    asset.SetupForEquirectangularSkybox();
                    _ = instance.WriteObject(asset);
                }
            }
        }

        Group? meshes = new AssetCreationContext(null, root, string.Empty).TargetOr("Meshes");
        _ = GeometryCreators.CreatePrimitive(meshes, "Cube", Primitives.Cube());
        _ = GeometryCreators.CreatePrimitive(meshes, "Sphere", Primitives.Sphere());
        _ = GeometryCreators.CreatePrimitive(meshes, "Plane", Primitives.Plane());
        _ = GeometryCreators.CreatePrimitive(meshes, "Cylinder", Primitives.Cylinder());
        _ = GeometryCreators.CreatePrimitive(meshes, "Cone", Primitives.Cone());
        _ = GeometryCreators.CreatePrimitive(meshes, "Torus", Primitives.Torus());
        GlobalLogger.Log(LogLevel.Information,
            $"Editor: starter content seeded (font/sky/primitives)");
    }

    /// The group `name` under `root`, made if absent.
    private static Group? GroupNamed(Group? root, string name) =>
        root?.GetGroup(name) ?? root?.CreateGroup(name);
}
