using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Engine.Composition;
using Diligent.Models;
using Diligent.Model.FBX;
using Diligent.Model.GLTF;
using Diligent.ModelImporter;
using Diligent.Models.IO;
using Diligent.Models.Resource;
using Diligent.RHI;
using Diligent.Resource;
using Diligent.VFS;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.ModelPreview;

/// How an open came out.
public enum ModelOpenOutcome : byte
{
    /// Cooked by this open.
    Opened,

    /// Bound what an earlier open cooked.
    FromCache,

    NotFound,

    /// The loaders could not read it.
    LoadFailed,

    CookFailed,

    BindFailed,

    /// Its cook was told to stop.
    Cancelled,

    /// Its parts load on the task pool; Update binds it once they have.
    Loading,
}

/// What the first step of an open answered.
public enum ModelOpenBegun : byte
{
    /// Cooked before: bound from the cache and open.
    Bound,

    /// The file must be read (LoadFile, on any thread), then Finish called.
    NeedsFile,

    /// Cooked before: its parts load on the task pool, and Update binds it.
    Loading,

    Failed,
}

/// A model's cook cache: its folder and the content database over it.
///
/// THE BEEF REFERENCE COUNTED THIS, so a cook running on a worker kept it alive when the OpenModel
/// that made it went first, and its destructor freed the database, the file system and the
/// serializers in order. Here the worker's own reference is what keeps it alive and the collector
/// reclaims it; nothing is freed by hand, so a cook that outlives its OpenModel still has a cache to
/// write into.
public sealed class ModelCache
{
    public ModelCache(string folder)
    {
        Folder = folder;
        Serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
        Files = new NativeFileSystem(folder);
        Database = new ContentDatabase(Files, Serializers, "rasset");
    }

    public string Folder { get; }

    public SerializerFactory Serializers { get; }

    public NativeFileSystem Files { get; }

    public ContentDatabase Database { get; }
}

/// A model file open for viewing: its stats and the bound cooked model, which lives as long as this.
public sealed class OpenModel : IDisposable
{
    /// The record's name beside the cooked files.
    public const string RecordName = "viewer-record.txt";

    private string m_path = string.Empty;
    private bool m_looseTextures = true;
    private ModelStats m_stats = new ModelStats();

    /// Held while open; a cook running on a worker holds its own.
    private ModelCache? m_cache;
    private ResourceManager? m_resources;

    /// Where the model's parts decode; borrowed; null: they bind at once.
    private TaskPool? m_tasks;

    /// While its parts load: the model to bind once they are in, what the open will come to, and how
    /// many were asked for.
    private bool m_loading;
    private Guid m_loadingGuid;
    private ModelOpenOutcome m_loadingOutcome = ModelOpenOutcome.Opened;
    private int m_partsAsked;
    private ResourceFactorySet? m_factories;

    /// Retained while open (m_retained): the manager's cache owns the handle.
    private Proxy<ModelResource> m_model = new Proxy<ModelResource>(null);
    private bool m_retained;

    /// Whether a material without its texture takes an image beside the model (ApplyLooseTextures).
    /// On by default. It changes what cooks, so each setting has its own cache folder.
    public bool LooseTextures
    {
        get => m_looseTextures;
        set => m_looseTextures = value;
    }

    /// The cache Begin made (null before it): what a worker cooks into.
    public ModelCache? Cache => m_cache;

    /// While it loads: the parts asked for, and how many are still on their way.
    public bool IsLoading => m_loading;

    public int PartsAsked => m_partsAsked;

    public int PartsPending => m_resources?.PendingCount ?? 0;

    public bool IsOpen => m_model.Get != null;

    public ModelResource? Model => m_model.Get;

    public ModelStats Stats => m_stats;

    public string Path => m_path;

    public string CacheFolder => m_cache?.Folder ?? string.Empty;

    /// The resource manager; its loads finish as it is pumped.
    public ResourceManager? Resources => m_resources;

    /// Reads the file into `outModel` and counts its stats into `outStats`, applying loose textures
    /// when asked. This is the slow part of an open and is safe on any thread: it makes its own
    /// loaders rather than using the registry's. Opened on success.
    public static ModelOpenOutcome LoadFile(string path, bool looseTextures,
        Models.Model outModel, ModelStats outStats)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!FileSystem.FileExists(path))
        {
            return ModelOpenOutcome.NotFound;
        }

        using GltfLoader gltf = new GltfLoader();
        using FbxLoader fbx = new FbxLoader();

        // The extension with its dot, as the loaders take it.
        string suffix = string.Empty;
        for (int i = path.Length; (i > 0) && (path[i - 1] != '/') && (path[i - 1] != '\\'); --i)
        {
            if (path[i - 1] == '.')
            {
                suffix = path[(i - 1)..];
                break;
            }
        }

        IModelLoader? loader = null;
        if (gltf.SupportsExtension(suffix))
        {
            loader = gltf;
        }
        else if (fbx.SupportsExtension(suffix))
        {
            loader = fbx;
        }

        if ((loader == null) || loader.Load(path, outModel) != ModelLoadResult.Ok)
        {
            return ModelOpenOutcome.LoadFailed;
        }

        if (looseTextures)
        {
            _ = ModelLibrary.ApplyLooseTextures(outModel, path);
        }

        ModelLibrary.CountModel(outModel, outStats);
        return ModelOpenOutcome.Opened;
    }

    /// Cooks `model` into `cache` and writes its record; safe on a worker while nothing else uses the
    /// cache (Begin made it and binds nothing until Bind). Stops when `cancel` is cancelled and
    /// clears the folder of what it made, so the next open cooks afresh; the OpenModel that cancelled
    /// it is going, and binds nothing from it. Opened on success, `outGuid` the model to Bind.
    public static ModelOpenOutcome Cook(ModelCache cache, Models.Model model, ModelStats stats,
        out Guid outGuid, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(cache);
        outGuid = Guid.Empty;

        // The folder again: a cook cancelled before this one on the same cache folder cleared it.
        if (!FileSystem.CreateDirectory(cache.Folder) && !FileSystem.DirectoryExists(cache.Folder))
        {
            return ModelOpenOutcome.CookFailed;
        }

        Result<Guid> cooked = ModelCook.Cook(model, cache.Database, "model", cancel);
        if (cooked.TryGetValue(out Guid guid))
        {
            outGuid = guid;
        }
        else
        {
            if (cooked.Error != ErrorCode.Cancelled)
            {
                return ModelOpenOutcome.CookFailed;
            }

            _ = FileSystem.RemoveDirectoryRecursive(cache.Folder);
            return ModelOpenOutcome.Cancelled;
        }

        string record = ModelLibrary.WriteRecord(outGuid, stats);
        _ = FileSystem.WriteFile(CorePath.Join(cache.Folder, RecordName),
            Encoding.UTF8.GetBytes(record));
        return ModelOpenOutcome.Opened;
    }

    /// Where the model's parts decode (before Begin). With a pool the model loads over frames: Begin
    /// and Bind answer Loading, and Update binds it once every part is in. Without one, everything
    /// binds at once on the calling thread. BORROWED: it outlives this.
    public void SetTasks(TaskPool? tasks) => m_tasks = tasks;

    /// Opens `path`, with its cooked files under `cacheRoot`. The texture factory uploads with
    /// `device`; when it is null there are no textures. This runs Begin, LoadFile when the file must
    /// be read, then Finish, all on this thread; a window runs the same steps with the read on a
    /// worker.
    public ModelOpenOutcome Open(string path, string cacheRoot, IDevice? device)
    {
        if (Begin(path, cacheRoot, device, out ModelOpenOutcome outcome) != ModelOpenBegun.NeedsFile)
        {
            return outcome;
        }

        Models.Model model = new Models.Model();
        ModelStats stats = new ModelStats();
        ModelOpenOutcome loaded = LoadFile(path, m_looseTextures, model, stats);
        if (loaded != ModelOpenOutcome.Opened)
        {
            return loaded;
        }

        return Finish(model, stats);
    }

    /// The first step, run on the thread that owns the resources. It makes the cache folder, its
    /// database and resources, and binds the model when an earlier open cooked it. `outOutcome`
    /// reports the result when the return is not NeedsFile.
    public ModelOpenBegun Begin(string path, string cacheRoot, IDevice? device,
        out ModelOpenOutcome outOutcome)
    {
        Close();
        m_path = path;
        string folder = ModelLibrary.CacheFolderFor(cacheRoot, path, m_looseTextures);
        outOutcome = ModelOpenOutcome.NotFound;
        if (folder.Length == 0)
        {
            return ModelOpenBegun.Failed;
        }

        outOutcome = ModelOpenOutcome.CookFailed;
        if (!FileSystem.CreateDirectory(folder) && !FileSystem.DirectoryExists(folder))
        {
            return ModelOpenBegun.Failed;
        }

        m_cache = new ModelCache(folder);
        m_resources = new ResourceManager(m_cache.Database, m_tasks);
        m_factories = new ResourceFactorySet();
        ResourceServiceTable services = new ResourceServiceTable();
        if (device != null)
        {
            services.Add(typeof(IDevice), device);
        }

        EngineComposition.CreateFactories(m_factories, services);
        m_factories.Register(m_resources);
        EngineComposition.RegisterResourceTypes();

        List<byte> bytes = [];
        string text = string.Empty;
        if (FileSystem.ReadFile(RecordPath(), bytes).IsOk)
        {
            text = Encoding.UTF8.GetString(bytes.ToArray());
        }

        ModelStats read = new ModelStats();
        if ((text.Length == 0) || !ModelLibrary.ReadRecord(text, out Guid guid, read))
        {
            return ModelOpenBegun.NeedsFile;
        }

        m_stats = read;
        if (m_tasks != null)
        {
            StartLoading(guid, ModelOpenOutcome.FromCache);
            outOutcome = ModelOpenOutcome.Loading;
            return ModelOpenBegun.Loading;
        }

        outOutcome = BindCooked(guid, ModelOpenOutcome.FromCache);
        return (outOutcome == ModelOpenOutcome.FromCache)
            ? ModelOpenBegun.Bound
            : ModelOpenBegun.Failed;
    }

    /// The last step, after Begin returned NeedsFile: cooks `model` (as LoadFile read it) into the
    /// cache, writes its record, and binds it. Cook and Bind are the same two halves, for a window
    /// that cooks on a worker.
    public ModelOpenOutcome Finish(Models.Model model, ModelStats stats)
    {
        if (m_cache == null)
        {
            return ModelOpenOutcome.CookFailed;
        }

        ModelOpenOutcome cooked = Cook(m_cache, model, stats, out Guid guid);
        return (cooked != ModelOpenOutcome.Opened) ? cooked : Bind(guid, stats);
    }

    /// Binds what Cook made, on the thread that owns the resources (with a pool: starts its parts
    /// loading, and answers Loading).
    public ModelOpenOutcome Bind(Guid guid, ModelStats stats)
    {
        m_stats = stats;
        if (m_resources == null)
        {
            return ModelOpenOutcome.BindFailed;
        }

        if (m_tasks != null)
        {
            StartLoading(guid, ModelOpenOutcome.Opened);
            return ModelOpenOutcome.Loading;
        }

        return BindCooked(guid, ModelOpenOutcome.Opened);
    }

    /// Once a frame on the thread that owns the resources: finishes the parts decoded since, within
    /// the frame's share, and binds the model once none is left. Loading until then; then what the
    /// open came to (Opened or FromCache once, BindFailed when it did not bind).
    public ModelOpenOutcome Update()
    {
        if (m_resources == null)
        {
            return ModelOpenOutcome.BindFailed;
        }

        m_resources.Pump();
        if (!m_loading)
        {
            return IsOpen ? ModelOpenOutcome.Opened : ModelOpenOutcome.BindFailed;
        }

        if (m_resources.PendingCount > 0)
        {
            return ModelOpenOutcome.Loading;
        }

        m_loading = false;
        return BindCooked(m_loadingGuid, m_loadingOutcome);
    }

    /// One part of the bound model, as `productType` (or a type made from it: a skinned mesh for a
    /// mesh), found by the name the import's plan gives it (`sourceName`, an ImportPlanEntry's): the
    /// cook names each part's instance `model.&lt;name&gt;`, with `.2` and on when a name was taken. Null
    /// when it has none (a part the preview's cook does not make, such as a collision shape).
    public ResourceHandle? FindPart(string sourceName, Type productType)
    {
        ArgumentNullException.ThrowIfNull(productType);
        if ((m_cache == null) || (m_resources == null) || !IsOpen)
        {
            return null;
        }

        Group root = m_cache.Database.RootGroup;
        string stem = $"model.{sourceName}";
        foreach (Instance instance in root.Instances)
        {
            string name = instance.Name;
            bool named = name == stem;
            if (!named && (name.Length > stem.Length + 1)
                && name.StartsWith(stem, StringComparison.Ordinal) && (name[stem.Length] == '.'))
            {
                named = true;
                for (int i = stem.Length + 1; i < name.Length; i++)
                {
                    named = named && char.IsDigit(name[i]);
                }
            }

            if (!named)
            {
                continue;
            }

            ulong made = m_resources.ProductTypeIdFor(instance.Id);
            if (made == 0)
            {
                continue;
            }

            ResourceHandle? handle = m_resources.BindHandle(made, instance.Id);
            if ((handle?.Product != null) && productType.IsInstanceOfType(handle.Product))
            {
                return handle;
            }
        }

        return null;
    }

    /// The Beef's destructor called Close; a C# owner of disposables says so, and Dispose is Close.
    public void Dispose() => Close();

    /// Releases the model and everything it bound: the manager before the factories it uses, then the
    /// database and what backs it.
    public void Close()
    {
        if (m_retained)
        {
            m_model.Forget();
        }

        m_retained = false;
        m_model = new Proxy<ModelResource>(null);
        m_loading = false;
        m_partsAsked = 0;
        m_resources?.Dispose();
        m_resources = null;
        m_factories?.Dispose();
        m_factories = null;

        // A cook still running holds its own reference to the cache, so letting go of it here is all
        // this has to do.
        m_cache = null;
    }

    /// Asks for every part the model's manifest names, each as whatever its cooked form makes, so
    /// their decodes run on the pool; with async binds on, so a material's textures do too. The model
    /// binds in Update once none is pending: from parts all in, at once.
    private void StartLoading(Guid model, ModelOpenOutcome done)
    {
        m_loading = true;
        m_loadingGuid = model;
        m_loadingOutcome = done;
        m_partsAsked = 0;
        Instance? instance = m_cache!.Database.GetInstance(model);
        if (instance?.ReadObject() is not ModelManifestSource manifest)
        {
            // Update binds it at once, and says why it did not.
            return;
        }

        ResourceManager resources = m_resources!;
        bool previous = resources.AsyncBindsEnabled;
        resources.SetAsyncBinds(true);
        try
        {
            foreach (Guid id in manifest.MeshGuid)
            {
                AskPart(id);
            }

            foreach (Guid id in manifest.MaterialAlbedo)
            {
                AskPart(id);
            }

            foreach (Guid id in manifest.MaterialGuid)
            {
                AskPart(id);
            }

            AskPart(manifest.SkeletonGuid);
            foreach (Guid id in manifest.AnimationGuid)
            {
                AskPart(id);
            }
        }
        finally
        {
            resources.SetAsyncBinds(previous);
        }
    }

    /// One part asked for, as whatever its cooked form makes (the manager's cache keeps it).
    private void AskPart(Guid id)
    {
        if ((id != Guid.Empty) && (m_resources!.BindAsyncAny(id) != null))
        {
            m_partsAsked++;
        }
    }

    private string RecordPath() => CorePath.Join(m_cache!.Folder, RecordName);

    private ModelOpenOutcome BindCooked(Guid guid, ModelOpenOutcome done)
    {
        m_model = m_resources!.Bind<ModelResource>(guid);
        if (m_model.Get == null)
        {
            return ModelOpenOutcome.BindFailed;
        }

        m_model.Retain();
        m_retained = true;
        return done;
    }
}
