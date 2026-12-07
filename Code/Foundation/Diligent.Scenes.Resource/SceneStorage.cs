using System;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Xml.Serialization;

namespace Diligent.Scenes.Resource;

/// A scene as a content instance: a small document primary, and the world in a data stream.
///
/// A SOURCE saves as text, because it is diffed, merged and occasionally hand edited by
/// people. Export transcodes it to the binary wire for the player. One serialization path
/// feeds both, so the two can never come to describe different worlds.
public static class SceneStorage
{
    public const string StreamName = "scene";

    /// Reads the instance's scene stream into <paramref name="scene"/>, which must ALREADY have
    /// its component managers: load deserializes into them rather than creating them. Fails with
    /// the reader's error when it refused the stream.
    public static Result LoadScene(Instance instance, Scene scene)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(scene);

        IStream? stream = instance.ReadData(StreamName);
        if (stream == null)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        try
        {
            SceneStreamReader reader = new SceneStreamReader();
            if (!reader.Open(stream).TryGetValue(out Serializer? ar))
            {
                return Result.Fail(ErrorCode.Internal);
            }

            SceneSerializer.SerializeScene(ar, scene, ScenePrefabMode.Referenced, true,
                reader.Encoding);

            // The reader's verdict IS the load's: a refused payload (a stale data version, a
            // retired section layout, a short stream) leaves the scene partially filled, and every
            // caller treats a failure as "did not load" rather than showing that partial scene as
            // the asset.
            return ar.Status;
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }

    public static Result SaveScene(Scene scene, Instance instance)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(instance);

        SceneDocument document = new SceneDocument { Name = scene.Name };
        Result written = instance.WriteObject(document);
        if (written.IsError)
        {
            return written;
        }

        return WriteSceneStream(scene, instance, true);
    }

    /// The prefab twin.
    ///
    /// A prefab is a SINGLE ROOTED subtree. A multi root layout is refused rather than
    /// saved, because a template whose capture path would silently drop the sibling roots
    /// is worse than no template.
    ///
    /// Referenced and with NO settings: a nested instance persists as a record rather than
    /// flattening into plain entities, and a prefab is a subtree template rather than a
    /// world, so it carries nobody's settings into whatever scene it is spawned in.
    public static Result SavePrefab(Scene scene, Instance instance)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(instance);

        int rootCount = 0;
        EntityHandle root = scene.FirstRoot;
        while (root.IsAssigned)
        {
            rootCount++;
            root = scene.GetNextSibling(root);
        }

        if (rootCount > 1)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        // A prefab whose edit scene contains an instance of ITSELF would reference itself
        // forever.
        bool selfReference = false;
        Guid instanceId = instance.Id;
        scene.ForEachPrefabInstance(state =>
        {
            if (state.PrefabId == instanceId)
            {
                selfReference = true;
            }
        });

        if (selfReference)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        PrefabDocument document = new PrefabDocument { Name = scene.Name };
        Result written = instance.WriteObject(document);
        if (written.IsError)
        {
            return written;
        }

        return WriteSceneStream(scene, instance, false);
    }

    /// The text a scene or prefab source holds: the world serialized as the editor saves it
    /// (prefab instances as reference and delta records; a scene with its system settings, a
    /// prefab without). Whatever writes a source writes this, so a file reads the same whoever
    /// wrote it and a later save changes only what changed.
    public static Result<string> SourceText(Scene scene, bool includeSettings)
    {
        ArgumentNullException.ThrowIfNull(scene);

        XmlSerializer serializer = new XmlSerializer();
        SceneSerializer.SerializeScene(serializer, scene, ScenePrefabMode.Referenced,
            includeSettings, SceneStreamEncoding.Text);
        if (!serializer.IsOk)
        {
            return Result<string>.Fail(serializer.Status.Error);
        }

        return Result<string>.Ok(serializer.GetOutput());
    }

    private static Result WriteSceneStream(Scene scene, Instance instance, bool includeSettings)
    {
        Result<string> text = SourceText(scene, includeSettings);
        if (!text.TryGetValue(out string? markup))
        {
            return text.AsStatus();
        }

        return instance.WriteData(StreamName, Encoding.UTF8.GetBytes(markup),
            StreamEncoding.Text);
    }
}
