using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.GUI;
using Xunit;

namespace Diligent.Editor.App.Tests;

/// What assets carry when dragged: the payload they make, read back whole; a target that takes
/// some types taking one or naming why not (several, a type it does not take); anything else not
/// an asset. Then the effects a drag allows, a payload filled over an older one, a name with a
/// line break, a payload of the asset's type with a value that is no asset, a target that names a
/// type in full or short while an instance names it in full, a reason that replaces what the
/// string held, and for a run: its order and names kept whatever they hold, Read taking the
/// first, its label, the list ReadAll fills, and a run not as Payload writes it not read.
public class AssetDragTests
{
    private static readonly Guid Id = new Guid(0xabcd, 0x1234, 0x5678, [1, 2, 3, 4, 5, 6, 7, 8]);

    private static readonly Guid Other =
        new Guid(0x2222, 0x2222, 0x2222, [2, 2, 2, 2, 2, 2, 2, 2]);

    private static readonly Guid Third =
        new Guid(0x3333, 0x3333, 0x3333, [3, 3, 3, 3, 3, 3, 3, 3]);

    [Fact]
    public void PayloadCarriesTheAssetsGuidTypeAndNameAndATargetTakesItByType()
    {
        DragPayload payload = new DragPayload();
        AssetDrag.Payload(Id, "MaterialAsset", "Wood", payload);
        Assert.Equal(AssetDrag.PayloadType, payload.Type);
        Assert.Equal("Wood", payload.Label);

        AssetDrag read = new AssetDrag();
        Assert.True(AssetDrag.Read(payload, read));
        Assert.Equal(Id, read.Id);
        Assert.Equal("MaterialAsset", read.TypeName);
        Assert.Equal("Wood", read.Name);

        Assert.True(AssetDrag.Takes(payload, new[] { "MaterialAsset" }, read, out string why));

        // A target that takes any.
        Assert.True(AssetDrag.Takes(payload, ReadOnlySpan<string>.Empty, read, out why));
        Assert.False(AssetDrag.Takes(payload, new[] { "StaticMeshAsset", "SkinnedMeshAsset" },
            read, out why));
        Assert.Equal("Wood is a MaterialAsset, not one this takes", why);

        DragPayload text = new DragPayload
        {
            Type = "text",
            Value = "hello",
        };

        Assert.False(AssetDrag.Read(text, read));
        Assert.False(AssetDrag.Takes(text, ReadOnlySpan<string>.Empty, read, out why));
        Assert.Equal("Not an asset", why);
    }

    /// Assets are linked or copied where they are dropped, or moved, as into a group; one or a
    /// run.
    [Fact]
    public void PayloadAllowsLinkCopyAndMove()
    {
        const byte Allowed =
            Events.DropEffectsLink | Events.DropEffectsCopy | Events.DropEffectsMove;

        DragPayload payload = new DragPayload();
        AssetDrag.Payload(Id, "MaterialAsset", "Wood", payload);
        Assert.Equal(Allowed, payload.Allowed);

        AssetDrag[] assets =
        [
            new AssetDrag(Id, "MaterialAsset", "Wood"),
            new AssetDrag(Other, "TextureAsset", "Brick"),
        ];

        AssetDrag.Payload(assets, payload);
        Assert.Equal(Allowed, payload.Allowed);
    }

    /// A source fills the request's payload, whatever it held: the asset replaces it whole.
    [Fact]
    public void PayloadReplacesWhatThePayloadHeld()
    {
        DragPayload payload = new DragPayload
        {
            Type = "text",
            Value = "old",
            Label = "old label",
        };

        AssetDrag.Payload(Id, "TextureAsset", "Grass", payload);
        Assert.Equal(AssetDrag.PayloadType, payload.Type);
        Assert.Equal("Grass", payload.Label);

        AssetDrag read = new AssetDrag();
        Assert.True(AssetDrag.Read(payload, read));
        Assert.Equal("Grass", read.Name);
    }

    /// The name is whatever follows the type: a line break in it, or none at all, reads back.
    [Fact]
    public void NameWithALineBreakOrEmptyReadsBack()
    {
        DragPayload payload = new DragPayload();
        AssetDrag.Payload(Id, "Diligent.Materials.MaterialAsset", "two\nlines", payload);

        AssetDrag read = new AssetDrag();
        Assert.True(AssetDrag.Read(payload, read));
        Assert.Equal("Diligent.Materials.MaterialAsset", read.TypeName);
        Assert.Equal("two\nlines", read.Name);

        AssetDrag.Payload(Id, "MaterialAsset", string.Empty, payload);
        Assert.True(AssetDrag.Read(payload, read));
        Assert.Equal("MaterialAsset", read.TypeName);
        Assert.Equal(string.Empty, read.Name);
    }

    /// Only the asset type carries an asset, and only with the value the asset makes; a payload
    /// read as none leaves what was read before as it was.
    [Fact]
    public void PayloadOfAnotherTypeOrValueIsNotRead()
    {
        AssetDrag read = new AssetDrag
        {
            Id = Id,
            TypeName = "MaterialAsset",
            Name = "Wood",
        };

        // The asset's value under another type.
        DragPayload other = new DragPayload();
        AssetDrag.Payload(Guid.NewGuid(), "TextureAsset", "Grass", other);
        other.Type = "text";
        Assert.False(AssetDrag.Read(other, read));

        // The asset's type with a value that is no text, text with no guid where one goes, text
        // too short for one, and a guid with no type; each in the run's form, so only that part
        // is wrong.
        DragPayload wrong = new DragPayload
        {
            Type = AssetDrag.PayloadType,
            Value = 7ul,
        };

        Assert.False(AssetDrag.Read(wrong, read));

        // A guid's length, not a guid.
        SetText(wrong, "1\nzzzzzzzz-zzzz-zzzz-zzzz-zzzzzzzzzzzz\nTextureAsset\n5\nGrass\n");
        Assert.False(AssetDrag.Read(wrong, read));
        SetText(wrong, "1\nshort\nTextureAsset\n5\nGrass\n");
        Assert.False(AssetDrag.Read(wrong, read));
        SetText(wrong, $"1\n{Guid.NewGuid()}\nTextureAsset");
        Assert.False(AssetDrag.Read(wrong, read));

        Assert.Equal(Id, read.Id);
        Assert.Equal("MaterialAsset", read.TypeName);
        Assert.Equal("Wood", read.Name);
    }

    /// An instance names its type in full; a target takes it by its full or its short name, and a
    /// refusal names the short one.
    [Fact]
    public void TargetTakesAFullTypeNameByItsFullOrShortName()
    {
        DragPayload payload = new DragPayload();
        AssetDrag.Payload(Id, "Diligent.Geometry.Pipeline.StaticMeshAsset", "crate", payload);

        AssetDrag read = new AssetDrag();
        Assert.True(AssetDrag.Takes(payload, new[] { "SkinnedMeshAsset", "StaticMeshAsset" },
            read, out string why));
        Assert.Equal(Id, read.Id);
        Assert.Equal("crate", read.Name);
        Assert.True(AssetDrag.Takes(payload,
            new[] { "Diligent.Geometry.Pipeline.StaticMeshAsset" }, read, out why));
        Assert.False(AssetDrag.Takes(payload, new[] { "MaterialAsset" }, read, out why));
        Assert.Equal("crate is a StaticMeshAsset, not one this takes", why);
    }

    /// A reason replaces what the string held, as a target's one string is reused drag after
    /// drag. The port answers through `out string`, so the language does what the Beef's Set
    /// did; the case is kept because the reason itself is the behaviour.
    [Fact]
    public void ReasonReplacesWhatTheStringHeld()
    {
        DragPayload payload = new DragPayload();
        AssetDrag.Payload(Id, "MaterialAsset", "Wood", payload);

        AssetDrag read = new AssetDrag();
        Assert.False(AssetDrag.Takes(payload, new[] { "StaticMeshAsset" }, read,
            out string why));
        Assert.Equal("Wood is a MaterialAsset, not one this takes", why);

        DragPayload text = new DragPayload
        {
            Type = "text",
            Value = "hello",
        };

        Assert.False(AssetDrag.Takes(text, new[] { "StaticMeshAsset" }, read, out why));
        Assert.Equal("Not an asset", why);
    }

    /// Several assets travel in order, labelled by their count; a target of one refuses them,
    /// saying why, with the first still read (an asset: a slot refuses rather than ignores it).
    [Fact]
    public void SeveralAssetsTravelInOrderLabelledByTheirCountATargetOfOneRefusesThem()
    {
        AssetDrag[] assets =
        [
            new AssetDrag(Id, "MaterialAsset", "Wood"),
            new AssetDrag(Other, "TextureAsset", "Brick"),
        ];

        DragPayload payload = new DragPayload();
        AssetDrag.Payload(assets, payload);
        Assert.Equal("2 assets", payload.Label);

        List<AssetDrag> all = [];
        Assert.True(AssetDrag.ReadAll(payload, all));
        Assert.Equal(2, all.Count);
        Assert.Equal(Other, all[1].Id);
        Assert.Equal("Brick", all[1].Name);

        AssetDrag first = new AssetDrag();
        Assert.False(AssetDrag.Takes(payload, ReadOnlySpan<string>.Empty, first,
            out string why));
        Assert.Equal("This takes one asset", why);
        Assert.Equal(Id, first.Id);
    }

    /// A run reads back whole and in order, each name as it was: line breaks in it, one that
    /// reads like a block of its own, or none at all.
    [Fact]
    public void ARunReadsBackInOrderWhateverItsNamesHold()
    {
        StringBuilder lookalike = new StringBuilder("1\n");

        // A whole payload as a name.
        AppendBlock(lookalike, Other, "TextureAsset", "Brick");

        AssetDrag[] assets =
        [
            new AssetDrag(Id, "Diligent.Materials.MaterialAsset", "two\nlines, é\n"),
            new AssetDrag(Other, "TextureAsset", lookalike.ToString()),
            new AssetDrag(Third, "MeshAsset", string.Empty),
        ];

        DragPayload payload = new DragPayload();
        AssetDrag.Payload(assets, payload);
        Assert.Equal(AssetDrag.PayloadType, payload.Type);
        Assert.Equal("3 assets", payload.Label);

        List<AssetDrag> all = [];
        Assert.True(AssetDrag.ReadAll(payload, all));
        Assert.Equal(3, all.Count);
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(assets[i].Id, all[i].Id);
            Assert.Equal(assets[i].TypeName, all[i].TypeName);
            Assert.Equal(assets[i].Name, all[i].Name);
        }

        // One asset's payload is a run of one.
        AssetDrag.Payload(Id, "MaterialAsset", "Wood", payload);
        Assert.True(AssetDrag.ReadAll(payload, all));
        Assert.Single(all);
        Assert.Equal(Id, all[0].Id);
        Assert.Equal("Wood", all[0].Name);
    }

    /// Read takes a run's first; Takes refuses the run, so a target of one asset only takes one.
    [Fact]
    public void ReadTakesARunsFirst()
    {
        AssetDrag[] assets =
        [
            new AssetDrag(Id, "MaterialAsset", "Wood"),
            new AssetDrag(Other, "TextureAsset", "Brick"),
        ];

        DragPayload payload = new DragPayload();
        AssetDrag.Payload(assets, payload);

        AssetDrag read = new AssetDrag();
        Assert.True(AssetDrag.Read(payload, read));
        Assert.Equal(Id, read.Id);
        Assert.Equal("MaterialAsset", read.TypeName);
        Assert.Equal("Wood", read.Name);

        // The reason is the run's even where the first's type is one the target takes.
        Assert.False(AssetDrag.Takes(payload, new[] { "MaterialAsset" }, read, out string why));
        Assert.Equal("This takes one asset", why);
    }

    /// A run of one is labelled by its name, a run of more by how many.
    [Fact]
    public void ARunIsLabelledByItsOneNameOrByHowMany()
    {
        DragPayload payload = new DragPayload();
        AssetDrag.Payload([new AssetDrag(Id, "MaterialAsset", "Wood")], payload);
        Assert.Equal("Wood", payload.Label);

        AssetDrag read = new AssetDrag();
        Assert.True(AssetDrag.Takes(payload, ReadOnlySpan<string>.Empty, read, out string why),
            "a run of one is one asset");

        AssetDrag[] three =
        [
            new AssetDrag(Id, "MaterialAsset", "Wood"),
            new AssetDrag(Other, "TextureAsset", "Brick"),
            new AssetDrag(Third, "MeshAsset", "Crate"),
        ];

        AssetDrag.Payload(three, payload);
        Assert.Equal("3 assets", payload.Label);
    }

    /// ReadAll's list holds what it read: what it held before goes, read or not.
    [Fact]
    public void ReadAllReplacesWhatTheListHeld()
    {
        List<AssetDrag> all = [new AssetDrag(Third, "MeshAsset", "Old")];
        DragPayload payload = new DragPayload();
        AssetDrag.Payload(Id, "MaterialAsset", "Wood", payload);
        Assert.True(AssetDrag.ReadAll(payload, all));
        Assert.Single(all);
        Assert.Equal(Id, all[0].Id);

        payload.Type = "text";
        Assert.False(AssetDrag.ReadAll(payload, all));
        Assert.Empty(all);
    }

    /// A run not as Payload writes it is no asset, whole: its count missing, none, too many
    /// digits, more or fewer than its blocks, a block wrong after a good one, or a name's length
    /// that does not end where the name does. A list read into is left empty, and Read leaves its
    /// asset as it was.
    [Fact]
    public void ARunNotAsPayloadWritesItIsNotRead()
    {
        StringBuilder good = new StringBuilder("2\n");
        AppendBlock(good, Id, "MaterialAsset", "Wood");
        AppendBlock(good, Other, "TextureAsset", "Brick");

        DragPayload payload = new DragPayload();
        SetText(payload, good.ToString());

        List<AssetDrag> all = [];
        Assert.True(AssetDrag.ReadAll(payload, all), "the run as Payload writes it reads");
        Assert.Equal(2, all.Count);

        AssetDrag read = new AssetDrag(Third, "MeshAsset", "Kept");
        void Refused(string text, string why)
        {
            SetText(payload, text);
            Assert.False(AssetDrag.ReadAll(payload, all), why);
            Assert.True(all.Count == 0, why);
            Assert.False(AssetDrag.Read(payload, read), why);
        }

        string blocks = good.ToString()[2..];

        // The count: missing, none, not a number, too many digits.
        Refused(blocks, "no count");
        Refused("0\n", "a count of none");
        Refused("x\n" + blocks, "a count that is no number");
        Refused("0000000002\n" + blocks, "a count of too many digits");

        // More blocks than the count, or fewer.
        Refused("1\n" + blocks, "a block past the count");
        Refused("3\n" + blocks, "a count past the blocks");

        // The second block wrong, the first good: its guid, its type's end, its name's length.
        StringBuilder text = new StringBuilder("2\n");
        AppendBlock(text, Id, "MaterialAsset", "Wood");

        string firstBlock = text.ToString();
        Refused(
            firstBlock + "zzzzzzzz-zzzz-zzzz-zzzz-zzzzzzzzzzzz\nTextureAsset\n5\nBrick\n",
            "a second block with no guid");
        Refused($"{firstBlock}{Other}\nTextureAsset", "a second block with no type's end");
        Refused($"{firstBlock}{Other}\nTextureAsset\n\nBrick\n",
            "a second block with no name's length");

        // A name's length that does not end where the name does: short, long, or past the text.
        string one = $"1\n{Id}\nMaterialAsset\n";
        Refused(one + "3\nWood\n", "a name's length short of it");

        // Short by one with the text ending at the name: only the break after the name tells.
        Refused(one + "3\nWood", "a name's length short of it, no break after it");
        Refused(one + "5\nWood\n", "a name's length past it");
        Refused(one + "50\nWood\n", "a name's length past the text");
        Refused(one + "4\nWood", "a name with no line break after it");

        Assert.Equal(Third, read.Id);
        Assert.Equal("MeshAsset", read.TypeName);
        Assert.Equal("Kept", read.Name);
    }

    /// The asset type with `text` as its value, as no source but a test writes it.
    private static void SetText(DragPayload payload, string text)
    {
        payload.Type = AssetDrag.PayloadType;
        payload.Value = text;
    }

    /// One asset's block as Payload writes it: guid, type and the name's length on lines of their
    /// own, then the name and a line break.
    private static void AppendBlock(StringBuilder text, Guid id, string typeName, string name) =>
        text.Append(CultureInfo.InvariantCulture,
            $"{id}\n{typeName}\n{name.Length}\n{name}\n");
}
