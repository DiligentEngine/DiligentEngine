using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Models.Resource;
using Diligent.Physics.Pipeline;
using Diligent.Pipeline.Importer;
using Diligent.Xml;
using Diligent.Xml.Serialization;
using Xunit;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.ModelImporter.Tests;

/// Physics' collision shapes in a model import, a contributor's part: its settings beside the
/// model's, its parts in the plan, and its shapes recorded in the manifest. Registered for a test
/// and taken out after it, so the other tests import with no contributor.
[Collection("ModelImporter")]
public sealed class ModelCollisionImportTests
{
    /// A static mesh gets a shape, a skinned one none, because a shape cooked from the bind pose
    /// is wrong the moment anything animates. With physics gone, a reimport keeps the shapes the
    /// model has and the settings that made them, for when it is back.
    [Fact]
    public void PhysicsCollisionIsAContributorsSettingsPartsAndShapesKeptWhileItIsGone()
    {
        PhysicsModelContributors.Register();
        try
        {
            using ImportFixture fixture = new ImportFixture("scratch_model_collision");
            string dropped = fixture.WriteDroppedFile("character.glb", "x");
            ModelFileImporter importer = new ModelFileImporter();

            ImportOptions options = importer.CreateOptions();

            // Its settings sit beside the model's own, under its id, found by label as the
            // model's are.
            Assert.NotNull(options.Added(PhysicsModelContributors.Id));
            List<ImportSetting> settings = [];
            options.GetSettings(settings);
            Assert.Equal(11, settings.Count);
            Assert.True(options.FindSetting("Generate collision", out _));
            ImportSetting? generate = options.FindBoolSetting("GenerateCollision");
            ImportSetting? convex = options.FindBoolSetting("CollisionConvex");
            Assert.NotNull(generate);
            Assert.NotNull(convex);
            Assert.False((bool)generate.Value.GetValue()!, "opt in");
            generate.Value.SetValue(true);
            convex.Value.SetValue(true);

            // Its parts in the plan, under its registered kind, with what each is: one, for the
            // static mesh.
            Assert.True(ImportResourceKinds.Find(PhysicsModelContributors.Id,
                out ImportResourceKind collision));
            Assert.Equal("Collision", collision.Label());
            LoadedModel prepared = new LoadedModel();
            ModelFixture.Character(prepared.Model);
            ImportPlan plan = new ImportPlan();
            importer.DescribeImport(dropped, options, prepared, plan);
            ImportPlanEntry? shape = null;
            int shapes = 0;
            foreach (ImportPlanEntry entry in plan.Entries)
            {
                if (entry.Kind == collision)
                {
                    shape = entry;
                    shapes++;
                }
            }

            Assert.Equal(1, shapes);
            Assert.NotNull(shape);
            Assert.EndsWith(".collision", shape.SourceName, StringComparison.Ordinal);
            List<ImportPartFact> facts = [];
            importer.DescribePart(dropped, options, prepared, shape, facts);
            Assert.Equal("Convex hull", FactOf(facts, "Shape"));
            Assert.False(string.IsNullOrEmpty(FactOf(facts, "Triangles")));

            // The import makes a shape for the static mesh, recorded under the contributor's id.
            Result<Instance> imported = importer.Import(dropped, fixture.Context,
                fixture.RootGroup, options, prepared, null);
            Assert.True(imported.IsOk);
            ModelManifestAsset? manifest = ImportFixture.ReadManifest(imported.Value);
            Assert.NotNull(manifest);
            ModelManifestSource source = manifest.Manifest;
            Assert.Equal(1, source.ExtraCount);
            Assert.Equal(PhysicsModelContributors.Id, source.ExtraContributor[0]);
            int mesh = source.ExtraMesh[0];
            Assert.False(source.MeshSkinned[mesh]);
            Instance? instance = fixture.Db.GetInstance(source.ExtraGuid[0]);
            Assert.NotNull(instance);
            CollisionShapeAsset? asset = instance.ReadObject() as CollisionShapeAsset;
            Assert.NotNull(asset);
            Assert.Equal(source.MeshGuid[mesh], asset.SourceMesh);
            Assert.Equal(CollisionCookKind.ConvexHull, asset.Cook);
            string recorded = options.SettingsText();
            Assert.Contains("GenerateCollision=true\n", recorded, StringComparison.Ordinal);

            // Physics gone (a project that turned it off): no setting, no part, and a reimport
            // keeps the shapes the model has and the settings that made them.
            PhysicsModelContributors.Unregister();
            ImportOptions without = importer.CreateOptions();
            without.ReadSettingsText(recorded);
            Assert.False(without.FindSetting("Generate collision", out _));
            Assert.Contains("GenerateCollision=true\n", without.SettingsText(),
                StringComparison.Ordinal);
            LoadedModel again = new LoadedModel();
            ModelFixture.Character(again.Model);
            ImportPlan plain = new ImportPlan();
            importer.DescribeImport(dropped, without, again, plain);
            foreach (ImportPlanEntry entry in plain.Entries)
            {
                Assert.True((byte)entry.Kind < (byte)ImportResourceKind.FirstRegistered);
            }

            Result<Instance> reimported = importer.Import(dropped, fixture.Context,
                fixture.RootGroup, without, again, null);
            Assert.True(reimported.IsOk);
            ModelManifestAsset? kept = ImportFixture.ReadManifest(reimported.Value);
            Assert.NotNull(kept);
            Assert.Equal(1, kept.Manifest.ExtraCount);
            Assert.Equal(PhysicsModelContributors.Id, kept.Manifest.ExtraContributor[0]);
            Assert.Equal(source.ExtraGuid[0], kept.Manifest.ExtraGuid[0]);
            Assert.Equal(source.MeshGuid[mesh],
                kept.Manifest.MeshGuid[kept.Manifest.ExtraMesh[0]]);
        }
        finally
        {
            PhysicsModelContributors.Unregister();
        }
    }

    /// A manifest from before version 4 had its collision shapes in a list beside its meshes; they
    /// read as the collision contributor's records (a nil one is no shape).
    [Fact]
    public void AManifestFromBeforeVersion4ReadsItsCollisionShapesAsTheContributorsRecords()
    {
        Guid shapeId = new Guid(0x5a1f0c2e, 0, 0x4000, 0x80, 0, 0, 0, 0, 0, 0, 0xc1);
        ModelManifestSource record = new ModelManifestSource();

        // The old list is written as this one, its ids taken for the shapes'.
        record.MeshGuid.Add(shapeId);
        record.MeshGuid.Add(Guid.Empty);
        record.MeshSkinned.Add(false);
        record.MeshSkinned.Add(false);
        record.MeshMaterial.Add(-1);
        record.MeshMaterial.Add(-1);
        string text;
        {
            XmlSerializer writer = new XmlSerializer();
            Serialize(writer, (ISerializable)record);
            text = writer.GetOutput();
        }

        // The same text as version 3 wrote it: its collision list where the field stood.
        int start = text.IndexOf("<array name=\"meshGuid\"", StringComparison.Ordinal);
        Assert.True(start >= 0, text);
        int end = text.IndexOf("</array>", start, StringComparison.Ordinal) + "</array>".Length;
        string shapes = text[start..end].Replace("meshGuid", "collisionGuid",
            StringComparison.Ordinal);
        int slot = text.IndexOf("<array name=\"meshMaterialSlot\"", StringComparison.Ordinal);
        Assert.True(slot >= 0, text);
        string older = text.Insert(slot, shapes);
        string versioned = "<u32 name=\"version\">4</u32>";
        Assert.True(older.Contains(versioned, StringComparison.Ordinal), text);
        older = older.Replace(versioned, "<u32 name=\"version\">3</u32>",
            StringComparison.Ordinal);

        XmlDocument document = new XmlDocument();
        Assert.True(document.Parse(older).IsOk(), older);
        XmlSerializer reader = new XmlSerializer(document);
        ModelManifestSource back = new ModelManifestSource();
        Serialize(reader, (ISerializable)back);
        Assert.True(reader.IsOk, older);
        Assert.True(back.ExtraCount == 1, older);
        Assert.Equal(ModelManifestSource.FormerCollisionContributor, back.ExtraContributor[0]);
        Assert.Equal(0, back.ExtraMesh[0]);
        Assert.Equal(shapeId, back.ExtraGuid[0]);
        Assert.Empty(back.CollisionGuid);
    }

    private static string? FactOf(List<ImportPartFact> facts, string label)
    {
        foreach (ImportPartFact fact in facts)
        {
            if (fact.Label == label)
            {
                return fact.Value;
            }
        }

        return null;
    }
}
