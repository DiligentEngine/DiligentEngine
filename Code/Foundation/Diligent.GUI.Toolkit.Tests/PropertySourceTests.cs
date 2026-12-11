using System.Collections.Generic;
using Xunit;
using static Diligent.GUI.ToolkitTests.ToolkitFixtures;

namespace Diligent.GUI.ToolkitTests;

/// Counts what a source tells it.
public sealed class CountingSourceClient : IPropertySourceClient
{
    public int Properties { get; set; }

    public int Values { get; set; }

    public void OnPropertiesChanged() => Properties++;

    public void OnValuesChanged() => Values++;
}

/// A bag's commits, kept (each value its own copy).
public sealed class KeptCommits
{
    public List<PropertyBag.Commit> Commits { get; } = [];

    public void Keep(PropertyBag.Commit commit)
    {
        PropertyBag.Commit copy = new PropertyBag.Commit
        {
            Path = commit.Path,
        };

        foreach (Variant value in commit.Before)
        {
            copy.Before.Add(value.Copy());
        }

        foreach (Variant value in commit.After)
        {
            copy.After.Add(value.Copy());
        }

        Commits.Add(copy);
    }
}

/// The property source: properties by path, each object's value and the mixed state read over them,
/// flags mixed per bit, and an edit as a gesture (previewed on every object, committed once from
/// the originals, or cancelled back to them).
public class PropertySourceTests
{
    [Fact]
    public void PathsJoinAndPartAndABagListsThePropertiesUnderAPath()
    {
        Assert.Equal("position", Toolkit.JoinPropertyPath("", "position"));
        Assert.Equal("position.x", Toolkit.JoinPropertyPath("position", "x"));
        Assert.Equal("position", Toolkit.ParentPropertyPath("position.x").ToString());
        Assert.Empty(Toolkit.ParentPropertyPath("position").ToString());

        PropertyBag bag = new PropertyBag();
        _ = bag.Add("name", PropertyKind.String, new Variant("Lamp"));
        _ = bag.Add("position", PropertyKind.Group);
        _ = bag.Add("position.x", PropertyKind.Float, new Variant(1.0));
        bag.Add("position.y", PropertyKind.Float, new Variant(2.0)).DisplayName = "Y";

        List<PropertyInfo> top = [];
        bag.GetProperties("", top);
        Assert.Equal(2, top.Count);
        Assert.Equal("name", top[0].Name);
        Assert.Equal(PropertyKind.Group, top[1].Kind);
        List<PropertyInfo> parts = [];
        bag.GetProperties("position", parts);
        Assert.Equal(2, parts.Count);
        Assert.Equal("x", parts[0].Name);
        Assert.Equal("x", parts[0].ShownName);
        Assert.Equal("Y", parts[1].ShownName);
        CheckNear(FloatOf(bag, "position.y", 0), 2.0);
    }

    [Fact]
    public void AValueOverSeveralObjectsIsMixedWhenAnyDiffersFlagsPerBit()
    {
        PropertyBag bag = new PropertyBag(3);
        _ = bag.Add("speed", PropertyKind.Float, new Variant(1.0));
        _ = bag.Add("layers", PropertyKind.Flags, new Variant(0b0101L));
        Assert.False(IsMixed(bag, "speed", PropertyKind.Float));

        bag.SetValue("speed", 2, new Variant(3.0));
        PropertyValue speed = Toolkit.ReadPropertyValue(bag, "speed", PropertyKind.Float);
        Assert.True(speed.Mixed);

        // The first object's.
        CheckNear(speed.Value.AsFloat, 1.0);

        bag.SetValue("layers", 1, new Variant(0b0111L));
        PropertyValue layers = Toolkit.ReadPropertyValue(bag, "layers", PropertyKind.Flags);
        Assert.True(layers.Mixed);
        Assert.Equal(0b0010UL, layers.MixedBits);

        // A flag set on all of them leaves the bit they differ in as each had it.
        bag.BeginEdit("layers");
        bag.CommitEdit("layers", new PropertyWrite(new Variant(0b1000L), 0b1000UL));
        Assert.Equal(0b1101L, IntOf(bag, "layers", 0));
        Assert.Equal(0b1111L, IntOf(bag, "layers", 1));
        PropertyValue after = Toolkit.ReadPropertyValue(bag, "layers", PropertyKind.Flags);
        Assert.Equal(0b0010UL, after.MixedBits);
    }

    [Fact]
    public void AnEditPreviewsOnEveryObjectCommitsOnceFromTheOriginalsOrCancelsBack()
    {
        PropertyBag bag = new PropertyBag(2);
        CountingSourceClient client = new CountingSourceClient();
        bag.Client = client;
        _ = bag.Add("size", PropertyKind.Float, new Variant(1.0));
        Assert.Equal(1, client.Properties);
        bag.SetValue("size", 1, new Variant(4.0));
        KeptCommits kept = new KeptCommits();
        bag.SetOnCommit(kept.Keep);
        List<PropertyBag.Commit> commits = kept.Commits;

        bag.BeginEdit("size");
        Assert.Equal(1, bag.OpenEdits);
        bag.PreviewEdit("size", new PropertyWrite(new Variant(2.0)));
        bag.PreviewEdit("size", new PropertyWrite(new Variant(3.0)));
        CheckNear(FloatOf(bag, "size", 0), 3.0);
        CheckNear(FloatOf(bag, "size", 1), 3.0);

        // Previews are not edits of their own.
        Assert.Empty(commits);
        bag.CommitEdit("size", new PropertyWrite(new Variant(5.0)));
        Assert.Equal(0, bag.OpenEdits);
        Assert.Single(commits);

        // From before the previews.
        CheckNear(commits[0].Before[0].AsFloat, 1.0);
        CheckNear(commits[0].Before[1].AsFloat, 4.0);
        CheckNear(commits[0].After[1].AsFloat, 5.0);

        bag.BeginEdit("size");
        bag.PreviewEdit("size", new PropertyWrite(new Variant(9.0)));
        int before = client.Values;
        bag.CancelEdit("size");
        Assert.Equal(before + 1, client.Values);
        CheckNear(FloatOf(bag, "size", 0), 5.0);
        Assert.Single(commits);

        // Read only: nothing written.
        bag.FindInfo("size")!.ReadOnly = true;
        bag.BeginEdit("size");
        bag.PreviewEdit("size", new PropertyWrite(new Variant(7.0)));
        bag.CommitEdit("size", new PropertyWrite(new Variant(7.0)));
        CheckNear(FloatOf(bag, "size", 1), 5.0);
        Assert.Equal(0, bag.OpenEdits);
        bag.Client = null;
    }

    /// An owner names an element from its values (a terrain's layers by channel, each by its
    /// albedo).
    [Fact]
    public void ABagsDescribeHookNamesAListsElementsAndSumsUpAGroupAsItListsThem()
    {
        PropertyBag bag = new PropertyBag();
        _ = bag.AddList("layers", PropertyKind.Group, default, 2);
        Assert.NotNull(
            bag.AddElementField("layers", "albedo", PropertyKind.String, new Variant("grass")));
        bag.SetValue("layers.1.albedo", 0, new Variant("rock"));
        List<string> seen = [];
        bag.SetOnDescribe((path, info) =>
        {
            seen.Add(path);
            if (Toolkit.ParentPropertyPath(path).ToString() == "layers")
            {
                info.DisplayName = "Layer";
                info.Summary = bag.GetValue(
                    Toolkit.JoinPropertyPath(path, "albedo"), 0).AsString;
            }
        });

        List<PropertyInfo> elements = [];
        bag.GetProperties("layers", elements);
        Assert.Equal(2, elements.Count);
        Assert.Equal("Layer", elements[0].ShownName);
        Assert.Equal("rock", elements[1].Summary);
        List<PropertyInfo> fields = [];
        bag.GetProperties("layers.0", fields);
        Assert.Single(fields);

        // Every row it lists, by its full path.
        Assert.Equal("layers.0.albedo", seen[^1]);
    }

    [Fact]
    public void AListsElementsAreItsChildrenByIndexSayingWhatTheListGivesThemChangedInEachObjectByOneCall()
    {
        PropertyBag bag = new PropertyBag(2);
        PropertyInfo info = bag.AddList("tags", PropertyKind.String, new Variant("new"), 2);
        info.MaxCount = 3;
        bag.SetValue("tags.0", 0, new Variant("a"));
        bag.SetValue("tags.1", 0, new Variant("b"));

        // A list's value is its count.
        Assert.Equal(2L, IntOf(bag, "tags", 0));
        List<PropertyInfo> elements = [];
        bag.GetProperties("tags", elements);
        Assert.Equal(2, elements.Count);
        Assert.Equal("1", elements[1].Name);
        Assert.Equal(PropertyKind.String, elements[1].Kind);

        // What each element says beyond its name and kind is the list's to give.
        Assert.NotNull(bag.FindElementInfo("tags"));
        bag.FindElementInfo("tags")!.Description = "A tag";

        // An element is named by its index.
        bag.FindElementInfo("tags")!.Name = "ignored";
        elements.Clear();
        bag.GetProperties("tags", elements);
        Assert.Equal("A tag", elements[0].Description);
        Assert.Equal("0", elements[0].Name);

        // No list.
        Assert.Null(bag.FindElementInfo("tags.0"));

        // An element edits as any property does.
        bag.BeginEdit("tags.1");
        bag.CommitEdit("tags.1", new PropertyWrite(new Variant("c")));
        Assert.True(TextIs(bag, "tags.1", 1, "c"));

        ListEdit move = new ListEdit
        {
            Kind = ListEdit.ListOp.Move,
            Index = 1,
            To = 0,
        };

        Assert.True(bag.EditList("tags", move));
        Assert.True(TextIs(bag, "tags.0", 0, "c"));
        ListEdit insert = new ListEdit
        {
            Kind = ListEdit.ListOp.Insert,

            // Past the end: at the end.
            Index = 9,
        };

        Assert.True(bag.EditList("tags", insert));
        Assert.True(TextIs(bag, "tags.2", 1, "new"));

        // At its most.
        Assert.False(bag.EditList("tags", insert));
        ListEdit remove = new ListEdit
        {
            Kind = ListEdit.ListOp.Remove,
            Index = 0,
        };

        Assert.True(bag.EditList("tags", remove));
        Assert.Equal(2, bag.ElementCount("tags", 0));

        // May only add.
        info.ListOps = Toolkit.PropertyListAdd;
        Assert.False(bag.EditList("tags", remove));
    }

    [Fact]
    public void EachObjectsOwnDefaultAndARevertOfAPathAndWhatIsUnderIt()
    {
        PropertyBag bag = new PropertyBag(2);
        _ = bag.Add("offset", PropertyKind.Group);
        _ = bag.Add("offset.x", PropertyKind.Float, new Variant(5.0));
        _ = bag.Add("offset.y", PropertyKind.Float, new Variant(6.0));
        bag.SetDefault("offset.x", new Variant(0.0));

        // The objects' defaults differ (two prefabs).
        bag.SetDefault("offset.y", new Variant(1.0), 0);
        bag.SetDefault("offset.y", new Variant(2.0), 1);
        CheckNear(DefaultFloatOf(bag, "offset.y", 1), 2.0);
        Assert.True(HasNoDefault(bag, "offset", 0));
        int reverts = 0;
        bag.SetOnReverted(path => reverts++);

        Assert.True(bag.Revert("offset"));
        CheckNear(FloatOf(bag, "offset.x", 1), 0.0);
        CheckNear(FloatOf(bag, "offset.y", 0), 1.0);
        CheckNear(FloatOf(bag, "offset.y", 1), 2.0);
        Assert.Equal(1, reverts);

        // Nothing left to put back.
        Assert.False(bag.Revert("offset"));
        Assert.Equal(1, reverts);
        Assert.Equal("Revert to default", bag.GetRevertText("offset"));
    }

    // Further cases: copying a value as its text, pasting a number in, a paste refused with its
    // reason, and a flags write applied to an old value.
    [Fact]
    public void ABagCopiesAValueAsTextPastesOneBackAndRefusesTextOfAnotherKind()
    {
        PropertyBag bag = new PropertyBag(2);
        _ = bag.Add("count", PropertyKind.Integer, new Variant(3L));
        Assert.Equal("3", bag.CopyValue("count"));
        Assert.True(bag.PasteValue("count", " 12 ", out string reason));
        Assert.Equal(12L, IntOf(bag, "count", 1));
        Assert.False(bag.PasteValue("count", "twelve", out reason));
        Assert.Equal("\"twelve\" is no integer", reason);

        Variant bits = Toolkit.ApplyPropertyWrite(
            new Variant(0b1100L), new PropertyWrite(new Variant(0b0011L), 0b0110UL));
        Assert.Equal(0b1010L, bits.AsInt);
    }
}
