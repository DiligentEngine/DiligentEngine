using System;
using Diligent.Core.IO;
using Diligent.Geometry;
using static Diligent.Xml.Serialization.XmlFormat;
using Xunit;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Materials.Tests;

/// The per material preview choice and the shapes it indexes.
///
/// THE BEEF ALSO HAD A CASE for a preferences file written before the page moved from Editor.Scene,
/// which its registration rescued with two type renames. Decision 5's clean break means no payload
/// of the Beef's reads here, so the renames are gone and so is the case.
public class MaterialPreviewPrefsTests
{
    [Fact]
    public void ThePreviewChoiceRoundTripsThroughTheSettingsStore()
    {
        MaterialsEditorSerializables.Register();
        Guid matA = new Guid(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2);
        Guid matB = new Guid(3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 4);
        Guid mesh = new Guid(5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 6);

        SettingsStore store = new SettingsStore();

        // Nothing saved: false, the outs untouched.
        uint shape = 7;
        Guid meshOut = Guid.Empty;
        Assert.False(MaterialPreviewPrefs.Load(store, matA, ref shape, ref meshOut));
        Assert.Equal(7u, shape);

        Assert.True(MaterialPreviewPrefs.Save(store, matA, 3, Guid.Empty));
        Assert.True(MaterialPreviewPrefs.Save(store, matB, 0, mesh));
        Assert.False(MaterialPreviewPrefs.Save(store, Guid.Empty, 1, Guid.Empty));
        Assert.False(MaterialPreviewPrefs.Save(null, matA, 1, Guid.Empty));

        Assert.True(MaterialPreviewPrefs.Load(store, matA, ref shape, ref meshOut));
        Assert.Equal(3u, shape);
        Assert.Equal(Guid.Empty, meshOut);
        Assert.True(MaterialPreviewPrefs.Load(store, matB, ref shape, ref meshOut));
        Assert.Equal(0u, shape);
        Assert.Equal(mesh, meshOut);

        // A second save updates in place.
        Assert.True(MaterialPreviewPrefs.Save(store, matA, 4, mesh));
        Assert.Equal(2, store.Section<MaterialPreviewSettings>().Prefs.Count);

        Diligent.Core.Serialization.SerializerFactory factory = XmlSerializerFactory();
        MemoryStream buffer = new MemoryStream();
        Assert.True(store.Save(buffer, factory).IsOk);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        SettingsStore loaded = new SettingsStore();
        Assert.True(loaded.Load(buffer, factory).IsOk);
        Assert.True(MaterialPreviewPrefs.Load(loaded, matA, ref shape, ref meshOut));
        Assert.Equal(4u, shape);
        Assert.Equal(mesh, meshOut);
    }

    [Fact]
    public void EveryPreviewShapeBuildsAMeshAndOutOfRangeIsTheSphere()
    {
        for (uint i = 0; i < (uint)MaterialPreviewShapes.Names.Length; i++)
        {
            StaticMesh mesh = MaterialPreviewShapes.Build(i);
            Assert.True(mesh.VertexCount > 0);
        }

        StaticMesh sphere = MaterialPreviewShapes.Build(0);
        StaticMesh fallback = MaterialPreviewShapes.Build(99);
        Assert.Equal(sphere.VertexCount, fallback.VertexCount);
    }
}
