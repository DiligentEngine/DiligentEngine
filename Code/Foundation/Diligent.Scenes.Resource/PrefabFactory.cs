using System;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Resource;

namespace Diligent.Scenes.Resource;

/// Loads a prefab: the PrefabDocument record's scene stream, read into a PrefabResource.
///
/// The record is AUTHORED, never cooked, so it declares it (ReadsAuthoredRecord): a host
/// layering its cooked database over its sources lets the sources answer for prefabs. A record of
/// any other type (a scene's) is refused, so a scene is never loaded through a reference.
///
/// A source prefab is text, which every spawn would parse again; given the host's SceneComposer
/// the factory turns it into the binary wire once, as it loads. Reading the stream runs on a
/// worker; the transcode, which builds a scene and its managers, on the main thread. A prefab
/// holding a component no installed manager reads (a plugin not loaded) stays text: binary is
/// written from what was understood, so the transcode would drop that component, where the text
/// keeps it for a scene that has the manager.
public sealed class PrefabFactory : IResourceFactory
{
    private readonly SceneComposer? m_composer;

    /// <paramref name="composer"/> is BORROWED, from the host's services; null keeps every prefab
    /// as stored.
    public PrefabFactory(SceneComposer? composer = null) => m_composer = composer;

    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<PrefabResource>();

    public Type CookedType => typeof(PrefabDocument);

    public bool ReadsAuthoredRecord => true;

    public bool SupportsAsync => true;

    /// The description the scene module declares: the composer when the host offers one, else
    /// none, so a headless host still loads prefabs.
    public static IResourceFactory FromServices(IResourceServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return new PrefabFactory(services.Service(typeof(SceneComposer)) as SceneComposer);
    }

    public object? Create(ResourceManager manager, Instance instance) => ToBinary(Load(instance));

    public object? DecodeStage(Instance instance) => Load(instance);

    public object? FinalizeStage(ResourceManager manager, object decoded) =>
        ToBinary(decoded as PrefabResource);

    /// Null when the record is not a prefab document or has no readable scene stream.
    private static PrefabResource? Load(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        if (!string.Equals(instance.TypeName, typeof(PrefabDocument).FullName,
            StringComparison.Ordinal))
        {
            return null;
        }

        IStream? stream = instance.ReadData(SceneStorage.StreamName);
        if (stream == null)
        {
            return null;
        }

        try
        {
            long size = stream.Size();
            if (size <= 0)
            {
                return null;
            }

            byte[] bytes = new byte[size];
            if (stream.Read(bytes) != (int)size)
            {
                return null;
            }

            return new PrefabResource(instance.Id, instance.Name, bytes);
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }

    /// <paramref name="prefab"/> in the binary wire, or as it is: already binary, no composer, a
    /// stream that does not read, or a component no manager understood.
    [SuppressMessage("Performance", "CA1859:Use concrete types when possible",
        Justification = "The two stage build hands this back as the factory's object product.")]
    private PrefabResource? ToBinary(PrefabResource? prefab)
    {
        if ((prefab == null) || (m_composer == null)
            || (prefab.Encoding == SceneStreamEncoding.Binary))
        {
            return prefab;
        }

        using Scene scratch = new Scene("__prefab_transcode");
        m_composer.Install(scratch);

        System.Collections.Generic.List<byte> bytes = [];
        IStream payload = prefab.OpenPayload();
        Result read;
        try
        {
            read = SceneTranscode.ToBinary(payload, scratch, bytes, false);
        }
        finally
        {
            (payload as IDisposable)?.Dispose();
        }

        if (read.IsError)
        {
            return prefab;
        }

        if (scratch.UnresolvedComponents.Length > 0)
        {
            GlobalLogger.Log(LogLevel.Information,
                $"PrefabFactory: prefab {prefab.Id} kept as text, {scratch.UnresolvedComponents.Length} of its components have no manager here");
            return prefab;
        }

        return new PrefabResource(prefab.Id, prefab.Name, [.. bytes]);
    }
}
