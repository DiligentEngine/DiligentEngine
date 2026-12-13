using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Navigation.Tests;

/// A cooked navigation zone built into the loaded mesh a component binds.
public class NavigationResourceTests
{
    /// The type name an instance stores. Spelled out, because that string IS the format.
    private const string ZoneTypeName = "Navigation.NavigationZoneSource";

    /// The cooked zone registers by name: left out, a cooked zone reads back as nothing.
    [Fact]
    public void TheCookedZoneIsRegistered()
    {
        SerializableRegistry registry = new SerializableRegistry();
        NavigationResources.RegisterAll(registry);
        Assert.True(registry.IsRegistered(NavigationZoneSource.StableTypeId));
        Assert.Equal(1, registry.Count);
    }

    [Fact]
    public void ACookedZoneLoadsItsNavmeshAndPaths()
    {
        using Fixture fixture = new Fixture("scratch_nav_zone");

        List<byte> blob = [];
        BakeGround(blob);
        Guid id = fixture.CookZone("zone", CollectionsMarshal.AsSpan(blob));

        Proxy<NavigationZoneResource> zone = fixture.Manager.Bind<NavigationZoneResource>(id);
        Assert.NotNull(zone.Get);
        Assert.Equal(ResourceState.Ready, zone.State);
        Assert.True(zone.Get!.IsValid);
        Assert.True(MathF.Abs(zone.Get!.Mesh.BakedAgentRadius - 0.6f) < 0.001f);

        // The whole point: the bound mesh answers queries.
        using NavigationMeshQuery query = new NavigationMeshQuery(zone.Get!.Mesh);
        Assert.True(query.IsValid);
        NavigationPath path = new NavigationPath();
        Assert.True(query.FindPath(new Float3(-8, 0, -8), new Float3(8, 0, 8), path).IsOk);
        Assert.True(path.Complete);
    }

    /// A blob that will not load leaves the zone INVALID and the product still built, so the
    /// bind resolves and the subsystem skips that zone rather than the whole load failing.
    [Fact]
    public void AMalformedBlobStillBuildsAnInvalidZone()
    {
        using Fixture fixture = new Fixture("scratch_nav_zone_bad");

        byte[] garbage =
            [0xDE, 0xAD, 0xBE, 0xEF, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
        Guid id = fixture.CookZone("broken", garbage);

        Proxy<NavigationZoneResource> zone = fixture.Manager.Bind<NavigationZoneResource>(id);
        Assert.NotNull(zone.Get);
        Assert.False(zone.Get!.IsValid, "and holds no navmesh");
    }

    [Fact]
    public void AnEmptyBlobBuildsAnInvalidZone()
    {
        using Fixture fixture = new Fixture("scratch_nav_zone_empty");
        Guid id = fixture.CookZone("empty", default);

        Proxy<NavigationZoneResource> zone = fixture.Manager.Bind<NavigationZoneResource>(id);
        Assert.NotNull(zone.Get);
        Assert.False(zone.Get!.IsValid);
    }

    /// A ground quad, wound so both triangles face up.
    private static void BakeGround(List<byte> outBlob)
    {
        List<Float3> verts = [];
        List<uint> indices = [];
        NavigationFixture.AddGround(verts, indices, -10, 10, -10, 10);
        Assert.True(NavigationMeshBuilder.Build(verts.ToArray(), indices.ToArray(),
            new NavigationBakeParams(), outBlob).IsOk);
    }

    /// A scratch mount, a database and the zone factory.
    ///
    /// DISPOSABLE where the Beef had a destructor, and each case takes its own folder, since
    /// xunit runs classes in parallel.
    private sealed class Fixture : IDisposable
    {
        private readonly string m_root;

        public Fixture(string root)
        {
            m_root = root;
            _ = RemoveDirectoryRecursive(m_root);
            _ = CreateDirectory(m_root);

            // Its own registry rather than the global one, so a test states exactly which
            // types it expects to resolve.
            NavigationResources.RegisterAll(Serializables);

            Mount = new NativeFileSystem(m_root);
            Factory = (stream, mode) => new BinarySerializerContext(stream, mode);
            Database = new ContentDatabase(Mount, Factory, "asset", Serializables);
            Manager = new ResourceManager(Database);
            NavigationResources.AddFactories(Manager, Zones);
        }

        public NativeFileSystem Mount { get; }

        public SerializerFactory Factory { get; }

        public SerializableRegistry Serializables { get; } = new SerializableRegistry();

        public ContentDatabase Database { get; }

        public ResourceManager Manager { get; }

        public NavigationZoneFactory Zones { get; } = new NavigationZoneFactory();

        public Guid CookZone(string name, ReadOnlySpan<byte> blob)
        {
            Instance instance = Database.RootGroup.CreateInstance(name, ZoneTypeName)!;
            NavigationZoneSource record = new NavigationZoneSource();
            foreach (byte b in blob)
            {
                record.NavMeshBlob.Add(b);
            }

            _ = instance.WriteObject(record);
            return instance.Id;
        }

        public void Dispose()
        {
            // The manager alone: neither the database nor the mount is disposable.
            Manager.Dispose();
            _ = RemoveDirectoryRecursive(m_root);
        }
    }
}
