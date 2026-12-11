using System;
using System.Collections.Generic;
using Diligent.Pipeline.Importer;
using Diligent.VFS;
using Xunit;

namespace Diligent.ModelImporter.Tests;

/// A part's facts in the import window: read from the model the importer's worker read, a part
/// matched to the model by the name its plan gives it; nothing without that read.
[Collection("ModelImporter")]
public sealed class ModelPartFactsTests
{
    [Fact]
    public void APartsFactsComeFromTheImportersReadOfTheFile()
    {
        string root = DataRoot.FindDataRoot();
        Assert.True(root.Length != 0);
        string fox = DataRoot.DataPath(root, "Tests/Models/FoxNested/glTF/Fox.gltf");
        ModelFileImporter importer = new ModelFileImporter();
        object? prepared = importer.PrepareOnWorker(fox);
        Assert.NotNull(prepared);
        ImportOptions options = importer.CreateOptions();
        ImportPlan plan = new ImportPlan();
        importer.DescribeImport(fox, options, prepared, plan);
        ImportPlanEntry? texture = EntryOf(plan, ImportResourceKind.Texture);
        ImportPlanEntry? material = EntryOf(plan, ImportResourceKind.Material);
        ImportPlanEntry? mesh = EntryOf(plan, ImportResourceKind.Mesh);
        ImportPlanEntry? skeleton = EntryOf(plan, ImportResourceKind.Skeleton);
        ImportPlanEntry? clip = EntryOf(plan, ImportResourceKind.AnimationClip);
        Assert.True((texture != null) && (material != null) && (mesh != null)
            && (skeleton != null) && (clip != null));

        List<ImportPartFact> facts = [];
        importer.DescribePart(fox, options, prepared, texture, facts);
        Assert.Equal("1024 × 1024", FactOf(facts, "Size"));
        Assert.Equal($"{material.SourceName} (base colour)", FactOf(facts, "Used by"));

        facts.Clear();
        importer.DescribePart(fox, options, prepared, material, facts);
        Assert.Equal("PBR, metallic and roughness", FactOf(facts, "Shading"));
        Assert.Equal($"{texture.SourceName} (base colour)", FactOf(facts, "Textures"));
        Assert.Equal($"{mesh.SourceName}, part 1", FactOf(facts, "Used by"));

        facts.Clear();
        importer.DescribePart(fox, options, prepared, mesh, facts);
        Assert.Equal("Yes", FactOf(facts, "Skinned"));
        Assert.Equal("1", FactOf(facts, "Parts"));
        Assert.Equal($"{material.SourceName}, 576 triangles", FactOf(facts, "Part 1"));
        Assert.Equal("576", FactOf(facts, "Triangles"));

        facts.Clear();
        importer.DescribePart(fox, options, prepared, skeleton, facts);
        Assert.Equal("24", FactOf(facts, "Bones"));

        facts.Clear();
        importer.DescribePart(fox, options, prepared, clip, facts);
        Assert.EndsWith(" s", FactOf(facts, "Length"), StringComparison.Ordinal);

        // Without the read there is nothing to say, rather than a second read of the file.
        facts.Clear();
        importer.DescribePart(fox, options, null, mesh, facts);
        Assert.Empty(facts);
    }

    [Fact]
    public void ACountIsGroupedByThousands()
    {
        Assert.Equal("0", ModelFileImporter.Grouped(0));
        Assert.Equal("576", ModelFileImporter.Grouped(576));
        Assert.Equal("4,992", ModelFileImporter.Grouped(4992));
        Assert.Equal("1,234,567", ModelFileImporter.Grouped(1234567));
    }

    private static string FactOf(List<ImportPartFact> facts, string label)
    {
        foreach (ImportPartFact fact in facts)
        {
            if (string.Equals(fact.Label, label, StringComparison.Ordinal))
            {
                return fact.Value;
            }
        }

        return string.Empty;
    }

    private static ImportPlanEntry? EntryOf(ImportPlan plan, ImportResourceKind kind)
    {
        foreach (ImportPlanEntry entry in plan.Entries)
        {
            if (entry.Kind == kind)
            {
                return entry;
            }
        }

        return null;
    }
}
