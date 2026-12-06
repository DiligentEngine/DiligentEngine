using System;
using System.Collections.Generic;
using System.Threading;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Resource.Tests;

/// The registry for this project's serializable types, generated from the declarations.
[SerializableRegistry]
internal static partial class TestSerializables
{
}

/// The SOURCE object: full authoring fidelity, stored in the content database.
[Serialized]
internal sealed partial class TestSource
{
    public int Width;
    public int Height;

    /// Editor-only, and deliberately so: it is stored on the source and must never reach the
    /// product.
    public int EditorNotePosition;
}

/// The PRODUCT: what the game actually uses, built from a source by a factory. Lean, with nothing
/// the editor needed.
///
/// Disposable, and the count is of DISPOSALS: the Beef counted destructor calls, and what those
/// assertions were pinning is WHEN a product is released, which is the graveyard's whole purpose.
/// A collector cannot promise that; a disposal can.
internal sealed class TestProduct : IDisposable
{
    public static int Destroyed;

    public int Area;
    public int BuildCount;

    public void Dispose() => Destroyed++;
}

/// A product built from another product, so a dependency edge exists to test.
internal sealed class CompositeProduct
{
    public int ChildArea;
}

/// What AuthoredRecordFactory builds from an authored record.
internal sealed class AuthoredProduct
{
    public int Value;
}

/// A record read as it was authored, which no cook builds: only the sources hold it.
[Serialized]
internal sealed partial class AuthoredRecord
{
    public int Value;
}

/// The intermediate a decode produces and a finalize consumes.
internal sealed class DecodedIntermediate
{
    public int Area;
}

/// A component holding a resource reference, to prove what a component stores.
[Serialized]
internal sealed partial class TestComponent
{
    public int SortOrder;
    public Ref<TestProduct> Mesh;
}

/// Builds a product from a source. One factory per product type.
internal sealed class TestProductFactory : IResourceFactory
{
    public static int Builds;

    /// Makes the factory itself refuse to build, which is distinct from an identity that names
    /// nothing and from a product type nothing registered a factory for.
    public bool Refuse { get; set; }

    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<TestProduct>();

    public Type CookedType => typeof(TestSource);

    public object? Create(ResourceManager manager, Instance instance)
    {
        if (instance.ReadObject() is not TestSource source)
        {
            return null;
        }

        if (Refuse)
        {
            return null;
        }

        Builds++;
        return new TestProduct
        {
            Area = source.Width * source.Height,
            BuildCount = Builds,
        };
    }
}

/// Builds a composite by resolving a CHILD resource through the manager, which is what records
/// the dependency edge.
internal sealed class CompositeFactory : IResourceFactory
{
    private readonly Guid m_childId;

    public CompositeFactory(Guid childId) => m_childId = childId;

    public int Builds { get; private set; }

    /// Resolves the child WITHOUT waiting, so the composite can be built against a child that has
    /// not settled yet.
    public bool Async { get; set; }

    /// Bound alongside the child, so ONE build can add many handles at once. That is what makes
    /// the map grow while a reload cascade is walking it.
    public List<Guid> ExtraChildren { get; } = [];

    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<CompositeProduct>();

    public Type CookedType => typeof(CompositeProduct);

    public object Create(ResourceManager manager, Instance instance)
    {
        Builds++;

        CompositeProduct product = new CompositeProduct();

        // Binding here is what tells the manager this build consumed the child.
        Proxy<TestProduct> child = Async
            ? manager.BindAsync<TestProduct>(m_childId)
            : manager.Bind<TestProduct>(m_childId);

        product.ChildArea = child.Get?.Area ?? 0;

        foreach (Guid extra in ExtraChildren)
        {
            if (Async)
            {
                _ = manager.BindAsync<TestProduct>(extra);
            }
            else
            {
                _ = manager.Bind<TestProduct>(extra);
            }
        }

        return product;
    }
}

/// Builds from an authored record, and declares it one, so a layered database lets the sources
/// answer for it.
internal sealed class AuthoredRecordFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<AuthoredProduct>();

    public Type CookedType => typeof(AuthoredRecord);

    public bool ReadsAuthoredRecord => true;

    public object? Create(ResourceManager manager, Instance instance)
    {
        if (instance.ReadObject() is not AuthoredRecord record)
        {
            return null;
        }

        return new AuthoredProduct { Value = record.Value };
    }
}

/// A factory that has opted into the two stage path, and records which thread each stage ran on
/// so a test can check the contract rather than assume it.
internal sealed class AsyncProductFactory : IResourceFactory, IDisposable
{
    /// Incremented when a decode STARTS.
    public int Decodes;

    /// Incremented when a decode has RETURNED. A test that pumps has to poll this one: a decode
    /// that has merely started has not pushed its result yet, so pumping on Decodes races the
    /// worker.
    public int DecodesFinished;

    public int Finalizes;
    public int DecodeThreadId;
    public int FinalizeThreadId;

    /// Held closed to keep a decode in flight while a test looks at the pending state.
    public ManualResetEventSlim? Gate { get; set; }

    /// The synchronous build (a reload's) passes the gate, so only the decodes on workers wait.
    public bool SyncPassesGate { get; set; }

    /// The decode itself refuses, so the load fails before there is an intermediate.
    public bool RefuseDecode { get; set; }

    /// The decode succeeds and the finalize refuses, which fails on the other side of the thread
    /// hop and must still settle rather than hang.
    public bool RefuseFinalize { get; set; }

    /// Milliseconds each finalize takes, for testing that Pump keeps to its budget.
    public int FinalizeSleepMs { get; set; }

    /// Cleared to make the factory look like one that never migrated to the two stage path, which
    /// has to fall back to a synchronous build.
    public bool SupportsAsyncStage { get; set; } = true;

    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<TestProduct>();

    public Type CookedType => typeof(TestSource);

    public bool SupportsAsync => SupportsAsyncStage;

    /// Synchronous fallback, for when async is not available.
    public object? Create(ResourceManager manager, Instance instance)
    {
        object? decoded = SyncPassesGate ? Decode(instance) : DecodeStage(instance);
        return decoded is null ? null : FinalizeStage(manager, decoded);
    }

    public object? DecodeStage(Instance instance)
    {
        _ = Gate?.Wait(2000);
        return Decode(instance);
    }

    public object? FinalizeStage(ResourceManager manager, object decoded)
    {
        FinalizeThreadId = Environment.CurrentManagedThreadId;
        Finalizes++;

        if (FinalizeSleepMs > 0)
        {
            Thread.Sleep(FinalizeSleepMs);
        }

        DecodedIntermediate intermediate = (DecodedIntermediate)decoded;
        if (RefuseFinalize)
        {
            return null;
        }

        return new TestProduct
        {
            Area = intermediate.Area,
            BuildCount = Finalizes,
        };
    }

    public void Dispose() => Gate?.Dispose();

    private object? Decode(Instance instance)
    {
        DecodeThreadId = Environment.CurrentManagedThreadId;
        _ = Interlocked.Increment(ref Decodes);

        if (RefuseDecode)
        {
            _ = Interlocked.Increment(ref DecodesFinished);
            return null;
        }

        if (instance.ReadObject() is not TestSource source)
        {
            // Counted even on the refusal: a test that polls this one would otherwise wait for a
            // decode that has already given up.
            _ = Interlocked.Increment(ref DecodesFinished);
            return null;
        }

        DecodedIntermediate decoded = new DecodedIntermediate
        {
            Area = source.Width * source.Height,
        };

        _ = Interlocked.Increment(ref DecodesFinished);
        return decoded;
    }
}

/// A product whose release reaches back into the manager, the way a dying composite does when it
/// drops its child proxies.
internal sealed class ReentrantProduct : IDisposable
{
    /// Set for the window in which re-entry is wanted, so building the fixture does not trigger
    /// it.
    public static ResourceManager? Manager;

    public static int Destroyed;

    public int Area;

    public void Dispose()
    {
        Destroyed++;

        // Reads the manager while it is in the middle of a collection, which is what made
        // mutating the list under the walk a use after free in the Beef.
        if (Manager is not null)
        {
            List<LiveProductRow> rows = [];
            Manager.ReportLiveProducts(rows);
        }
    }
}

/// Builds ReentrantProduct from the same source everything else uses.
internal sealed class ReentrantProductFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<ReentrantProduct>();

    public Type CookedType => typeof(TestSource);

    public bool SupportsAsync => false;

    public object? Create(ResourceManager manager, Instance instance)
    {
        if (instance.ReadObject() is not TestSource source)
        {
            return null;
        }

        return new ReentrantProduct { Area = source.Width * source.Height };
    }

    public object? DecodeStage(Instance instance) => null;

    public object? FinalizeStage(ResourceManager manager, object decoded) => null;
}

/// A scratch mount, a content database over it, and a resource manager on top: the whole stack,
/// so nothing here is tested against a stand-in.
internal sealed class ResourceFixture : IDisposable
{
    private readonly string m_root;

    public ResourceFixture(string root)
    {
        TestSerializables.RegisterAll();

        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);

        Mount = new NativeFileSystem(m_root);
        Factory = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(Mount, Factory, "asset");
        Manager = new ResourceManager(Database);
    }

    public NativeFileSystem Mount { get; }

    public SerializerFactory Factory { get; }

    public ContentDatabase Database { get; }

    public ResourceManager Manager { get; }

    /// Stores a source object and returns its identity.
    public Guid Author(string name, int width, int height)
    {
        Instance instance = Database.RootGroup.CreateInstance(name,
            "Diligent.Resource.Tests.TestSource")!;

        TestSource source = new TestSource
        {
            Width = width,
            Height = height,
            EditorNotePosition = 99,
        };

        Assert.True(instance.WriteObject(source).IsOk);
        return instance.Id;
    }

    public void Dispose()
    {
        Manager.Dispose();
        _ = RemoveDirectoryRecursive(m_root);
    }
}
