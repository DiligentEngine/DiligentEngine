using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Pipeline.Importer;
using Xunit;

namespace Diligent.ModelImporter.Tests;

/// The review dialog's data: what an import WOULD create, and what a decision about it does.
[Collection("ModelImporter")]
public sealed class ModelDescribeImportTests
{
    /// Everything is offered enabled under its own name, and an unfiltered import then creates an
    /// instance for EVERY entry: the plan and the fan out are the same list.
    [Fact]
    public void ThePlanListsTheFanOutAndTheImportMatchesIt()
    {
        using ImportFixture fixture = new ImportFixture("scratch_model_describe");
        string dropped = fixture.WriteDroppedFile("character.glb", "x");

        LoadedModel prepared = new LoadedModel();
        ModelFixture.Character(prepared.Model);

        ModelFileImporter importer = new ModelFileImporter();
        ImportPlan plan = new ImportPlan();
        importer.DescribeImport(dropped, null, prepared, plan);
        Assert.False(plan.IsEmpty);

        foreach (ImportPlanEntry entry in plan.Entries)
        {
            Assert.True(entry.Enabled);
            Assert.Equal(entry.SourceName, entry.TargetName);
        }

        Assert.Equal(2, CountOf(plan, ImportResourceKind.Mesh));
        Assert.Equal(2, CountOf(plan, ImportResourceKind.Texture));
        Assert.Equal(1, CountOf(plan, ImportResourceKind.Material));
        Assert.Equal(1, CountOf(plan, ImportResourceKind.Skeleton));
        Assert.Equal(1, CountOf(plan, ImportResourceKind.AnimationClip));

        foreach (ImportPlanEntry entry in plan.Entries)
        {
            Assert.True((byte)entry.Kind < (byte)ImportResourceKind.FirstRegistered,
                "no contributor here");
        }

        Result<Instance> imported = importer.Import(dropped, fixture.Context, fixture.RootGroup,
            null, prepared, null);
        Assert.True(imported.IsOk);
        Group group = imported.Value.OwningGroup;
        foreach (ImportPlanEntry entry in plan.Entries)
        {
            Assert.True(group.GetInstance(entry.SourceName) != null, entry.SourceName);
        }
    }

    /// A decision reaches the fan out: an unchecked clip is not created, a renamed mesh lands under
    /// the new name only, and the manifest keeps the shape of what survived.
    ///
    /// Then the memory: the manifest STORED the decisions, and merging them onto a fresh plan
    /// reproduces them, so a re-import does not ask again what was already settled.
    [Fact]
    public void ASelectionFiltersAndRenamesAndIsRememberedForNextTime()
    {
        using ImportFixture fixture = new ImportFixture("scratch_model_selection");
        string dropped = fixture.WriteDroppedFile("character.glb", "x");

        LoadedModel prepared = new LoadedModel();
        ModelFixture.Character(prepared.Model);

        ModelFileImporter importer = new ModelFileImporter();
        ModelImportOptions options = new ModelImportOptions();
        importer.DescribeImport(dropped, options, prepared, options.Selection);

        string meshSource = string.Empty;
        foreach (ImportPlanEntry entry in options.Selection.Entries)
        {
            if (entry.Kind == ImportResourceKind.AnimationClip)
            {
                entry.Enabled = false;
            }

            if ((entry.Kind == ImportResourceKind.Mesh) && (meshSource.Length == 0))
            {
                meshSource = entry.SourceName;
                entry.TargetName = "hero.mesh";
            }
        }

        Assert.True(meshSource.Length != 0);

        Group target = fixture.RootGroup.CreateGroup("filtered")!;
        Result<Instance> imported = importer.Import(dropped, fixture.Context, target, options,
            prepared, null);
        Assert.True(imported.IsOk);

        Group group = imported.Value.OwningGroup;
        Assert.NotNull(group.GetInstance("hero.mesh"));
        Assert.Null(group.GetInstance(meshSource));
        foreach (Instance instance in group.Instances)
        {
            Assert.NotEqual("Diligent.Animation.Pipeline.AnimationClipAsset", instance.TypeName);
        }

        ModelManifestAsset? manifest = ImportFixture.ReadManifest(imported.Value);
        Assert.NotNull(manifest);

        // Still selected.
        Assert.NotEqual(Guid.Empty, manifest.Manifest.SkeletonGuid);
        Assert.Empty(manifest.Manifest.AnimationGuid);
        Assert.NotEqual(Guid.Empty, manifest.Manifest.MeshGuid[0]);

        ImportPlan stored = new ImportPlan();
        importer.StoredSelection(target, dropped, stored);
        Assert.False(stored.IsEmpty);

        ImportPlan fresh = new ImportPlan();
        importer.DescribeImport(dropped, null, prepared, fresh);
        fresh.MergeStoredSelection(stored);

        bool sawRenamedMesh = false;
        foreach (ImportPlanEntry entry in fresh.Entries)
        {
            if (entry.Kind == ImportResourceKind.AnimationClip)
            {
                Assert.False(entry.Enabled);
            }

            if (string.Equals(entry.SourceName, meshSource, StringComparison.Ordinal))
            {
                sawRenamedMesh = true;
                Assert.Equal("hero.mesh", entry.TargetName);
            }
        }

        Assert.True(sawRenamedMesh);
    }

    private static int CountOf(ImportPlan plan, ImportResourceKind kind)
    {
        int count = 0;
        foreach (ImportPlanEntry entry in plan.Entries)
        {
            if (entry.Kind == kind)
            {
                count++;
            }
        }

        return count;
    }
}
