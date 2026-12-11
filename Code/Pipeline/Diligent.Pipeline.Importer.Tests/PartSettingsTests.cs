using Xunit;

namespace Diligent.Pipeline.Importer.Tests;

/// A part's own settings (ImportPlanEntry.Settings): one object the plan's copies share, taken onto
/// a fresh plan from a stored one, and what the import reads for that part.
public sealed class PartSettingsTests
{
    [Fact]
    public void APartsSettingsAreSharedTakenOntoAFreshPlanAndReadForThatPartOnly()
    {
        // A PLAIN object where the Beef had a RefCounted whose references the entries held: the
        // collector decides when it goes, so the case keeps the sharing and drops the counting.
        LidSettings settings = new LidSettings();
        ImportPlan stored = new ImportPlan();
        ImportPlanEntry kept = new ImportPlanEntry(ImportResourceKind.Mesh, "Lid", "Lid");
        kept.SetSettings(settings);
        stored.Add(kept);
        Assert.Same(settings, kept.Settings);

        ImportOptions options = new ImportOptions();
        options.Selection.Add(new ImportPlanEntry(ImportResourceKind.Mesh, "Lid", "Lid"));
        options.Selection.Add(new ImportPlanEntry(ImportResourceKind.Mesh, "Box", "Box"));
        Assert.Null(options.SelectionSettings(ImportResourceKind.Mesh, "Lid"));
        options.Selection.MergeStoredSelection(stored);
        Assert.Same(settings, options.SelectionSettings(ImportResourceKind.Mesh, "Lid"));
        Assert.Null(options.SelectionSettings(ImportResourceKind.Mesh, "Box"));
        Assert.Null(options.SelectionSettings(ImportResourceKind.Texture, "Lid"));
        Assert.Null(options.SelectionSettings(ImportResourceKind.Mesh, "Hinge"));

        // Let go by one, still the other's.
        kept.SetSettings(null);
        Assert.Null(kept.Settings);
        LidSettings? shared =
            options.SelectionSettings(ImportResourceKind.Mesh, "Lid") as LidSettings;
        Assert.NotNull(shared);
        shared.Open = true;
        Assert.True(shared.Open);
    }

    private sealed class LidSettings
    {
        public bool Open;
    }
}
