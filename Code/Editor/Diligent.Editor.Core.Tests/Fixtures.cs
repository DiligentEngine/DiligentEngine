namespace Diligent.Editor.Core.Tests;

using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Resource;
using Diligent.Scene;
using Diligent.VFS;
using Xunit;
using static Diligent.Xml.Serialization.XmlFormat;
using IoPath = System.IO.Path;

/// A page factory's primary type, with a subclass for the nearest type contest.
public class BaseAsset
{
}

public sealed class DerivedAsset : BaseAsset
{
}

/// On no factory's base chain.
public sealed class UnrelatedAsset
{
}

/// Flips a flag, and back. The flag lives in a Flag, so the command aliases the one the case reads,
/// which is what the Beef's `bool*` did.
public sealed class Flag
{
    public bool Value;
}

public sealed class FlipCommand : EditorCommand
{
    private readonly Flag m_flag;

    public FlipCommand(Flag flag) => m_flag = flag;

    public override string TypeId => "flip";

    public override bool Execute()
    {
        m_flag.Value = !m_flag.Value;
        return true;
    }

    public override void Undo() => m_flag.Value = !m_flag.Value;
}

public sealed class TestPage : EditorPage
{
    public TestPage(string title) => Title = title;

    public override string Title { get; }

    public override Result Save()
    {
        ClearDirty();
        return Result.Ok;
    }
}

public sealed class TestPageFactory : IEditorPageFactory
{
    private readonly string m_title;

    public TestPageFactory(Type? type, string title)
    {
        PrimaryType = type;
        m_title = title;
    }

    public Type? PrimaryType { get; }

    public EditorPage? CreatePage(EditorContext context, Instance instance) => new TestPage(m_title);
}

/// Covers "StubAsset"; counts its calls and fails to generate on request.
///
/// THE BEEF COUNTED THROUGH `int*` INTO THE FIXTURE and set a `bool*` as it was freed. The counters
/// are the generator's own properties here, which the fixture reads; nothing is freed on a schedule,
/// so what the destroyed flag watched (a removed generator's lifetime) is watched by the service's
/// own retired list instead.
public sealed class StubThumbnailGenerator : IThumbnailGenerator
{
    public int Prepares { get; private set; }

    public int Generates { get; private set; }

    public bool FailGenerate { get; set; }

    /// An 8x8 RGBA tile of one red level, opaque.
    public static void SolidTile(byte red, Diligent.Image.Image outImage)
    {
        ArgumentNullException.ThrowIfNull(outImage);
        byte[] pixels = new byte[8 * 8 * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = red;
            pixels[i + 3] = 255;
        }

        outImage.ReplaceData(8, 8, Diligent.Image.PixelFormat.RGBA8, pixels);
    }

    public void AssetTypeNames(List<string> outNames) => outNames.Add("StubAsset");

    public Result Prepare(Instance instance, IFileSystem sources, ThumbnailPrepared outPrepared)
    {
        ArgumentNullException.ThrowIfNull(outPrepared);
        Prepares++;
        outPrepared.Header.Add(42);
        return Result.Ok;
    }

    public Result Generate(ReadOnlySpan<byte> payload, Diligent.Image.Image outImage)
    {
        Generates++;
        if (FailGenerate)
        {
            return Result.Fail(ErrorCode.Internal);
        }

        SolidTile(200, outImage);
        return Result.Ok;
    }
}

/// Covers the type it is made for; never driven, the STAGE owns Stage.
public sealed class StubSceneThumbnailGenerator : ISceneThumbnailGenerator
{
    private readonly string m_type;

    /// What it names a document's content by (nought: the cook's recipe hash does).
    private readonly ulong m_contentHash;

    public StubSceneThumbnailGenerator(string type, bool privateScene = false,
        ulong contentHash = 0)
    {
        m_type = type;
        NeedsPrivateScene = privateScene;
        m_contentHash = contentHash;
    }

    /// What its thumbnail shows (a scene's meshes), whose recipe hashes go into the file's name.
    public List<Guid> Shown { get; } = [];

    public bool NeedsPrivateScene { get; }

    public ulong ContentHash(Instance instance) => m_contentHash;

    public void Dependencies(Instance instance, List<Guid> outIds) => outIds.AddRange(Shown);

    public void AssetTypeNames(List<string> outNames) => outNames.Add(m_type);

    public ThumbnailStageStep Stage(Guid id, Scene scene, ResourceManager resources,
        ref ThumbnailFraming outFraming) => ThumbnailStageStep.Failed;

    public void Unstage(Scene scene)
    {
    }
}

/// A service over one known instance, a stub generator counting its calls, and a task pool to pump.
/// An EMPTY mount: the database scans it, and a null serializer factory stays uninvoked only when
/// the scan finds no envelopes.
///
/// THE KNOWN RECORD IS CREATED THROUGH THE GROUP. The Beef constructed an Instance directly, which
/// C# does not allow from outside the content module (the constructor is internal, as a record's
/// identity belongs to its database); CreateInstanceWithId is how the editor itself makes one.
public sealed class ThumbnailFixture : IDisposable
{
    /// `generatorHash` is what a GPU generator names the asset's content by (a document no builder
    /// cooks); nought leaves it to `hash`.
    public ThumbnailFixture(string cacheDir, ulong hash = 0x77, bool failGenerate = false,
        bool gpu = false, ulong generatorHash = 0)
    {
        Hash = hash;
        CacheDir = IoPath.Join(FileSystem.CurrentDirectory, cacheDir);
        _ = FileSystem.CreateDirectory(CacheDir);
        MountDir = IoPath.Join(FileSystem.CurrentDirectory, "scratch_thumbs_empty_mount");
        _ = FileSystem.CreateDirectory(MountDir);
        Mount = new NativeFileSystem(MountDir);
        // THE BEEF PASSED A NULL FACTORY HERE, on the ground that an empty mount never invokes one.
        // The C# database refuses a null (its constructor checks), so the fixture hands it the XML
        // one; the mount is still empty, so nothing is read through it either way.
        Db = new ContentDatabase(Mount, XmlSerializerFactory(), "asset");
        Known = gpu
            ? Guid.Parse("00003333-0000-0000-0000-000000004444")
            : Guid.Parse("00001111-0000-0000-0000-000000002222");
        Instance? known = Db.RootGroup.CreateInstanceWithId(Known, gpu ? "StubGpu" : "Stub",
            gpu ? "StubGpuAsset" : "StubAsset");
        Assert.NotNull(known);
        Instance = known;
        Tasks = new TaskPool(1);
        Light = Tasks.CreateLane("Light");
        if (gpu)
        {
            SceneGenerator = new StubSceneThumbnailGenerator("StubGpuAsset", false, generatorHash);
            Service.RegisterSceneGenerator(SceneGenerator);
        }
        else
        {
            Generator = new StubThumbnailGenerator { FailGenerate = failGenerate };
            Service.RegisterGenerator(Generator);
        }

        Service.Configure(CacheDir, id => (id == Known) ? Instance : null, Tasks, Light,
            id => (Shown != Guid.Empty) && (id == Shown) ? ShownHash : Hash, MountDir);
    }

    public string CacheDir { get; }

    public string MountDir { get; }

    public NativeFileSystem Mount { get; }

    public ContentDatabase Db { get; }

    public Instance Instance { get; }

    public TaskPool Tasks { get; }

    public TaskLane Light { get; }

    public ThumbnailService Service { get; } = new ThumbnailService();

    public Guid Known { get; }

    public int Prepares => Generator?.Prepares ?? 0;

    public int Generates => Generator?.Generates ?? 0;

    /// The content hash the service sees (0: not cooked yet).
    public ulong Hash { get; set; }

    /// An asset the GPU generator's document shows, and its recipe hash (0: not cooked yet); unset,
    /// every id reads Hash.
    public Guid Shown { get; set; }

    public ulong ShownHash { get; set; }

    /// The GPU generator, borrowed from the service; null for a CPU fixture.
    public StubSceneThumbnailGenerator? SceneGenerator { get; }

    /// The CPU generator, borrowed from the service; null for a GPU fixture.
    public StubThumbnailGenerator? Generator { get; }

    /// Pumps the light lane to completion; bounded so a hang fails.
    public void PumpLight()
    {
        for (int guard = 0; guard < 8; guard++)
        {
            // Waits for the lane's tasks, then hands them back.
            Tasks.Finish();
            if (Tasks.InFlight == 0)
            {
                break;
            }
        }
    }

    /// Stops the service and the pool. THE CACHE FOLDER STAYS, as it did with the Beef's fixture:
    /// a case makes two fixtures over one folder to check that a thumbnail's file serves the second
    /// session, so a fixture that swept the folder would be deleting the very thing under test. Each
    /// case clears its own folder before the first fixture.
    public void Dispose()
    {
        Service.Reset();
        Tasks.Dispose();
    }
}
