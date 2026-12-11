using System;
using System.Collections.Generic;
using Diligent.Pipeline.Core;
using Diligent.Runtime;

namespace Diligent.Pipeline.Importer;

/// The host's pipeline registries a plugin's Pipeline part adds to; one a host lacks (the cook's
/// importers) is null. BORROWED, all three.
public struct PipelineRegistries
{
    public BuilderRegistry? Builders;
    public ImporterRegistry? Importers;
    public AssetCreatorRegistry? Creators;

    public PipelineRegistries(BuilderRegistry? builders, ImporterRegistry? importers,
        AssetCreatorRegistry? creators)
    {
        Builders = builders;
        Importers = importers;
        Creators = creators;
    }
}

/// What a Pipeline part adds, through the service its host provides
/// (PluginContext.Find&lt;PipelinePluginServices&gt;): asset builders, file importers and asset
/// creators, into the host's registries. The service records what each plugin added, so the plugin
/// host's unload takes it out again, in reverse. A part registers its asset and product types
/// itself, which the loader records on its own.
public sealed class PipelinePluginServices : IRegistrationRecorder
{
    private readonly List<Entry> m_entries = [];

    /// The armed part's sink. BORROWED, the loader's; null while none loads.
    private List<ulong>? m_sink;

    private ulong m_nextToken = 1;

    public PipelinePluginServices(PipelineRegistries registries) => Registries = registries;

    private enum Kind : byte
    {
        Builder,
        Importer,
        Creator,
    }

    /// The registries this host has (null where it has none).
    public PipelineRegistries Registries { get; }

    /// Hands this service to `host`'s plugins and records what they add through it. Before the host
    /// enables any; this outlives the host.
    public bool Attach(PluginHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        if (!host.Provide(this))
        {
            return false;
        }

        host.Loader.AddRecorder(this);
        return true;
    }

    /// Adds a builder to the host's, which takes it; false (nothing added) where the host cooks
    /// nothing. The Beef DELETED the refused builder; here it is simply dropped.
    public bool AddBuilder(IAssetBuilder builder)
    {
        if (Registries.Builders == null)
        {
            (builder as IDisposable)?.Dispose();
            return false;
        }

        return Record(Kind.Builder, Registries.Builders.Register(builder));
    }

    /// Adds an importer to the host's, which takes it; false (nothing added) where the host imports
    /// nothing.
    public bool AddImporter(IFileImporter importer)
    {
        if (Registries.Importers == null)
        {
            (importer as IDisposable)?.Dispose();
            return false;
        }

        return Record(Kind.Importer, Registries.Importers.Register(importer));
    }

    /// Adds a creator to the host's, which takes it; false (nothing added) where the host creates
    /// nothing.
    public bool AddCreator(AssetCreator creator)
    {
        if (Registries.Creators == null)
        {
            return false;
        }

        return Record(Kind.Creator, Registries.Creators.Register(creator));
    }

    /// Armed around each part's load, so what it added is recorded against it.
    public void Arm(List<ulong> sink) => m_sink = sink;

    public void Disarm() => m_sink = null;

    public void Reverse(ulong id)
    {
        for (int i = 0; i < m_entries.Count; i++)
        {
            if (m_entries[i].Token != id)
            {
                continue;
            }

            Entry entry = m_entries[i];
            m_entries.RemoveAt(i);
            switch (entry.Kind)
            {
                case Kind.Builder:
                    _ = Registries.Builders!.Unregister(entry.Key);
                    break;

                case Kind.Importer:
                    _ = Registries.Importers!.Unregister(entry.Key);
                    break;

                default:
                    _ = Registries.Creators!.Unregister(entry.Key);
                    break;
            }

            return;
        }
    }

    private bool Record(Kind kind, ulong key)
    {
        if (key == 0)
        {
            return false;
        }

        Entry entry = new Entry
        {
            Token = m_nextToken++,
            Kind = kind,
            Key = key,
        };
        m_entries.Add(entry);
        m_sink?.Add(entry.Token);
        return true;
    }

    private struct Entry
    {
        /// This service's, what the recording keeps.
        public ulong Token;
        public Kind Kind;

        /// The registry's.
        public ulong Key;
    }
}
