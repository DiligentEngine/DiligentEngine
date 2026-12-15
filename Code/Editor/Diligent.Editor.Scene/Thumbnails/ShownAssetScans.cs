using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Engine.Render;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using static Diligent.Core.Hashing;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// The assets a scene's or a prefab's thumbnail shows, as the export's reference scan finds them
/// (the document loaded into a scratch scene, its prefabs spawned, nothing bound or built),
/// remembered per document version, since a scan loads the whole document. One per generator.
public sealed class ShownAssetScans
{
    private sealed class Scan
    {
        /// The document's hash when it was scanned.
        public ulong Document;

        public List<Guid> Assets = [];
    }

    private readonly Dictionary<Guid, Scan> m_scans = [];

    /// Appends what `instance` shows to `outIds`, scanning it again only when it changed. With no
    /// project or no scanner wired, it shows nothing.
    [RequiresUnreferencedCode("The reference scan reads a document's components by reflection.")]
    public void Collect(EditorContext? context, Instance instance, List<Guid> outIds)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(outIds);

        ulong document = ThumbnailStaging.DocumentHash(instance);
        if (!m_scans.TryGetValue(instance.Id, out Scan? known) || (known.Document != document))
        {
            if (known == null)
            {
                known = new Scan();
                m_scans[instance.Id] = known;
            }

            known.Document = document;
            known.Assets.Clear();
            if ((context?.Project != null) && (context.SceneRefScanner != null))
            {
                // Their contents are spawned into the scan already.
                List<Guid> prefabs = [];
                _ = context.SceneRefScanner(instance, context.Project.SourceDb, known.Assets,
                    prefabs);
            }
        }

        outIds.AddRange(known.Assets);
    }

    /// Whether the thumbnail waits for the cook: those of what it shows the cook has not made yet
    /// (none while a cook runs, which settles them) are asked for, since a thumbnail drawn now
    /// would miss them and stay so; it is drawn when the cook finishes.
    [RequiresUnreferencedCode("The reference scan reads a document's components by reflection.")]
    public bool WaitForUncooked(EditorContext? context, Instance instance)
    {
        if (context == null)
        {
            return false;
        }

        List<Guid> shown = [];
        Collect(context, instance, shown);

        List<Guid> waiting = [];
        foreach (Guid id in shown)
        {
            if (context.WaitsForCook(id))
            {
                waiting.Add(id);
            }
        }

        if (waiting.Count == 0)
        {
            return false;
        }

        context.RequestCookFor(waiting);
        return true;
    }

    /// Whether the thumbnail waits for what the shown assets' builds bound in turn that the cook
    /// has not made yet: references only a product names (a terrain's splat weights), which no
    /// scan of the document finds and which appear only once the stage has bound it. Asked for as
    /// the shown assets are, and the thumbnail drawn when the cook finishes.
    [RequiresUnreferencedCode("The reference scan reads a document's components by reflection.")]
    public bool WaitForRevealed(EditorContext? context, Instance instance, ResourceManager resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        if (context == null)
        {
            return false;
        }

        List<Guid> shown = [];
        Collect(context, instance, shown);
        List<Guid> unresolved = [];
        resources.CollectUnresolvedUnder(shown, unresolved);

        List<Guid> waiting = [];
        foreach (Guid id in unresolved)
        {
            if (context.WaitsForCook(id))
            {
                waiting.Add(id);
            }
        }

        if (waiting.Count == 0)
        {
            return false;
        }

        context.RequestCookFor(waiting);
        return true;
    }
}
