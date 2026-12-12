using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Engine.Scenes;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;

namespace Diligent.Editor.Scene;

// The scene page's prefab flows, which write assets and ask first before they change one: a prefab
// made from an entity and what is under it (under "Prefabs/", named after the entity, the original
// replaced by an instance of it, one undo group); an instance's state written back to its prefab and
// every instance in the open scenes rebuilt from it (one undo step; asked first, since the asset
// changes); an instance's overrides discarded (one undo step, asked first too: entities parented
// under it that are not the prefab's go); an instance spawned through the asset picker. And the
// prefab half of a save: what refuses it (a prefab has one root and never holds itself), and the
// other open scenes' instances rebuilt once it is saved. Out of the page's class as it was; the
// page's dialogs, its deferral and its picker come in as services.

/// What the flows ask of their page. The flows own the hooks; the rest is borrowed.
public sealed class PrefabFlowServices
{
    public EditorContext? Context;
    public SceneEditContext? Edit;

    /// The open scenes; null: this one alone.
    public SceneSubsystem? Scenes;

    /// The asset the page edits (it changes on Save As).
    public Func<Guid>? PageAsset;

    /// Asks `text` under `title`; `yes` runs when the user takes `verb`.
    public System.Action<string, string, string, System.Action>? Confirm;

    /// Runs `work` after the event that asked for it (a dialog's answer).
    public System.Action<System.Action>? Later;

    /// Opens the asset picker over `types`; `chosen` gets what is picked.
    public System.Action<string[], System.Action<Guid>>? PickAsset;
}

public sealed class PrefabFlows
{
    private readonly PrefabFlowServices m_services;

    public PrefabFlows(PrefabFlowServices services) => m_services = services;

    private EditorContext Context => m_services.Context!;

    private SceneEditContext Edit => m_services.Edit!;

    private Diligent.Scenes.Scene Scene => m_services.Edit!.Scene;

    private EditorProject? Project => m_services.Context?.Project;

    /// Why the scene, as the prefab `prefabId`, may not be saved; empty when it may.
    public static string SaveRefusal(Diligent.Scenes.Scene scene, Guid prefabId)
    {
        ArgumentNullException.ThrowIfNull(scene);

        int roots = 0;
        for (EntityHandle r = scene.FirstRoot; r.IsAssigned; r = scene.GetNextSibling(r))
        {
            roots++;
        }

        if (roots > 1)
        {
            return "A prefab needs exactly one root entity - parent everything under a single "
                + "root, then save.";
        }

        bool self = false;
        scene.ForEachPrefabInstance(state =>
        {
            if (state.PrefabId == prefabId)
            {
                self = true;
            }
        });

        return self
            ? "A prefab cannot contain an instance of itself - remove it, then save."
            : string.Empty;
    }

    /// The whole of a stream into a list.
    public static void ReadAll(IStream stream, List<byte> outBytes)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(outBytes);

        outBytes.Clear();

        int size = (int)stream.Size();
        if (size <= 0)
        {
            return;
        }

        byte[] buffer = new byte[size];
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        int read = stream.Read(buffer);
        outBytes.AddRange(new ReadOnlySpan<byte>(buffer, 0, System.Math.Max(read, 0)));
    }

    /// A prefab asset from `entityId` and everything under it, the entity replaced by an instance,
    /// as one undo step.
    [RequiresUnreferencedCode("A prefab's capture reads a scene's components by reflection.")]
    public void CreateFromEntity(Guid entityId)
    {
        EditorProject? project = Project;
        Diligent.Scenes.Scene scene = Scene;
        if (project == null)
        {
            return;
        }

        EntityHandle live = Edit.Resolve(entityId);
        if (!live.IsAssigned)
        {
            return;
        }

        MemoryStream payload = new MemoryStream();
        if (!PrefabCapture.Capture(scene, live, payload).IsOk)
        {
            Context.Notify(NoticeKind.Error, "Prefab capture failed.");
            return;
        }

        Group root = project.SourceDb.RootGroup;
        Group prefabs = root.GetGroup("Prefabs") ?? root.CreateGroup("Prefabs")!;
        string baseName = scene.GetEntityName(live);
        if (baseName.Length == 0)
        {
            baseName = "Prefab";
        }

        string name = prefabs.UniqueInstanceName(baseName);
        Instance? asset = prefabs.CreateInstance(name, typeof(PrefabDocument).FullName!);
        if (asset == null)
        {
            return;
        }

        PrefabDocument doc = new PrefabDocument
        {
            Name = name,
        };

        if (!asset.WriteObject(doc).IsOk
            || !asset.WriteData("scene", payload.Bytes, StreamEncoding.Text).IsOk)
        {
            Context.Notify(NoticeKind.Error, "Prefab asset write failed.");
            return;
        }

        List<byte> bytes = [.. payload.Bytes];
        Guid instanceRoot = Edit.ReplaceWithPrefabInstance(entityId, asset.Id, bytes);
        if (instanceRoot != Guid.Empty)
        {
            Context.Notify(NoticeKind.Success, $"Created prefab '{name}'.");
        }
    }

    /// Asks, then writes the instance at `rootId` back to its prefab.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A prefab's capture reads a scene by reflection; the editor is not trimmed.")]
    public void Apply(Guid rootId)
    {
        EditorProject? project = Project;
        Diligent.Scenes.Scene scene = Scene;
        PrefabInstanceState? state = scene.FindPrefabInstanceByRoot(rootId);
        if ((project == null) || (state == null) || (m_services.Confirm == null))
        {
            return;
        }

        Instance? asset = project.SourceDb.GetInstance(state.PrefabId);
        if (asset == null)
        {
            Context.Notify(NoticeKind.Warning, "The instance's prefab asset no longer exists.");
            return;
        }

        string text = $"Apply '{scene.GetEntityName(scene.FindEntity(rootId))}' to prefab "
            + $"'{asset.Name}'? The prefab asset is rewritten and every instance in open scenes "
            + "updates to match.";

        // Deferred: rebuilding instances destroys and respawns entities (and their rows), never in
        // the middle of the dialog's event.
        m_services.Confirm("Apply to Prefab", text, "Apply",
            () => Later(() => ApplyNow(rootId)));
    }

    /// The instance's current state becomes the template (source id keyed, so other instances'
    /// overrides stay valid), then every instance everywhere rebuilds from it, this one too. One
    /// undo step: Undo writes the prefab as it was, rebuilds the other scenes' instances from it and
    /// puts this scene back.
    [RequiresUnreferencedCode("A prefab's capture reads a scene's components by reflection.")]
    public void ApplyNow(Guid rootId)
    {
        EditorProject? project = Project;
        Diligent.Scenes.Scene scene = Scene;
        PrefabInstanceState? state = scene.FindPrefabInstanceByRoot(rootId);
        if ((project == null) || (state == null))
        {
            return;
        }

        Instance? asset = project.SourceDb.GetInstance(state.PrefabId);
        if (asset == null)
        {
            Context.Notify(NoticeKind.Warning, "The instance's prefab asset no longer exists.");
            return;
        }

        Guid prefabId = state.PrefabId;
        List<byte> before = [];
        IStream? stored = asset.ReadData("scene");
        if (stored != null)
        {
            ReadAll(stored, before);
            (stored as IDisposable)?.Dispose();
        }

        List<byte> after = [];
        MemoryStream payload = new MemoryStream();
        if (!PrefabApply.CaptureAsTemplate(scene, state, payload, Edit.PrefabResolver).IsOk)
        {
            Context.Notify(NoticeKind.Error, "Apply to Prefab failed.");
            return;
        }

        after.AddRange(payload.Bytes);

        bool applied = Edit.RunSnapshotCommand("prefab_apply",
            () =>
            {
                if (!WritePrefab(prefabId, after))
                {
                    return false;
                }

                RebuildInstances(prefabId, after, null);
                return true;
            },

            // Undo and Redo restore this scene from its snapshots; the other open scenes rebuild.
            () => RestorePrefab(prefabId, before),
            () => RestorePrefab(prefabId, after));

        if (!applied)
        {
            Context.Notify(NoticeKind.Error, "Apply to Prefab failed.");
            return;
        }

        Context.Notify(NoticeKind.Success, $"Applied to prefab '{asset.Name}'.");
    }

    /// Asks, then discards the instance's overrides.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A prefab's rebuild reads a scene by reflection; the editor is not trimmed.")]
    public void Revert(Guid rootId)
    {
        Diligent.Scenes.Scene scene = Scene;
        if ((Project == null) || (scene.FindPrefabInstanceByRoot(rootId) == null)
            || (m_services.Confirm == null))
        {
            return;
        }

        string text = $"Revert '{scene.GetEntityName(scene.FindEntity(rootId))}' to its prefab? "
            + "All overrides on this instance are discarded, and any non-prefab entities parented "
            + "under it are destroyed.";
        m_services.Confirm("Revert Instance", text, "Revert",
            () => Later(() => RevertNow(rootId)));
    }

    /// The instance respawned from the current template, its placement kept, as one undo step.
    [RequiresUnreferencedCode("A prefab's rebuild reads a scene's components by reflection.")]
    public void RevertNow(Guid rootId)
    {
        EditorProject? project = Project;
        Diligent.Scenes.Scene scene = Scene;
        PrefabInstanceState? state = scene.FindPrefabInstanceByRoot(rootId);
        if ((project == null) || (state == null))
        {
            return;
        }

        Instance? asset = project.SourceDb.GetInstance(state.PrefabId);
        IStream? payload = asset?.ReadData("scene");
        if (payload == null)
        {
            Context.Notify(NoticeKind.Warning, "The instance's prefab asset no longer exists.");
            return;
        }

        List<byte> bytes = [];
        ReadAll(payload, bytes);
        (payload as IDisposable)?.Dispose();

        bool reverted = Edit.RunSnapshotCommand("prefab_revert", () =>
        {
            if (!PrefabRebuild.Revert(scene, rootId, [.. bytes], Edit.PrefabResolver))
            {
                return false;
            }

            Edit.ResolveRestoredResources();
            return true;
        });

        if (reverted)
        {
            Context.Notify(NoticeKind.Info, "Instance reverted to its prefab.");
        }
    }

    /// An instance of the prefab the picker gives, under `parent` (nil: the scene's root).
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A prefab's spawn reads a scene by reflection; the editor is not trimmed.")]
    public void PickAndSpawn(Guid parent)
    {
        if ((Project == null) || (m_services.PickAsset == null))
        {
            return;
        }

        m_services.PickAsset(["PrefabDocument"], picked => _ = Spawn(picked, parent));
    }

    /// An instance of prefab `prefabId` under `parent`; false, said, when it cannot be.
    [RequiresUnreferencedCode("A prefab's spawn reads a scene's components by reflection.")]
    public bool Spawn(Guid prefabId, Guid parent)
    {
        EditorProject? project = Project;
        if ((prefabId == Guid.Empty) || (project == null))
        {
            return false;
        }

        if ((m_services.PageAsset != null) && (prefabId == m_services.PageAsset()))
        {
            Context.Notify(NoticeKind.Warning, "A prefab cannot contain an instance of itself.");
            return false;
        }

        Instance? prefab = project.SourceDb.GetInstance(prefabId);
        IStream? payload = prefab?.ReadData("scene");
        if (payload == null)
        {
            Context.Notify(NoticeKind.Warning,
                "Prefab has no content yet (save it once first).");
            return false;
        }

        List<byte> bytes = [];
        ReadAll(payload, bytes);
        (payload as IDisposable)?.Dispose();
        return Edit.SpawnPrefabInstance(prefabId, bytes, parent) != Guid.Empty;
    }

    /// The prefab `asset` was saved: its instances in every other open scene rebuild, their
    /// overrides kept (captured, respawned, applied again).
    [RequiresUnreferencedCode("A prefab's rebuild reads a scene's components by reflection.")]
    public void RebuildOtherInstances(Instance asset)
    {
        ArgumentNullException.ThrowIfNull(asset);

        IStream? payload = asset.ReadData("scene");
        if (payload == null)
        {
            return;
        }

        List<byte> bytes = [];
        ReadAll(payload, bytes);
        (payload as IDisposable)?.Dispose();
        RebuildInstances(asset.Id, bytes, Scene);
    }

    /// The prefab's template written as `payload`; false, said, when it could not be. An open page
    /// on the prefab itself shows the template (plain entities, not an instance): the rebuild cannot
    /// reach it, so it is told to refresh.
    private bool WritePrefab(Guid prefabId, List<byte> payload)
    {
        EditorProject? project = Project;
        Instance? asset = project?.SourceDb.GetInstance(prefabId);
        if ((asset == null) || !asset.WriteData("scene", [.. payload], StreamEncoding.Text).IsOk)
        {
            Context.Notify(NoticeKind.Error, "The prefab asset could not be written.");
            return false;
        }

        _ = Context.NotifyAssetExternallyModified(prefabId);
        return true;
    }

    /// An Apply undone or redone: the prefab written as `payload`, and the instances of the other
    /// open scenes rebuilt from it (this scene's own come back with its snapshot).
    [RequiresUnreferencedCode("A prefab's rebuild reads a scene's components by reflection.")]
    private void RestorePrefab(Guid prefabId, List<byte> payload)
    {
        if (WritePrefab(prefabId, payload))
        {
            RebuildInstances(prefabId, payload, Scene);
        }
    }

    /// Runs `work` after the event that asked for it, or now with no page to defer to.
    private void Later(System.Action work)
    {
        if (m_services.Later != null)
        {
            m_services.Later(work);
            return;
        }

        work();
    }

    /// Every open scene's instances of `prefabId` from `payload`, but `skip`'s.
    [RequiresUnreferencedCode("A prefab's rebuild reads a scene's components by reflection.")]
    private void RebuildInstances(Guid prefabId, List<byte> payload,
        Diligent.Scenes.Scene? skip)
    {
        EditorContext context = Context;
        ScenePrefabs.PayloadResolver? resolver = Edit.PrefabResolver;

        void Rebuild(Diligent.Scenes.Scene scene)
        {
            if (scene == skip)
            {
                return;
            }

            uint rebuilt = PrefabRebuild.Rebuild(scene, prefabId, [.. payload], resolver);
            if ((rebuilt > 0) && (context.Resources != null))
            {
                using AsyncBindScope async = new AsyncBindScope(context.Resources);
                SceneResolve.ResolveSceneResources(scene, context.Resources);
            }
        }

        if (m_services.Scenes != null)
        {
            m_services.Scenes.ForEachScene(Rebuild);
        }
        else
        {
            Rebuild(Scene);
        }
    }
}
