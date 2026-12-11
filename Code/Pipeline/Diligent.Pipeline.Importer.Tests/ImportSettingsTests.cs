using System.Collections.Generic;
using System.Reflection;
using Diligent.Core;
using Diligent.Core.Reflection;
using Xunit;

namespace Diligent.Pipeline.Importer.Tests;

/// An importer's settings, declared by its options' reflected fields: each labelled by its
/// [DisplayName] (else its name) and found by that label, case and spaces ignored; the base's
/// review selection is none of them.
public sealed class ImportSettingsTests
{
    [Fact]
    public void TheOptionsReflectedFieldsAreTheSettingsFoundByTheirLabels()
    {
        CrateOptions options = new CrateOptions();
        List<FieldInfo> settings = [];
        options.GetSettings(settings);
        Assert.Equal(2, settings.Count);
        Assert.Equal("Hollow", ImportOptions.SettingLabel(settings[0]));
        Assert.Equal("Lid", ImportOptions.SettingLabel(settings[1]));
        Assert.True(options.HasSettings());

        Assert.True(options.FindSetting("hol LOW", out FieldInfo? found),
            "case and spaces ignored");
        Assert.Equal("Hollow", found!.Name);
        Assert.False(options.FindSetting("Cached", out _));
        Assert.False(options.FindSetting("Selection", out _));

        ImportOptions none = new ImportOptions();
        Assert.False(none.HasSettings(), "the base declares none");
    }

    [Fact]
    public void SettingsCopyToOptionsOfTheSameTypeAndNotToAnother()
    {
        CrateOptions from = new CrateOptions
        {
            Hollow = true,
            Lid = false,
            Cached = true,
        };
        CrateOptions to = new CrateOptions();
        Assert.True(to.CopySettingsFrom(from));
        Assert.True(to.Hollow);
        Assert.False(to.Lid);
        Assert.False(to.Cached, "a hidden field is no setting: it stays");
        ImportOptions bare = new ImportOptions();
        Assert.False(bare.CopySettingsFrom(from), "another type: nothing changes");
        Assert.True(to.CopySettingsFrom(to));
    }

    [Reflect]
    private sealed class CrateOptions : ImportOptions
    {
        [DisplayName("Hollow")]
        [Description("Leaves the inside empty")]
        public bool Hollow;

        public bool Lid = true;

        [Hidden]
        public bool Cached;
    }
}
