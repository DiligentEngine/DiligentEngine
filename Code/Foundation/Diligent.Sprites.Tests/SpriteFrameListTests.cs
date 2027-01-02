using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Xml;
using Diligent.Xml.Serialization;
using Xunit;

namespace Diligent.Sprites.Tests;

/// A sheet's frames in their stored form: one line a frame in text, fields in binary.
public class SpriteFrameListTests
{
    private static SpriteFrame Frame(string name, int x, int y, int width, int height) =>
        new SpriteFrame(name, x, y, width, height);

    /// Frames whose names and numbers would trip a looser form: names that read like flags, names
    /// with spaces at their ends, fractional and negative offsets, an offset on a frame of full
    /// size, and an empty name.
    private static List<SpriteFrame> Awkward()
    {
        SpriteFrame trimmed = Frame("ray_004.png", 10, 20, 30, 40);
        trimmed.Offset = new Float2(-80.5f, 499.5f);
        trimmed.SourceWidth = 64;
        trimmed.SourceHeight = 48;
        SpriteFrame turned = Frame("r 1.png", 1, 2, 3, 4);
        turned.Rotated = true;
        SpriteFrame both = Frame("trim 1 2 3 4 x", 5, 6, 7, 8);
        both.Rotated = true;
        both.SourceWidth = 9;
        SpriteFrame offsetOnly = Frame("shifted.png", 0, 0, 16, 16);
        offsetOnly.Offset = new Float2(0.1f, -3.0f);
        return
        [
            Frame("plain.png", 2, 2, 32, 48),
            Frame("r 1.png", 0, 0, 1, 1),
            Frame("trim 1 2 3 4 x", 0, 0, 1, 1),
            Frame("  spaced both ends  ", 4, 4, 8, 8),
            Frame(string.Empty, 1, 1, 1, 1),
            trimmed,
            turned,
            both,
            offsetOnly,
        ];
    }

    private static void AssertSame(SpriteFrame expected, SpriteFrame actual)
    {
        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.X, actual.X);
        Assert.Equal(expected.Y, actual.Y);
        Assert.Equal(expected.Width, actual.Width);
        Assert.Equal(expected.Height, actual.Height);
        Assert.Equal(expected.Offset.X, actual.Offset.X);
        Assert.Equal(expected.Offset.Y, actual.Offset.Y);
        Assert.Equal(expected.SourceWidth, actual.SourceWidth);
        Assert.Equal(expected.SourceHeight, actual.SourceHeight);
        Assert.Equal(expected.Rotated, actual.Rotated);
    }

    [Fact]
    public void APlainFrameIsItsRectangleADashAndItsName()
    {
        Assert.Equal("2 2 32 48 - plain.png", SpriteFrameList.Format(Frame("plain.png", 2, 2, 32, 48)));
    }

    [Fact]
    public void ATrimmedFrameCarriesItsOffsetAndSourceSizeAfterAT()
    {
        SpriteFrame frame = Frame("ray_004.png", 10, 20, 30, 40);
        frame.Offset = new Float2(-80.5f, 499.5f);
        frame.SourceWidth = 64;
        frame.SourceHeight = 48;
        frame.Rotated = true;
        Assert.Equal("10 20 30 40 rt -80.5 499.5 64 48 ray_004.png", SpriteFrameList.Format(frame));
    }

    [Fact]
    public void AnOffsetOnAFrameOfFullSizeIsStoredAsATrim()
    {
        SpriteFrame frame = Frame("shifted.png", 0, 0, 16, 16);
        frame.Offset = new Float2(0.5f, 0.0f);
        Assert.True(SpriteFrameList.IsTrimmed(frame));
        Assert.Equal("0 0 16 16 t 0.5 0 16 16 shifted.png", SpriteFrameList.Format(frame));
    }

    [Fact]
    public void EveryAwkwardFrameReadsBackAsItWasWritten()
    {
        foreach (SpriteFrame frame in Awkward())
        {
            Assert.True(SpriteFrameList.TryParse(SpriteFrameList.Format(frame), out SpriteFrame read));
            AssertSame(frame, read);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("1 2 3 4")]
    [InlineData("1 2 3 4 -")]
    [InlineData("1 2 3 4 x name")]
    [InlineData("1 2 3 4 t 0 0 name")]
    [InlineData("1  2 3 4 - name")]
    [InlineData("a 2 3 4 - name")]
    public void ALineOutOfTheFormIsRefused(string line)
    {
        Assert.False(SpriteFrameList.TryParse(line, out _));
    }

    [Fact]
    public void TheListRoundTripsInTextOneStringAFrame()
    {
        SpriteFrameList list = new SpriteFrameList { Items = Awkward() };
        XmlSerializer writer = new XmlSerializer();
        writer.BeginObject();
        Serializing.Serialize(writer, "frames", list);
        writer.EndObject();
        Assert.True(writer.IsOk);
        string output = writer.GetOutput();
        Assert.Contains("<string>2 2 32 48 - plain.png</string>", output, System.StringComparison.Ordinal);

        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse(output));
        XmlSerializer reader = new XmlSerializer(document);
        SpriteFrameList read = new SpriteFrameList();
        reader.BeginObject();
        Serializing.Serialize(reader, "frames", read);
        reader.EndObject();
        Assert.True(reader.IsOk);
        Assert.Equal(list.Items.Count, read.Items.Count);
        for (int i = 0; i < list.Items.Count; i++)
        {
            AssertSame(list.Items[i], read.Items[i]);
        }
    }

    [Fact]
    public void TheListRoundTripsInBinary()
    {
        SpriteFrameList list = new SpriteFrameList { Items = Awkward() };
        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        list.Serialize(new BinarySerializer(buffer, SerializeMode.Write));
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        SpriteFrameList read = new SpriteFrameList();
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        read.Serialize(reader);
        Assert.True(reader.IsPayloadOk);
        Assert.Equal(list.Items.Count, read.Items.Count);
        for (int i = 0; i < list.Items.Count; i++)
        {
            AssertSame(list.Items[i], read.Items[i]);
        }
    }

    [Fact]
    public void AStoredLineOutOfTheFormFailsThePayload()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse(
            "<root><array name=\"frames\" count=\"1\"><string>1 2 3 4 ? name</string></array></root>"));
        XmlSerializer reader = new XmlSerializer(document);
        SpriteFrameList read = new SpriteFrameList();
        reader.BeginObject();
        Serializing.Serialize(reader, "frames", read);
        reader.EndObject();
        Assert.False(reader.IsPayloadOk);
    }
}
