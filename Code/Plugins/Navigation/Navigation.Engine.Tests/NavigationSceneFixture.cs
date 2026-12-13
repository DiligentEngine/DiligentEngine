using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Navigation.Tests;

/// A scratch mount, a database and the zone factory: the real cook and resolve stack, so a
/// scene's zone is the same product the runtime would load.
///
/// DISPOSABLE where the Beef had a destructor, and each case takes its own folder, since xunit
/// runs classes in parallel.
public sealed class NavigationSceneFixture : IDisposable
{
    private const string ZoneTypeName = "Navigation.NavigationZoneSource";

    private readonly string m_root;

    public NavigationSceneFixture(string root)
    {
        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);

        Serializables = new SerializableRegistry();
        NavigationResources.RegisterAll(Serializables);

        Mount = new NativeFileSystem(m_root);
        Serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(Mount, Serializers, "asset", Serializables);
        Manager = new ResourceManager(Database);
        Zones = new NavigationZoneFactory();

        NavigationResources.AddFactories(Manager, Zones);
    }

    public NativeFileSystem Mount { get; }

    public SerializerFactory Serializers { get; }

    public SerializableRegistry Serializables { get; }

    public ContentDatabase Database { get; }

    public ResourceManager Manager { get; }

    public NavigationZoneFactory Zones { get; }

    /// A ground quad `half` from its centre each way (twenty by twenty by default), wound so
    /// both triangles face up.
    public static void BakeGround(List<byte> outBlob, float half = 10.0f)
    {
        Float3[] vertices =
        [
            new Float3(-half, 0, -half),
            new Float3(half, 0, -half),
            new Float3(half, 0, half),
            new Float3(-half, 0, half),
        ];
        uint[] indices = [0, 3, 2, 0, 2, 1];

        Assert.True(NavigationMeshBuilder.Build(vertices, indices, new NavigationBakeParams(),
            outBlob).IsOk);
    }

    /// Cooks the ground zone and answers its identity.
    public Guid CookGroundZone(string name)
    {
        Instance? instance = Database.RootGroup.CreateInstance(name, ZoneTypeName);
        Assert.NotNull(instance);
        WriteGroundZone(instance!.Id, 10.0f);
        return instance.Id;
    }

    /// Bakes the ground at `half` into the zone `id` (a re-bake, when it was cooked before).
    public void WriteGroundZone(Guid id, float half)
    {
        List<byte> blob = [];
        BakeGround(blob, half);
        NavigationZoneSource record = new NavigationZoneSource();
        record.NavMeshBlob.AddRange(blob);
        _ = Database.GetInstance(id)?.WriteObject(record);
    }

    public void Dispose()
    {
        Manager.Dispose();
        _ = RemoveDirectoryRecursive(m_root);
    }
}
