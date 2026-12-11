using System;
using System.Text;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.PropertyAnimation;
using Diligent.Sequencing.Resource;
using Diligent.Xml.Serialization;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Sequencing.Pipeline.Tests;

/// A sequence asset saved before a property track's target had a source (version 0: the target under
/// `component`, a component's name) reads with the target as a component's.
public sealed class LegacySequenceTests
{
    [Fact]
    public void ASequenceSavedBeforeSourcesReadsItsPropertyTargetsAsComponents()
    {
        // The track kinds a read makes.
        SequenceResources.RegisterAll();
        SequenceAsset asset = new SequenceAsset();
        asset.Source.Sequence.Bindings.Add(new SequenceBinding("Mentor"));
        PropertySequenceTrack walk = new PropertySequenceTrack
        {
            Name = "walk",
            Binding = 0,
        };
        walk.Property.Target = TrackTargets.Transform;
        walk.Property.PropertyPath = "Position";
        walk.Property.Kind = TrackValueKind.Float3;
        walk.Property.Channels[0].AddKey(new CurveKey(0.0f, 0.0f));
        walk.Property.Channels[0].AddKey(new CurveKey(2.0f, 4.0f));
        asset.Source.Sequence.Tracks.Add(walk);
        EventSequenceTrack cues = new EventSequenceTrack();
        cues.Keys.Add(new SequenceEventKey(1.0f, "cue", "gate"));
        asset.Source.Sequence.Tracks.Add(cues);

        Core.IO.MemoryStream written = new Core.IO.MemoryStream();
        {
            XmlSerializerContext context = new XmlSerializerContext(written, SerializeMode.Write);
            asset.Serialize(context.Serializer);
            context.Flush(written);
        }

        string text = Encoding.UTF8.GetString(written.Bytes);
        Assert.Contains("dataVersions", text, StringComparison.Ordinal);

        // The version 0 shape: no envelope of its own, and the target under `component`.
        int begin = text.IndexOf("<array name=\"dataVersions\"", StringComparison.Ordinal);
        int end = text.IndexOf("</array>", begin, StringComparison.Ordinal);
        Assert.True((begin >= 0) && (end > begin));
        text = text.Remove(begin, end + "</array>".Length - begin);
        Assert.Contains("<string name=\"source\">component</string>", text,
            StringComparison.Ordinal);
        text = text.Replace("<string name=\"source\">component</string>",
            "<string name=\"component\">Transform</string>", StringComparison.Ordinal);
        text = text.Replace("<string name=\"target\">Transform</string>", string.Empty,
            StringComparison.Ordinal);

        Core.IO.MemoryStream old = new Core.IO.MemoryStream();
        _ = old.Write(Encoding.UTF8.GetBytes(text));
        _ = old.Seek(0, System.IO.SeekOrigin.Begin);
        XmlSerializerContext reading = new XmlSerializerContext(old, SerializeMode.Read);
        SequenceAsset read = new SequenceAsset();
        read.Serialize(reading.Serializer);
        Assert.True(reading.Serializer.IsPayloadOk);
        Sequence sequence = read.Source.Sequence;
        Assert.Equal(2, sequence.Tracks.Count);
        PropertySequenceTrack? property = sequence.Tracks[0] as PropertySequenceTrack;
        Assert.NotNull(property);
        Assert.Equal(PropertyTargetSources.Component, property.Property.Source);
        Assert.Equal(TrackTargets.Transform, property.Property.Target);
        Assert.Equal("Position", property.Property.PropertyPath);
        Assert.True(Abs(property.Property.Channels[0].Evaluate(2.0f) - 4.0f) < 0.001f);
        Assert.Equal("cue", ((EventSequenceTrack)sequence.Tracks[1]).Keys[0].Name);
    }
}
