using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Engine.Composition;
using Diligent.Engine.Scenes;
using Diligent.ModelImporter;
using Diligent.Runtime.Client;
using Diligent.Scenes.Pipeline;
using Diligent.Scenes.Resource;

namespace Diligent.Editor.Scene;

/// What the scene editor gives the editor besides its pages, none of it UI: the scene and prefab
/// document types; the export's seams (a scene's text source transcoded to the binary wire, the
/// assets a scene references for the export's closure); and a model import's prefab and scene,
/// generated once the import lands. Taken out of SceneEditor.Register as it was, so the export and
/// model imports worked while the page moved onto the GUI; SceneEditor.Register calls it beside the
/// pages.
public static class SceneServices
{
    /// Called by SceneEditor.Register beside the pages; `host` is kept by the import listener,
    /// which rebuilds the placed instances of a regenerated prefab in its scenes.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A scene's transcode and scan read its components by reflection; the editor is not trimmed.")]
    public static void Register(EditorContext context, IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(host);

        SceneResources.RegisterAll();
        SceneEditorSerializables.Register();

        // Export: a scene or prefab source transcoded to the binary wire, and the references a
        // scene holds.
        context.SceneStreamStager = (instance, outBytes) =>
        {
            if (!SceneExportSupport.IsSceneLike(instance))
            {
                return false;
            }

            IStream? stream = instance.ReadData(SceneExportSupport.SceneStream);
            if (stream == null)
            {
                return false;
            }

            try
            {
                using Diligent.Scenes.Scene scratch =
                    new Diligent.Scenes.Scene("__export_transcode");
                EngineSceneComposition.AddAllSceneManagers(scratch);
                bool isScene = AssetTypeNames.Matches(instance.TypeName, "SceneDocument");
                return SceneTranscode.ToBinary(stream, scratch, outBytes, isScene).IsOk;
            }
            finally
            {
                (stream as IDisposable)?.Dispose();
            }
        };

        context.SceneRefScanner = (instance, db, outResources, outPrefabs) =>
            SceneExportSupport.IsSceneLike(instance)
                && SceneExportSupport.ScanSceneReferences(instance, db, outResources, outPrefabs);

        // A model's prefab and scene, the pipeline's generation every host runs, then what only
        // the editor does with them.
        context.AddImportListener((instance, options) =>
        {
            if (!ModelPrefab.GenerateForImport(instance, options, out ModelPrefabResult prefab,
                out ModelPrefabResult scene))
            {
                return;
            }

            ModelImportOptions? modelOptions = options as ModelImportOptions;
            if ((modelOptions == null) || modelOptions.GeneratePrefab)
            {
                AfterPrefabGenerated(context, host, prefab);
            }

            if ((modelOptions != null) && modelOptions.GenerateScene)
            {
                AfterSceneGenerated(context, scene);
            }
        });
    }

    /// The model's prefab, and every placed instance of it rebuilt when it already existed.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A prefab's rebuild reads a scene by reflection; the editor is not trimmed.")]
    private static void AfterPrefabGenerated(EditorContext context, IApplicationHost host,
        ModelPrefabResult generated)
    {
        if (generated.Instance == null)
        {
            context.Notify(NoticeKind.Error, "Model prefab generation failed.");
            return;
        }

        if (generated.Regenerated)
        {
            IStream? payload = generated.Instance.ReadData("scene");
            if (payload != null)
            {
                List<byte> bytes = [];
                PrefabFlows.ReadAll(payload, bytes);
                (payload as IDisposable)?.Dispose();

                Guid prefabId = generated.Instance.Id;
                ScenePrefabs.PayloadResolver resolver =
                    SceneLoading.ProjectPrefabResolver(context);
                SceneSubsystem? scenes = host.Subsystems.GetSubsystem<SceneSubsystem>();
                scenes?.ForEachScene(scene =>
                {
                    uint rebuilt = PrefabRebuild.Rebuild(scene, prefabId, [.. bytes], resolver);
                    if ((rebuilt > 0) && (context.Resources != null))
                    {
                        SceneResolve.ResolveSceneResources(scene, context.Resources);
                    }
                });

                _ = context.NotifyAssetExternallyModified(prefabId);
            }
        }

        context.Notify(NoticeKind.Success, generated.Regenerated
            ? $"Prefab '{generated.Instance.Name}' regenerated (placed instances updated)."
            : $"Prefab '{generated.Instance.Name}' generated.");
    }

    private static void AfterSceneGenerated(EditorContext context, ModelPrefabResult generated)
    {
        if (generated.Instance == null)
        {
            context.Notify(NoticeKind.Error, "Model scene generation failed.");
            return;
        }

        if (generated.Regenerated)
        {
            _ = context.NotifyAssetExternallyModified(generated.Instance.Id);
        }

        context.Notify(NoticeKind.Success, generated.Regenerated
            ? $"Scene '{generated.Instance.Name}' regenerated."
            : $"Scene '{generated.Instance.Name}' generated.");
    }
}
