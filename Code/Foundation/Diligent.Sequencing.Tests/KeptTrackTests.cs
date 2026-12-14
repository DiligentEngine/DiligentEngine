using System;
using Diligent.Core.Serialization;
using Diligent.Xml;
using Diligent.Xml.Serialization;
using Xunit;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Sequencing.Tests;

/// A track kind standing for one a plugin adds: registered, then taken back as the plugin unloads.
public sealed class GainSequenceTrack : SequenceTrack
{
    public float Gain;

    public override float Duration => 2.0f;

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "The base says a kind may reflect; this one does not, and must say so to match.")]
    public override SequenceTrackRunner? Begin(SequenceTrackContext context) => null;

    public override void Serialize(ISerializer ar)
    {
        base.Serialize(ar);
        float gain = Gain;
        SerializeValue(ar, "gain", ref gain);
        Gain = gain;
    }
}

/// A track whose kind is not loaded is kept as it came, in binary and in XML, and is its kind
/// again once loaded.
public class KeptTrackTests
{
    /// The plugin's kind, there or not.
    private static void GainKind(bool there)
    {
        if (there)
        {
            SequenceTracks.Register<GainSequenceTrack>();
        }
        else
        {
            SequenceTracks.Unregister<GainSequenceTrack>();
        }
    }

    /// Two property tracks, the gain track, then an event track.
    private static Sequence WithGain()
    {
        Sequence sequence = new Sequence();
        sequence.Bindings.Add(new SequenceBinding("Mentor"));
        sequence.Bindings.Add(new SequenceBinding("Lamp"));
        PropertySequenceTrack position = new PropertySequenceTrack();
        position.Name = "position";
        position.Binding = 0;
        sequence.Tracks.Add(position);
        PropertySequenceTrack brightness = new PropertySequenceTrack();
        brightness.Name = "brightness";
        brightness.Binding = 1;
        sequence.Tracks.Add(brightness);
        GainSequenceTrack gain = new GainSequenceTrack();
        gain.Name = "Swell";
        gain.Binding = 1;
        gain.Gain = 0.25f;
        sequence.Tracks.Add(gain);
        EventSequenceTrack events = new EventSequenceTrack();
        events.Name = "events";
        events.Keys.Add(new SequenceEventKey(0.5f, "cue", "gate"));
        sequence.Tracks.Add(events);
        return sequence;
    }

    private static byte[] WriteBinary(Sequence sequence)
    {
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
        sequence.Serialize(writer);
        Assert.True(writer.IsOk);
        return stream.Bytes.ToArray();
    }

    private static bool ReadBinary(byte[] bytes, Sequence outSequence)
    {
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        _ = stream.Write(bytes);
        Assert.Equal(0, stream.Seek(0, System.IO.SeekOrigin.Begin));
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        outSequence.Serialize(reader);
        return reader.IsOk;
    }

    private static string WriteXml(Sequence sequence)
    {
        XmlSerializer writer = new XmlSerializer();
        sequence.Serialize(writer);
        Assert.True(writer.IsOk);
        return writer.GetOutput();
    }

    private static bool ReadXml(string text, Sequence outSequence)
    {
        XmlDocument document = new XmlDocument();
        if (document.Parse(text) != XmlResult.Ok)
        {
            return false;
        }

        XmlSerializer reader = new XmlSerializer(document);
        outSequence.Serialize(reader);
        return reader.IsOk;
    }

    /// Written in one format and read back in it.
    private static bool RoundTrip(bool xml, Sequence sequence, Sequence outSequence) =>
        xml ? ReadXml(WriteXml(sequence), outSequence)
            : ReadBinary(WriteBinary(sequence), outSequence);

    /// Read with the kind there: the track is its own kind again, with what it held.
    private static void CheckGainBack(Sequence read)
    {
        Assert.Equal(4, read.Tracks.Count);
        GainSequenceTrack gain = Assert.IsType<GainSequenceTrack>(read.Tracks[2]);
        Assert.Equal(0.25f, gain.Gain);
        Assert.Equal("Swell", gain.Name);
        Assert.Equal(1, gain.Binding);
        // The track after it read in step.
        EventSequenceTrack events = Assert.IsType<EventSequenceTrack>(read.Tracks[3]);
        Assert.Equal("gate", Assert.Single(events.Keys).Value);
    }

    [Fact]
    public void ATrackWhoseKindIsNotLoadedIsKeptAsItCameAndIsItsKindAgainOnceLoaded()
    {
        SequenceTracks.RegisterTypes();
        try
        {
            foreach (bool xml in new[] { false, true })
            {
                GainKind(true);
                Sequence original = WithGain();
                byte[] bytes = [];
                string text = string.Empty;
                if (xml)
                {
                    text = WriteXml(original);
                }
                else
                {
                    bytes = WriteBinary(original);
                }

                GainKind(false); // the plugin unloads
                Sequence without = new Sequence();
                Assert.True(xml ? ReadXml(text, without) : ReadBinary(bytes, without));
                Assert.Equal(4, without.Tracks.Count);
                KeptSequenceTrack kept = Assert.IsType<KeptSequenceTrack>(without.Tracks[2]);
                Assert.Equal(typeof(GainSequenceTrack).FullName, kept.Kind);
                Assert.Equal(xml, kept.Text);
                Assert.Null(kept.Begin(default)); // it plays nothing
                Assert.IsType<EventSequenceTrack>(without.Tracks[3]);
                Assert.Equal(2, without.Bindings.Count);

                // Saved again without the kind, the track goes back as it came.
                Sequence saved = new Sequence();
                Assert.True(RoundTrip(xml, without, saved));
                Assert.IsType<KeptSequenceTrack>(saved.Tracks[2]);

                GainKind(true); // the plugin is back
                Sequence back = new Sequence();
                Assert.True(RoundTrip(xml, saved, back));
                CheckGainBack(back);
            }
        }
        finally
        {
            GainKind(false);
        }
    }

    /// The editor reads a sequence as text and keeps its undo steps as binary: a track kept from
    /// text goes through binary in its own form and comes back out as the text it was.
    [Fact]
    public void ATrackKeptFromTextSurvivesABinaryCopyAndIsWrittenBackAsItsText()
    {
        SequenceTracks.RegisterTypes();
        try
        {
            GainKind(true);
            Sequence original = WithGain();
            string text = WriteXml(original);
            GainKind(false);
            Sequence fromText = new Sequence();
            Assert.True(ReadXml(text, fromText));

            Sequence copied = new Sequence();
            Assert.True(ReadBinary(WriteBinary(fromText), copied));
            KeptSequenceTrack kept = Assert.IsType<KeptSequenceTrack>(copied.Tracks[2]);
            Assert.True(kept.Text);

            GainKind(true);
            Sequence back = new Sequence();
            Assert.True(ReadXml(WriteXml(copied), back));
            CheckGainBack(back);
        }
        finally
        {
            GainKind(false);
        }
    }

    [Fact]
    public void TheKeptTrackIsNotAKindTheEditorOffers()
    {
        SequenceTracks.RegisterTypes();
        foreach (Type kind in SequenceTracks.Kinds)
        {
            Assert.NotEqual(typeof(KeptSequenceTrack), kind);
        }

        Assert.True(GlobalSerializableRegistry.Current.IsRegistered(KeptSequenceTrack.TypeId),
            "its reader is");
    }
}
