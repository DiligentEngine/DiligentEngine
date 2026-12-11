using System;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using Path = Diligent.Core.IO.Path;

namespace Diligent.Pipeline.Cook.Tests;

/// A scratch project with the four mounts a cook needs: the source content, the cooked products, the
/// source files, and the cache the pipeline database lives in.
///
/// REAL mounts and real files throughout. What these cases measure is whether a cook decides
/// correctly what to rebuild, and that decision reads sizes and modification times off a
/// filesystem: a stand in would be measuring the stand in.
///
/// DISPOSABLE where the Beef had a destructor: the scratch tree is removed on the way out.
public sealed class CookFixture : IDisposable
{
    private readonly string m_root;

    public CookFixture(string name)
    {
        m_root = name;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);
        foreach (string directory in new[] { "Content", "Cooked", "Sources", "Cache" })
        {
            _ = CreateDirectory(SubPath(directory));
        }

        ContentFs = new NativeFileSystem(SubPath("Content"));
        CookedFs = new NativeFileSystem(SubPath("Cooked"));
        SourcesFs = new NativeFileSystem(SubPath("Sources"));
        CacheFs = new NativeFileSystem(SubPath("Cache"));
        OpenDatabases();

        _ = Builders.Register(new CookWidgetBuilder());
        _ = Builders.Register(new ChainBuilder());
        _ = Builders.Register(new VariantBuilder());

        CookWidgetBuilder.CurrentVersion = 1;
        CookWidgetBuilder.CurrentEnvironment = 0;
        CookWidgetBuilder.ShouldFail = false;
        CookWidgetBuilder.Unavailable = false;
        CookWidgetBuilder.CurrentProductType = typeof(CookWidgetProduct);
        ChainBuilder.ReadsOnlyTheAsset = false;
        ChainBuilder.Scans = 0;
        CookTestTypes.RegisterAll();
    }

    public NativeFileSystem ContentFs { get; }

    public NativeFileSystem CookedFs { get; }

    public NativeFileSystem SourcesFs { get; }

    public NativeFileSystem CacheFs { get; }

    public SerializerFactory SourceFactory { get; private set; } = null!;

    public SerializerFactory CookedFactory { get; private set; } = null!;

    public ContentDatabase SourceDb { get; private set; } = null!;

    public ContentDatabase CookedDb { get; private set; } = null!;

    public BuilderRegistry Builders { get; } = new BuilderRegistry();

    public string Root => m_root;

    public static int ValueIn(ContentDatabase database, Guid id) =>
        (database.ReadObject(id) is CookWidgetProduct product) ? product.CookedValue : -1;

    /// Waits into the next whole second: what was written before it reads as unchanged since a hash
    /// taken now (a memo is trusted only for a file last written before the second of its hash).
    public static void NextSecond()
    {
        long second = DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond;
        while ((DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond) == second)
        {
            System.Threading.Thread.Sleep(20);
        }
    }

    /// How many items a fresh plan says are dirty.
    public static int PlanDirty(CookDriver driver)
    {
        CookPlan plan = new CookPlan();
        driver.Plan(plan);
        return plan.Dirty.Count;
    }

    public string SubPath(string name) => Path.Join(m_root, name);

    /// Re-opens both databases from disk, which is what a fresh editor session does.
    public void Reopen() => OpenDatabases();

    /// A driver over this fixture.
    public CookDriver MakeDriver(JobSystem? jobs = null) =>
        new CookDriver(SourceDb, CookedDb, Builders, SourcesFs, CacheFs, jobs);

    public Guid AddWidget(string name, int quality, string file = "")
    {
        Instance? instance = SourceDb.RootGroup.CreateInstance(name,
            "Diligent.Pipeline.Cook.Tests.CookWidgetAsset");
        Assert.NotNull(instance);

        CookWidgetAsset asset = new CookWidgetAsset
        {
            Quality = quality,
        };
        asset.FileName.Set(file);
        Assert.True(instance.WriteObject(asset).IsOk);
        return instance.Id;
    }

    public Guid AddVariant(string name)
    {
        Instance? instance = SourceDb.RootGroup.CreateInstance(name,
            "Diligent.Pipeline.Cook.Tests.VariantAsset");
        Assert.NotNull(instance);
        Assert.True(instance.WriteObject(new VariantAsset()).IsOk);
        return instance.Id;
    }

    public Guid AddChain(string name, Guid readDep, Guid refDep = default)
    {
        Instance? instance = SourceDb.RootGroup.CreateInstance(name,
            "Diligent.Pipeline.Cook.Tests.ChainAsset");
        Assert.NotNull(instance);
        ChainAsset asset = new ChainAsset
        {
            ReadDep = readDep,
            RefDep = refDep,
        };
        Assert.True(instance.WriteObject(asset).IsOk);
        return instance.Id;
    }

    public void WriteSourceFile(string name, string text) =>
        Assert.True(SourcesFs.Save(name, Encoding.UTF8.GetBytes(text)).IsOk);

    /// What a cooked product says, or minus one when there is none.
    public int CookedValue(Guid id) => ValueIn(CookedDb, id);

    public void Dispose() => RemoveDirectoryRecursive(m_root);

    private void OpenDatabases()
    {
        SourceFactory = (stream, mode) => new BinarySerializerContext(stream, mode);
        CookedFactory = (stream, mode) => new BinarySerializerContext(stream, mode);
        SourceDb = new ContentDatabase(ContentFs, SourceFactory, "xasset");
        CookedDb = new ContentDatabase(CookedFs, CookedFactory, "rasset");
    }
}
