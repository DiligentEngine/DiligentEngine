using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Xunit;
using static Diligent.Core.Serialization.Serializing;
using static Diligent.Xml.Serialization.XmlFormat;
using SeekOrigin = System.IO.SeekOrigin;

namespace Diligent.Xml.Serialization.Tests;

/// The XML backend, read against what it writes: a text format is only useful if what it wrote is
/// what it reads.
public class XmlSerializerTests
{
    /// Writes with one serializer, reads back with another over the same text. This is the shape
    /// every test here uses.
    private static XmlDocument Reparse(XmlSerializer writer)
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse(writer.GetOutput()));
        return document;
    }

    [Fact]
    public void ScalarsAndStringsRoundTrip()
    {
        int i = -42;
        ulong u = 0xFEEDFACE;
        float f = 1.5f;
        bool b = true;
        string s = "hello";

        XmlDocument document;
        {
            XmlSerializer writer = new XmlSerializer();

            // Typed tags and names describe the structure.
            Assert.True(writer.IsSelfDescribing);

            writer.Key("i");
            Serialize(writer, ref i);
            writer.Key("u");
            Serialize(writer, ref u);
            writer.Key("f");
            Serialize(writer, ref f);
            writer.Key("b");
            Serialize(writer, ref b);
            writer.Key("s");
            Serialize(writer, ref s);

            Assert.True(writer.IsOk);
            document = Reparse(writer);
        }

        int i2 = 0;
        ulong u2 = 0;
        float f2 = 0;
        bool b2 = false;
        string s2 = string.Empty;
        {
            XmlSerializer reader = new XmlSerializer(document);
            reader.Key("i");
            Serialize(reader, ref i2);
            reader.Key("u");
            Serialize(reader, ref u2);
            reader.Key("f");
            Serialize(reader, ref f2);
            reader.Key("b");
            Serialize(reader, ref b2);
            reader.Key("s");
            Serialize(reader, ref s2);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(-42, i2);
        Assert.Equal(0xFEEDFACEUL, u2);
        Assert.Equal(1.5f, f2);
        Assert.True(b2);
        Assert.Equal("hello", s2);
    }

    /// The tag names the kind and the name attribute names the field, which is what makes the
    /// document mean something to a person reading it.
    [Fact]
    public void TheDocumentIsReadable()
    {
        int value = 7;

        XmlSerializer writer = new XmlSerializer();
        writer.Key("width");
        Serialize(writer, ref value);

        XmlWriteSettings settings = XmlWriteSettings.Default;
        settings.CompactMode = true;

        Assert.Equal("<root><i32 name=\"width\">7</i32></root>", writer.GetOutput(settings));
    }

    /// The written text has to parse back to the same BITS.
    ///
    /// The property, not the spelling: the exact digits are the runtime's business, and asserting
    /// them would fail whenever it improved. What matters is that whatever it wrote is enough to
    /// recover the value.
    [Fact]
    public void WhatIsWrittenParsesBackExactly()
    {
        foreach (float original in new[] { 0.1f, 1.0f / 3.0f, 0.25f, 1e-30f, 1e30f })
        {
            string text = original.ToString(CultureInfo.InvariantCulture);
            Assert.True(float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture,
                out float parsed));
            Assert.Equal(BitConverter.SingleToUInt32Bits(original),
                BitConverter.SingleToUInt32Bits(parsed));
        }
    }

    /// A float has to come back as the SAME value, not a near one, or a round trip silently
    /// degrades every time a document is loaded and saved.
    [Fact]
    public void FloatsRoundTripExactly()
    {
        float[] awkward = [0.1f, 1.0f / 3.0f, 3.4028235e38f, 1.1754944e-38f, -0.0f];
        foreach (float original in awkward)
        {
            float value = original;

            XmlDocument document;
            {
                XmlSerializer writer = new XmlSerializer();
                writer.Key("v");
                Serialize(writer, ref value);
                document = Reparse(writer);
            }

            float readBack = 0;
            XmlSerializer reader = new XmlSerializer(document);
            reader.Key("v");
            Serialize(reader, ref readBack);

            // Compared as BITS: two floats that differ in the last place print the same at the
            // default precision, which is exactly how this hid. It also tells -0.0 from 0.0.
            Assert.Equal(BitConverter.SingleToUInt32Bits(original),
                BitConverter.SingleToUInt32Bits(readBack));
        }
    }

    /// The same for doubles, which need seventeen digits rather than nine.
    [Fact]
    public void DoublesRoundTripExactly()
    {
        double[] awkward =
            [0.1, 1.0 / 3.0, 1.7976931348623157e308, 2.2250738585072014e-308, -0.0];

        foreach (double original in awkward)
        {
            double value = original;

            XmlDocument document;
            {
                XmlSerializer writer = new XmlSerializer();
                writer.Key("v");
                Serialize(writer, ref value);
                document = Reparse(writer);
            }

            double readBack = 0;
            XmlSerializer reader = new XmlSerializer(document);
            reader.Key("v");
            Serialize(reader, ref readBack);

            Assert.Equal(BitConverter.DoubleToUInt64Bits(original),
                BitConverter.DoubleToUInt64Bits(readBack));
        }
    }

    [Fact]
    public void NestedObjectRoundTrip()
    {
        Float3 position = new Float3(1.0f, 2.0f, 3.0f);

        XmlDocument document;
        {
            XmlSerializer writer = new XmlSerializer();
            writer.Key("position");
            Serialize(writer, ref position);
            document = Reparse(writer);
        }

        Float3 readBack = default;
        XmlSerializer reader = new XmlSerializer(document);
        reader.Key("position");
        Serialize(reader, ref readBack);

        Assert.True(reader.IsOk);
        Assert.Equal(new Float3(1.0f, 2.0f, 3.0f), readBack);
    }

    [Fact]
    public void ListRoundTrip()
    {
        List<int> source = [3, 1, 4, 1, 5];

        XmlDocument document;
        {
            XmlSerializer writer = new XmlSerializer();
            writer.Key("values");
            SerializeList(writer, source);
            document = Reparse(writer);
        }

        // Pre-populated, to prove a read replaces rather than appends.
        List<int> target = [99];
        XmlSerializer reader = new XmlSerializer(document);
        reader.Key("values");
        SerializeList(reader, target);

        Assert.True(reader.IsOk);
        Assert.Equal(source, target);
    }

    /// An array's count past its elements is refused, not reserved: a file that claims four
    /// billion elements over the two it has made a reader reserve them all.
    [Fact]
    public void AnArraysCountPastItsElementsIsRefused()
    {
        List<int> source = [10, 20];

        string text;
        {
            XmlSerializer writer = new XmlSerializer();
            writer.Key("nums");
            SerializeList(writer, source);
            text = writer.GetOutput();
        }

        Assert.Contains("count=\"2\"", text, StringComparison.Ordinal);
        text = text.Replace("count=\"2\"", "count=\"4000000000\"", StringComparison.Ordinal);

        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse(text));

        List<int> target = [];
        XmlSerializer reader = new XmlSerializer(document);
        reader.Key("nums");
        SerializeList(reader, target);

        Assert.False(reader.IsOk);
        Assert.Empty(target);
    }

    [Fact]
    public void ArrayOfObjectsRoundTrip()
    {
        List<Float3> source = [new Float3(1, 2, 3), new Float3(4, 5, 6)];

        XmlDocument document;
        {
            XmlSerializer writer = new XmlSerializer();
            writer.Key("points");
            SerializeList(writer, source);
            document = Reparse(writer);
        }

        List<Float3> target = [];
        XmlSerializer reader = new XmlSerializer(document);
        reader.Key("points");
        SerializeList(reader, target);

        Assert.True(reader.IsOk);
        Assert.Equal(2, target.Count);
        Assert.Equal(new Float3(1, 2, 3), target[0]);
        Assert.Equal(new Float3(4, 5, 6), target[1]);
    }

    /// A positional float array, where nothing is keyed and order is the only thing telling the
    /// elements apart.
    [Fact]
    public void MatrixRoundTrip()
    {
        Float4x4 matrix = Float4x4.Identity();
        matrix.M[0][3] = 7.0f;
        matrix.M[3][1] = -2.5f;

        XmlDocument document;
        {
            XmlSerializer writer = new XmlSerializer();
            writer.Key("transform");
            Serialize(writer, ref matrix);
            document = Reparse(writer);
        }

        Float4x4 readBack = default;
        XmlSerializer reader = new XmlSerializer(document);
        reader.Key("transform");
        Serialize(reader, ref readBack);

        Assert.True(reader.IsOk);
        for (int row = 0; row < 4; row++)
        {
            for (int column = 0; column < 4; column++)
            {
                Assert.Equal(matrix.M[row][column], readBack.M[row][column]);
            }
        }
    }

    /// A field that is not there fails the payload rather than reading as a default: a missing
    /// value and a zero are not the same thing.
    [Fact]
    public void AMissingFieldIsReported()
    {
        int value = 1;

        XmlDocument document;
        {
            XmlSerializer writer = new XmlSerializer();
            writer.Key("present");
            Serialize(writer, ref value);
            document = Reparse(writer);
        }

        int readBack = 0;
        XmlSerializer reader = new XmlSerializer(document);
        reader.Key("absent");
        Serialize(reader, ref readBack);

        Assert.False(reader.IsOk);
        Assert.Equal(ErrorCode.NotFound, reader.Status.Error);

        // And says where: what was wanted, by key, and what stood there instead.
        Assert.Equal("no i32 'absent' at the top (next there: <i32 name=\"present\">)",
            reader.DescribeFailure());
    }

    /// Inside nested scopes the failure names the path to it, the first failure winning.
    [Fact]
    public void AFailureDeepInsideNamesItsPath()
    {
        int value = 1;

        XmlDocument document;
        {
            XmlSerializer writer = new XmlSerializer();
            writer.Key("outer");
            writer.BeginObject();
            writer.Key("inner");
            writer.BeginObject();
            writer.Key("kept");
            Serialize(writer, ref value);
            writer.EndObject();
            writer.EndObject();
            document = Reparse(writer);
        }

        XmlSerializer reader = new XmlSerializer(document);
        reader.Key("outer");
        reader.BeginObject();
        reader.Key("inner");
        reader.BeginObject();

        float dropped = 0.0f;
        reader.Key("drag");
        Serialize(reader, ref dropped);
        reader.Key("later");
        Serialize(reader, ref dropped);

        Assert.Equal("no f32 'drag' at outer/inner (next there: <i32 name=\"kept\">)",
            reader.DescribeFailure());
    }

    /// An [Appended] field: a payload saved before it (no key) reads with the field at its
    /// default, and one saved after it reads the value; the rest of the object either way.
    [Fact]
    public void AnAppendedFieldReadsItsDefaultFromAnOlderPayload()
    {
        GrownSettings saved = new GrownSettings
        {
            Size = 7,
            Name = "level",
            Scale = 2.5f,
        };

        Guid extra = Guid.NewGuid();
        saved.Extras.Add(extra);

        string text;
        {
            XmlSerializer writer = new XmlSerializer();
            ((ISerializable)saved).Serialize(writer);
            text = writer.GetOutput();
        }

        // Saved after: every value comes back.
        {
            XmlDocument document = new XmlDocument();
            Assert.Equal(XmlResult.Ok, document.Parse(text));

            GrownSettings loaded = new GrownSettings();
            XmlSerializer reader = new XmlSerializer(document);
            ((ISerializable)loaded).Serialize(reader);

            Assert.True(reader.IsOk);
            Assert.Equal(7, loaded.Size);
            Assert.Equal("level", loaded.Name);
            Assert.Single(loaded.Extras);
            Assert.Equal(extra, loaded.Extras[0]);
            Assert.Equal(2.5f, loaded.Scale);
        }

        // Saved before: the appended keys were never written.
        {
            string older = text;

            int start = older.IndexOf("<array name=\"extras\"", StringComparison.Ordinal);
            Assert.True(start >= 0, text);
            const string EndTag = "</array>";
            int end = older.IndexOf(EndTag, start, StringComparison.Ordinal);
            older = older.Remove(start, end + EndTag.Length - start);

            int scaleStart = older.IndexOf("<f32 name=\"scale\">", StringComparison.Ordinal);
            int scaleEnd = older.IndexOf("</f32>", scaleStart, StringComparison.Ordinal)
                + "</f32>".Length;
            older = older.Remove(scaleStart, scaleEnd - scaleStart);

            XmlDocument document = new XmlDocument();
            Assert.Equal(XmlResult.Ok, document.Parse(older));

            GrownSettings loaded = new GrownSettings();
            XmlSerializer reader = new XmlSerializer(document);
            ((ISerializable)loaded).Serialize(reader);

            Assert.True(reader.IsOk, reader.DescribeFailure());

            // The rest still reads.
            Assert.Equal(7, loaded.Size);
            Assert.Equal("level", loaded.Name);

            // And the appended ones keep their defaults.
            Assert.Empty(loaded.Extras);
            Assert.Equal(1.0f, loaded.Scale);
        }
    }

    /// The reason lookup searches FORWARD from the cursor rather than from the first child: the
    /// SAME key can appear several times in one scope, and restarting the search each time would
    /// read every one of them as the first.
    ///
    /// Flat, deliberately. Nested objects each get their own scope, so within one of them every
    /// key is unique and restarting is indistinguishable from resuming. Only a repeated key group
    /// in a single scope tells the two apart.
    [Fact]
    public void RepeatedKeysInOneScopeStayDistinct()
    {
        XmlDocument document;
        {
            XmlSerializer writer = new XmlSerializer();
            for (int i = 0; i < 3; i++)
            {
                int value = i;
                writer.Key("item");
                Serialize(writer, ref value);
            }

            document = Reparse(writer);
        }

        XmlSerializer reader = new XmlSerializer(document);
        for (int i = 0; i < 3; i++)
        {
            int value = -1;
            reader.Key("item");
            Serialize(reader, ref value);
            Assert.Equal(i, value);
        }

        Assert.True(reader.IsOk);
    }

    /// The same thing through an array of keyed objects, which is the shape a manifest of records
    /// actually has.
    [Fact]
    public void RepeatedKeysAcrossArrayElementsStayDistinct()
    {
        string[] names = ["first", "second", "third"];

        XmlDocument document;
        {
            XmlSerializer writer = new XmlSerializer();
            writer.Key("items");

            uint count = (uint)names.Length;
            writer.BeginArray(ref count);

            for (int i = 0; i < names.Length; i++)
            {
                writer.BeginObject();

                string name = names[i];
                writer.Key("name");
                Serialize(writer, ref name);

                int index = i;
                writer.Key("index");
                Serialize(writer, ref index);

                writer.EndObject();
            }

            writer.EndArray();
            document = Reparse(writer);
        }

        XmlSerializer reader = new XmlSerializer(document);
        reader.Key("items");

        uint readCount = 0;
        reader.BeginArray(ref readCount);
        Assert.Equal(3u, readCount);

        for (int i = 0; i < (int)readCount; i++)
        {
            reader.BeginObject();

            string name = string.Empty;
            reader.Key("name");
            Serialize(reader, ref name);

            int index = -1;
            reader.Key("index");
            Serialize(reader, ref index);

            reader.EndObject();

            Assert.Equal(names[i], name);
            Assert.Equal(i, index);
        }

        Assert.True(reader.IsOk);
    }

    /// XML delimits itself, so framing is inherited as a no-op and changes not one byte.
    [Fact]
    public void FramedRegionsAreNoOps()
    {
        int value = 5;

        string plain;
        {
            XmlSerializer writer = new XmlSerializer();
            writer.Key("v");
            Serialize(writer, ref value);
            plain = writer.GetOutput();
        }

        string framed;
        {
            XmlSerializer writer = new XmlSerializer();
            writer.BeginFramedRegion();
            writer.Key("v");
            Serialize(writer, ref value);
            writer.EndFramedRegion();
            framed = writer.GetOutput();
        }

        // Framing adds nothing to a self describing format.
        Assert.Equal(plain, framed);
    }

    /// A payload whose type this build cannot instantiate is captured whole and written back
    /// unchanged, so a document does not lose data by passing through a build that does not
    /// understand all of it.
    [Fact]
    public void RawRemainderCapturesAndReinjects()
    {
        // A document with a field this build knows and a payload it does not.
        string original;
        {
            XmlSerializer writer = new XmlSerializer();

            writer.Key("known");
            int known = 1;
            Serialize(writer, ref known);

            writer.Key("unknown");
            writer.BeginObject();
            writer.Key("a");
            int a = 7;
            Serialize(writer, ref a);
            writer.Key("b");
            string b = "payload";
            Serialize(writer, ref b);
            writer.EndObject();

            original = writer.GetOutput();
        }

        // Read the known field, then capture whatever is left without understanding it.
        List<byte> captured = [];
        XmlDocument source = new XmlDocument();
        Assert.Equal(XmlResult.Ok, source.Parse(original));
        {
            XmlSerializer reader = new XmlSerializer(source);
            reader.Key("known");
            int known = 0;
            Serialize(reader, ref known);
            Assert.Equal(1, known);

            Assert.True(reader.RawRemainder(captured));
            Assert.NotEmpty(captured);
            Assert.True(reader.IsOk);
        }

        // Write it back out: the same field, then the payload verbatim.
        string rewritten;
        {
            XmlSerializer writer = new XmlSerializer();
            writer.Key("known");
            int known = 1;
            Serialize(writer, ref known);
            Assert.True(writer.RawRemainder(captured));
            rewritten = writer.GetOutput();
        }

        Assert.Equal(original, rewritten);

        // And a later build that DOES know the type reads it unchanged.
        XmlDocument recovered = new XmlDocument();
        Assert.Equal(XmlResult.Ok, recovered.Parse(rewritten));

        XmlSerializer later = new XmlSerializer(recovered);
        later.Key("known");
        int ignored = 0;
        Serialize(later, ref ignored);
        later.Key("unknown");
        later.BeginObject();
        later.Key("a");
        int recoveredA = 0;
        Serialize(later, ref recoveredA);
        later.EndObject();

        // The payload survived a build that could not read it.
        Assert.Equal(7, recoveredA);
    }

    [Fact]
    public void BlobsRoundTripAsHex()
    {
        byte[] payload = [0x00, 0x0F, 0xA5, 0xFF];

        XmlDocument document;
        {
            XmlSerializer writer = new XmlSerializer();
            writer.Key("data");
            writer.Blob(payload);

            XmlWriteSettings settings = XmlWriteSettings.Default;
            settings.CompactMode = true;
            Assert.Equal("<root><blob name=\"data\">000fa5ff</blob></root>",
                writer.GetOutput(settings));

            document = Reparse(writer);
        }

        byte[] readBack = new byte[4];
        XmlSerializer reader = new XmlSerializer(document);
        reader.Key("data");
        reader.Blob(readBack);

        Assert.True(reader.IsOk);
        Assert.Equal(payload, readBack);
    }

    /// A blob whose text is the wrong length fails rather than filling part of the destination
    /// and leaving the rest as it was.
    [Fact]
    public void AWrongLengthBlobFails()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok,
            document.Parse("<root><blob name=\"data\">00ff</blob></root>"));

        byte[] readBack = new byte[4];
        XmlSerializer reader = new XmlSerializer(document);
        reader.Key("data");
        reader.Blob(readBack);

        Assert.False(reader.IsOk);
    }

    /// The format is meant to be edited by hand, so a value someone indented still reads. Anything
    /// past the number is still an error.
    [Fact]
    public void HandEditedWhitespaceIsTolerated()
    {
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok,
            document.Parse("<root><i32 name=\"v\">  42  </i32></root>"));

        int value = 0;
        XmlSerializer reader = new XmlSerializer(document);
        reader.Key("v");
        Serialize(reader, ref value);

        Assert.True(reader.IsOk);
        Assert.Equal(42, value);

        XmlDocument garbage = new XmlDocument();
        Assert.Equal(XmlResult.Ok,
            garbage.Parse("<root><i32 name=\"v\">42abc</i32></root>"));

        int ignored = 0;
        XmlSerializer strict = new XmlSerializer(garbage);
        strict.Key("v");
        Serialize(strict, ref ignored);

        // Trailing garbage is not a number.
        Assert.False(strict.IsOk);
    }

    /// A damaged file read as an empty document would hand its loader defaults it could save back
    /// over the file.
    [Fact]
    public void AFileThatIsNotWellFormedFailsTheReadAndSaysSo()
    {
        SerializerFactory factory = XmlSerializerFactory();

        SerializerContext broken = ReadContext(factory, new MemoryStream(), "<root><a>1</a");
        Assert.NotNull(broken.Serializer);
        Assert.False(broken.Serializer.IsOk);
        Assert.Contains("not well-formed", broken.Serializer.DescribeFailure(),
            StringComparison.Ordinal);

        // A well-formed one still reads.
        SerializerContext fine = ReadContext(factory, new MemoryStream(), "<root/>");
        Assert.True(fine.Serializer.IsOk);
    }

    /// A file cut short fails the read too, and says that instead: the difference matters to
    /// whoever has to work out what happened to it.
    [Fact]
    public void AFileThatCouldNotBeReadWholeSaysThat()
    {
        SerializerFactory factory = XmlSerializerFactory();

        // A stream that reports more bytes than it hands over, which is what a truncated read
        // looks like from here.
        SerializerContext context = factory(new ShortStream("<root/>"), SerializeMode.Read);
        Assert.False(context.Serializer.IsOk);
        Assert.Contains("could not be read whole", context.Serializer.DescribeFailure(),
            StringComparison.Ordinal);
    }

    /// Whitespace-only text was always dropped as layout, so a string of spaces (a separator, a
    /// padding) read back empty.
    [Fact]
    public void AStringOfSpacesRoundTripsAndIndentationIsStillDropped()
    {
        XmlDocument document;
        {
            XmlSerializer writer = new XmlSerializer();

            string spaces = "   ";
            writer.Key("spaces");
            Serialize(writer, ref spaces);

            string tab = "\t";
            writer.Key("tab");
            Serialize(writer, ref tab);

            document = Reparse(writer);
        }

        string readSpaces = string.Empty;
        string readTab = string.Empty;
        {
            XmlSerializer reader = new XmlSerializer(document);
            reader.Key("spaces");
            Serialize(reader, ref readSpaces);
            reader.Key("tab");
            Serialize(reader, ref readTab);
            Assert.True(reader.IsOk);
        }

        Assert.Equal("   ", readSpaces);
        Assert.Equal("\t", readTab);

        // Whitespace between elements is layout: no text node is made of it.
        XmlDocument layout = new XmlDocument();
        Assert.Equal(XmlResult.Ok, layout.Parse("<root>\n  <a> </a>\n  <b/>\n</root>"));

        XmlNode? root = layout.FirstChild;
        Assert.NotNull(root);
        Assert.Equal(2, root.ChildCount);
    }

    /// A leading factory reads the root's first elements and leaves the rest unread: the stream is
    /// read a piece at a time until those parse, so a large file's tail is neither read nor parsed,
    /// and a key after them reads as absent.
    [Fact]
    public void ALeadingFactoryReadsTheRootsFirstElementsAndLeavesTheRestUnread()
    {
        // Two leading keys, then a large payload cut off before its end.
        StringBuilder text = new StringBuilder("<root>\n\t<string name=\"guid\">abc</string>\n"
            + "\t<string name=\"name\">first</string>\n\t<object name=\"payload\">\n");
        for (int i = 0; i < 4000; i++)
        {
            _ = text.Append("\t\t<i32>7</i32>\n");
        }

        _ = text.Append("\t\t<i32");
        MemoryStream stream = new MemoryStream();
        Fill(stream, text.ToString());

        SerializerFactory leading = XmlLeadingSerializerFactory(2);
        {
            Serializer ar = leading(stream, SerializeMode.Read).Serializer;
            string guid = string.Empty;
            string name = string.Empty;
            ar.Key("guid");
            ar.Text(ref guid);
            ar.Key("name");
            ar.Text(ref name);
            Assert.True(ar.IsOk);
            Assert.Equal("abc", guid);
            Assert.Equal("first", name);
            Assert.False(ar.HasKey("payload"), "past the limit");
            Assert.True(stream.Tell() < text.Length, "the rest was never read");
        }

        // The whole factory reads the same file to its end, and finds it cut off.
        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        SerializerFactory wholeFactory = XmlSerializerFactory();
        Assert.False(wholeFactory(stream, SerializeMode.Read).Serializer.IsOk);

        // Leading elements that end past the first piece read: the reader reads on until they
        // parse.
        StringBuilder longName = new StringBuilder("<root><string name=\"guid\">");
        for (int i = 0; i < 3000; i++)
        {
            _ = longName.Append("abc");
        }

        _ = longName.Append("</string><string name=\"name\">n</string><payload><cut");
        MemoryStream longStream = new MemoryStream();
        Fill(longStream, longName.ToString());
        {
            Serializer ar = leading(longStream, SerializeMode.Read).Serializer;
            string longGuid = string.Empty;
            ar.Key("guid");
            ar.Text(ref longGuid);
            Assert.True(ar.IsOk);
            Assert.Equal(9000, longGuid.Length);
        }

        // A file that ends short of the limit is read whole and checked whole.
        MemoryStream shortStream = new MemoryStream();
        Fill(shortStream, "<root><string name=\"guid\">abc</string>");
        Assert.False(leading(shortStream, SerializeMode.Read).Serializer.IsOk);
    }

    /// `text` into `stream`, which is then at its start.
    private static void Fill(MemoryStream stream, string text)
    {
        byte[] raw = Encoding.UTF8.GetBytes(text);
        Assert.Equal(raw.Length, stream.Write(raw));
        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
    }

    /// A document read through the factory, from text.
    private static SerializerContext ReadContext(SerializerFactory factory, MemoryStream stream,
        string text)
    {
        byte[] raw = Encoding.UTF8.GetBytes(text);
        Assert.Equal(raw.Length, stream.Write(raw));
        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        return factory(stream, SerializeMode.Read);
    }

    /// A stream that claims a size and then hands over one byte less, which is a file read off a
    /// truncated disk or a cut-short download.
    private sealed class ShortStream : IStream
    {
        private readonly byte[] m_data;
        private int m_position;

        public ShortStream(string text) => m_data = Encoding.UTF8.GetBytes(text);

        public bool IsValid => true;

        public long Size() => m_data.Length;

        public long Tell() => m_position;

        public long Seek(long offset, SeekOrigin origin)
        {
            m_position = (int)offset;
            return m_position;
        }

        public int Read(Span<byte> buffer)
        {
            // One byte short of what was asked for, every time.
            int count = System.Math.Min(buffer.Length - 1, m_data.Length - m_position);
            if (count <= 0)
            {
                return 0;
            }

            m_data.AsSpan(m_position, count).CopyTo(buffer);
            m_position += count;
            return count;
        }

        public int Write(ReadOnlySpan<byte> buffer) => 0;
    }
}
