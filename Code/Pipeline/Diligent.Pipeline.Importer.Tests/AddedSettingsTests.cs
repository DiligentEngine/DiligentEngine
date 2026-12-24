using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Xml;
using Diligent.Xml.Serialization;
using Xunit;

namespace Diligent.Pipeline.Importer.Tests;

/// Settings added beside an importer's own (a plugin's part of an import), and the kinds of part
/// registered beside the built-in ones.
public sealed class AddedSettingsTests
{
    [Fact]
    public void SettingsAddedBesideTheImportersAreFoundWrittenAndCopiedWithThem()
    {
        TestImportOptions options = new TestImportOptions();
        List<ImportSetting> settings = [];
        options.GetSettings(settings);
        Assert.Equal(2, settings.Count);
        TestAddedSettings added = new TestAddedSettings();
        options.AddSettings("test.added", added);
        Assert.Same(added, options.Added("test.added"));
        Assert.Null(options.Added("test.other"));

        // One list, the importer's first, each found by its label or its name, owner and all.
        settings.Clear();
        options.GetSettings(settings);
        Assert.Equal(3, settings.Count);
        Assert.Same(added, settings[2].Owner);
        Assert.True(options.FindSetting("gamma RAY", out ImportSetting gamma));
        Assert.Same(added, gamma.Owner);
        Assert.True(options.FindSettingNamed("Gamma", out ImportSetting named));
        Assert.Same(added, named.Owner);
        Assert.Equal("Gamma", named.Name);
        ImportSetting? flag = options.FindBoolSetting("Gamma");
        Assert.NotNull(flag);
        Assert.Same(added, flag.Value.Owner);
        flag.Value.SetValue(true);
        Assert.True(added.Gamma);
        options.Alpha = true;

        // As text with the importer's, and read back into fresh options that have the same added.
        string text = options.SettingsText();
        Assert.Contains("Alpha=true\n", text, System.StringComparison.Ordinal);
        Assert.Contains("Gamma=true\n", text, System.StringComparison.Ordinal);
        TestImportOptions read = new TestImportOptions();
        TestAddedSettings readAdded = new TestAddedSettings();
        read.AddSettings("test.added", readAdded);
        read.ReadSettingsText(text);
        Assert.True(read.Alpha);
        Assert.True(readAdded.Gamma);

        // Options without the added settings keep their line and write it back as it was.
        TestImportOptions without = new TestImportOptions();
        without.ReadSettingsText(text);
        Assert.True(without.Alpha);
        Assert.False(without.FindSetting("Gamma ray", out _));
        Assert.Contains("Gamma=true\n", without.SettingsText(), System.StringComparison.Ordinal);

        // Copied along with the importer's.
        TestImportOptions copy = new TestImportOptions();
        TestAddedSettings copyAdded = new TestAddedSettings();
        copy.AddSettings("test.added", copyAdded);
        Assert.True(copy.CopySettingsFrom(options));
        Assert.True(copy.Alpha);
        Assert.True(copyAdded.Gamma);

        // Added again under the same id: replaced, not listed twice.
        TestAddedSettings again = new TestAddedSettings();
        copy.AddSettings("test.added", again);
        Assert.Same(again, copy.Added("test.added"));
        settings.Clear();
        copy.GetSettings(settings);
        Assert.Equal(3, settings.Count);
    }

    [Fact]
    public void ARegisteredKindHasItsLabelKeepsItsValueAndAStoredPlanNamesItById()
    {
        ImportResourceKind kind = ImportResourceKinds.Register("test.kind", "Widgets", "Widget");
        Assert.True((byte)kind >= (byte)ImportResourceKind.FirstRegistered);
        Assert.Equal("Widgets", kind.Label());
        Assert.Equal("Widget", kind.ItemName());
        Assert.True(ImportResourceKinds.Register("test.kind", "Widgets", "Widget") == kind,
            "once");
        Assert.Contains(kind, InOrder());

        ImportPlan plan = new ImportPlan();
        plan.Add(new ImportPlanEntry(ImportResourceKind.Mesh, "Crate", "Crate"));
        ImportPlanEntry lid = new ImportPlanEntry(kind, "Crate.widget", "Lid")
        {
            Enabled = false,
        };
        plan.Add(lid);
        string text = WritePlan(plan);

        ImportPlan back = ReadPlan(text);
        Assert.Equal(2, back.Entries.Count);
        Assert.Equal(kind, back.Entries[1].Kind);
        Assert.Equal("Lid", back.Entries[1].TargetName);
        Assert.False(back.Entries[1].Enabled);

        // Unregistered (its plugin gone): no label, not listed, and a stored plan leaves its
        // entries out.
        Assert.True(ImportResourceKinds.Unregister("test.kind"));
        Assert.Null(ImportResourceKinds.Info(kind));
        Assert.DoesNotContain(kind, InOrder());
        ImportPlan without = ReadPlan(text);
        Assert.Single(without.Entries);
        Assert.Equal(ImportResourceKind.Mesh, without.Entries[0].Kind);

        // Registered again: the same value.
        Assert.Equal(kind, ImportResourceKinds.Register("test.kind", "Widgets", "Widget"));
        _ = ImportResourceKinds.Unregister("test.kind");
    }

    /// Kind 5 was a model's collision shapes before they were a registered kind: a stored plan's 5
    /// reads as the kind registered under their id, and is left out while none is.
    [Fact]
    public void AStoredPlansFormerCollisionKindReadsAsTheKindRegisteredForIt()
    {
        ImportPlan plan = new ImportPlan();
        ImportPlanEntry old = new ImportPlanEntry((ImportResourceKind)5, "Crate.collision",
            "Crate.collision")
        {
            Enabled = false,
        };
        plan.Add(old);
        string text = WritePlan(plan);

        ImportPlan without = ReadPlan(text);
        Assert.True(without.Entries.Count == 0, "nothing registered for it");

        ImportResourceKind kind = ImportResourceKinds.Register(
            ImportResourceKinds.FormerCollisionKindId, "Collision", "Collision shape");
        try
        {
            ImportPlan back = ReadPlan(text);
            Assert.Single(back.Entries);
            Assert.Equal(kind, back.Entries[0].Kind);
            Assert.False(back.Entries[0].Enabled);
        }
        finally
        {
            _ = ImportResourceKinds.Unregister(ImportResourceKinds.FormerCollisionKindId);
        }
    }

    private static List<ImportResourceKind> InOrder()
    {
        List<ImportResourceKind> kinds = [];
        ImportResourceKinds.InOrder(kinds);
        return kinds;
    }

    private static string WritePlan(ImportPlan plan)
    {
        XmlSerializer writer = new XmlSerializer();
        ((ISerializable)plan).Serialize(writer);
        return writer.GetOutput();
    }

    private static ImportPlan ReadPlan(string text)
    {
        XmlDocument document = new XmlDocument();
        Assert.True(document.Parse(text).IsOk(), text);
        XmlSerializer reader = new XmlSerializer(document);
        ImportPlan plan = new ImportPlan();
        ((ISerializable)plan).Serialize(reader);
        Assert.True(reader.IsOk);
        return plan;
    }

    internal sealed class TestImportOptions : ImportOptions
    {
        [DisplayName("Alpha")]
        public bool Alpha;

        [DisplayName("Beta")]
        public float Beta = 1.0f;
    }

    internal sealed class TestAddedSettings
    {
        [DisplayName("Gamma ray")]
        public bool Gamma = false;
    }
}
