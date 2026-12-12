using System.Collections.Generic;
using System.Text;
using Diligent.GUI;
using Xunit;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.App.Tests;

/// A property source made of others (an inspector's: an entity's parts, a source each): each
/// section's top-level properties under its title, their paths under its key; reads, edits and
/// what a section's source says all reach the section's own source; a grid shows a header per
/// section with its rows under it.
public class PropertySectionsTests
{
    [Fact]
    public void EachSourcesPropertiesUnderItsTitleAndKeyReadsAndEditsReachTheSectionsOwnSource()
    {
        PropertyBag transform = new PropertyBag();
        transform.Add("position", PropertyKind.Float, new Variant(1.0));

        PropertyBag light = new PropertyBag();
        light.Add("intensity", PropertyKind.Float, new Variant(3.0));

        // The same name, another section.
        light.Add("position", PropertyKind.Float, new Variant(9.0));

        PropertySections sections = new PropertySections();
        Watcher watcher = new Watcher();
        sections.Client = watcher;
        sections.Add("s0", "Transform", transform);
        sections.Add("s1", "Light", light);
        Assert.Equal(2, sections.SectionCount);

        List<PropertyInfo> top = [];
        sections.GetProperties(default, top);
        Assert.Equal(3, top.Count);
        Assert.Equal("s0/position", top[0].Name);
        Assert.Equal("Transform", top[0].Category);
        Assert.Equal("s1/position", top[2].Name);
        Assert.Equal("Light", top[2].Category);
        Assert.Equal("position", top[2].ShownName);

        Assert.Equal(9.0, FloatOf(sections, "s1/position"));
        Assert.Equal(1.0, FloatOf(sections, "s0/position"));

        // No such section.
        Assert.True(sections.GetValue("s2/position", 0).IsEmpty);

        sections.BeginEdit("s1/intensity");
        sections.CommitEdit("s1/intensity", new PropertyWrite(new Variant(5.0)));
        Assert.Equal(5.0, FloatOf(light, "intensity"));

        // The other section untouched.
        Assert.Equal(1.0, FloatOf(transform, "position"));

        // What a section's source says reaches the sections' client.
        int before = watcher.Values;
        light.SetValue("intensity", 0, new Variant(6.0));
        Assert.True(watcher.Values > before);

        Assert.Equal("s1", sections.SectionOf("s1/intensity"));
        Assert.Equal("s0", sections.SectionOf("#Transform"));
        Assert.Equal(string.Empty, sections.SectionOf("#Nowhere"));

        // Read only: every row says so, and an edit through it is refused.
        sections.ReadOnly = true;
        List<PropertyInfo> locked = [];
        sections.GetProperties(default, locked);
        Assert.True(locked[1].ReadOnly);
        sections.BeginEdit("s1/intensity");
        sections.CommitEdit("s1/intensity", new PropertyWrite(new Variant(7.0)));
        Assert.Equal(6.0, FloatOf(light, "intensity"));
        sections.ReadOnly = false;

        // The sources let go.
        sections.Clear();
        Assert.Null(light.Client);
        sections.Client = null;
    }

    [Fact]
    public void AGridShowsAHeaderPerSectionItsRowsUnderIt()
    {
        PropertyBag transform = new PropertyBag();
        transform.Add("position", PropertyKind.Float, new Variant(1.0));

        PropertyBag light = new PropertyBag();
        light.Add("intensity", PropertyKind.Float, new Variant(3.0));

        PropertySections sections = new PropertySections();
        sections.Add("s0", "Transform", transform);
        sections.Add("s1", "Light", light);

        SceneRoot root = GuiFixtures.NewScene(400.0f, 300.0f);
        PropertyGrid grid = new PropertyGrid();
        grid.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(300.0f);
            s.Height = LayoutLength.Px(240.0f);
        });

        root.AddChild(grid);
        grid.Source = sections;
        root.UpdateLayout();

        StringBuilder rows = new StringBuilder();
        for (int i = 0; i < grid.RowCount; i++)
        {
            if (rows.Length != 0)
            {
                _ = rows.Append(' ');
            }

            _ = rows.Append(grid.GetRow(i)!.Path);
        }

        Assert.Equal("#Transform s0/position #Light s1/intensity", rows.ToString());
        grid.Source = null;
    }

    private static double FloatOf(IPropertySource source, string path) =>
        source.GetValue(path, 0).AsFloat;

    private sealed class Watcher : IPropertySourceClient
    {
        public int Properties { get; private set; }

        public int Values { get; private set; }

        public void OnPropertiesChanged() => Properties++;

        public void OnValuesChanged() => Values++;
    }
}
