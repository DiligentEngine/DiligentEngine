using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Scenes;
using Diligent.Sequencing;
using Diligent.Sequencing.Pipeline;
using Diligent.Sequencing.Resource;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using SequenceData = Diligent.Sequencing.Sequence;

namespace Diligent.Editor.Sequence.Tests;

/// The sequence panel over its markup (Data/Editor/SequencePanel.xml), a scratch project's sequence
/// and a scene: the state with no sequence and the name of one opened; a part cast from the
/// selection and Track offering every kind and the part's properties; the preview posing the scene
/// at the playhead and putting it back, standing down while the scene simulates; markers and holds
/// on the ruler; the inspector editing the chosen track as one step.
public class PanelTests
{
    [Fact]
    public void WithNoSequenceAStateSaysSoASequenceOpenedShowsItsName()
    {
        using Bed bed = new Bed();
        Node? empty = bed.Find<Node>("seq-empty");
        Node? body = bed.Find<Node>("seq-body");
        Label? name = bed.Find<Label>("seq-name");
        Assert.NotNull(empty);
        Assert.NotNull(body);
        Assert.NotNull(name);
        Assert.True(empty.Displayed);
        Assert.False(body.Displayed);
        Assert.Equal("No sequence", name.Text);

        List<SequenceTrackOffer> offers = [];
        bed.View.OfferedTracks(offers);
        Assert.Empty(offers);

        Assert.True(bed.View.LoadSequence(bed.SequenceId));
        Assert.False(empty.Displayed);
        Assert.True(body.Displayed);
        Assert.Equal("Arrival", name.Text);
    }

    [Fact]
    public void APartCastFromTheSelectionTrackOffersTheKindsAndThePartsProperties()
    {
        using Bed bed = new Bed();
        Assert.True(bed.View.LoadSequence(bed.SequenceId));

        // Every registered kind is offered (here the sequence libraries': no domain is registered).
        SequenceTrackOffer? nested = bed.Offer("Sequence");
        SequenceTrackOffer? events = bed.Offer("Event");
        Assert.NotNull(nested);
        Assert.True(nested.Enabled);
        Assert.NotNull(events);
        Assert.True(events.Enabled);

        Assert.Equal(0, bed.View.AddPartForSelected());
        Assert.Equal("Hero", Assert.Single(bed.SequenceNow.Bindings).Name);
        Assert.Equal(bed.Level.GetEntityId(bed.Hero), bed.View.CastEntity("Hero"));

        // A property track starts with what the entity shows, keyed at the playhead.
        SequenceTrackOffer? position = bed.Offer("Hero: Transform.Position");
        Assert.NotNull(position);
        bed.View.AddTrack(position);
        Assert.Single(bed.SequenceNow.Tracks);

        PropertySequenceTrack? walk = bed.SequenceNow.Tracks[0] as PropertySequenceTrack;
        Assert.NotNull(walk);
        Assert.Equal(0, walk.Binding);
        Assert.True(Near(walk.Property.Sample(0.0f).Vector.Y, 2.0f));

        // It is offered no more.
        Assert.Null(bed.Offer("Hero: Transform.Position"));
        bed.View.Undo();
        Assert.Empty(bed.SequenceNow.Tracks);
    }

    /// A part nothing casts takes the scene's one entity of its name; one with no such entity, or
    /// two, stays unfilled, and the bar names it.
    [Fact]
    public void AnUnfilledPartTakesTheOneEntityOfItsNameTheBarNamesThoseLeft()
    {
        using Bed bed = new Bed();
        Assert.True(bed.View.LoadSequence(bed.SequenceId));
        Label? unfilled = bed.Find<Label>("seq-unfilled");
        Assert.NotNull(unfilled);
        Assert.False(unfilled.Displayed);

        EntityHandle twin = bed.Level.CreateEntity("Twin");
        _ = bed.Level.CreateEntity("Twin");
        bed.View.Document.Edit("parts", sequence =>
        {
            sequence.Bindings.Add(new SequenceBinding("Hero"));
            sequence.Bindings.Add(new SequenceBinding("Mentor"));
            sequence.Bindings.Add(new SequenceBinding("Twin"));
        });

        bed.View.RequestEditSequence(bed.SequenceId, default);
        Assert.Equal(bed.Level.GetEntityId(bed.Hero), bed.View.CastEntity("Hero"));
        List<string> parts = [];
        bed.View.UnfilledParts(parts);
        Assert.Equal(["Mentor", "Twin"], parts);
        Assert.True(unfilled.Displayed);
        Assert.Equal("No entity: Mentor, Twin", unfilled.Text);

        Guid twinId = bed.Level.GetEntityId(twin);
        bed.View.SelectedEntity = () => twinId;
        bed.View.CastSelected("Twin");
        bed.View.UnfilledParts(parts);
        Assert.Equal(["Mentor"], parts);
        Assert.Equal("No entity: Mentor", unfilled.Text);
    }

    [Fact]
    public void ThePreviewPosesTheSceneAtThePlayheadAndPutsItBackItStandsDownWhileSimulating()
    {
        using Bed bed = new Bed();
        Assert.True(bed.View.LoadSequence(bed.SequenceId));
        Assert.Equal(0, bed.View.AddPartForSelected());

        SequenceTrackOffer? position = bed.Offer("Hero: Transform.Position");
        Assert.NotNull(position);
        bed.View.AddTrack(position);

        // x keyed at 1 s to 11 through the source, as a double click and a drag would.
        Assert.True(bed.View.Source.InsertKey(0, 1.0f, out TimelineKeyRef made));

        int channel = made.Channel;
        bed.View.Document.Edit("test", s =>
        {
            Span<CurveKey> keys =
                CollectionsMarshal.AsSpan(s.Tracks[0].KeyCurve(channel)!.Keys);
            keys[1].Value = 11.0f;
        });

        bed.View.Scrub(1.0f);
        Assert.True(Near(bed.Position.X, 11.0f));
        bed.View.Scrub(0.0f);
        Assert.True(Near(bed.Position.X, 1.0f));
        bed.View.Scrub(1.0f);

        // The scene simulates: what the preview posed goes back.
        bed.View.Update(0.016f, true);
        Assert.True(Near(bed.Position.X, 1.0f));
        Assert.False(bed.View.Preview.IsPosing);
        bed.View.Update(0.016f, false);
        bed.View.StopPreview();
        Assert.True(Near(bed.Position.X, 1.0f));
    }

    [Fact]
    public void MarkersAndHoldsShowOnTheRulerTheInspectorEditsTheChosenTrackAsOneStep()
    {
        using Bed bed = new Bed();
        Assert.True(bed.View.LoadSequence(bed.SequenceId));
        bed.View.Scrub(0.5f);
        bed.View.AddMarkerAtPlayhead(true);
        bed.View.Scrub(0.25f);
        bed.View.AddMarkerAtPlayhead(false);

        ITimeMarkerSource markers = bed.View.Source.Markers;
        Assert.Equal(2, markers.MarkerCount);

        TimeMarker marker = new TimeMarker();
        markers.GetMarker(0, marker);

        // Kept by time.
        Assert.True(Near(marker.Time, 0.25f));
        markers.GetMarker(1, marker);
        Assert.Equal("hold (hold)", marker.Label);
        Assert.True(bed.SequenceNow.Markers[1].Hold);

        SequenceTrackOffer? events = bed.Offer("Event");
        Assert.NotNull(events);
        bed.View.AddTrack(events);
        Assert.Single(bed.SequenceNow.Tracks);

        // Its row chosen (an event key there): the inspector shows it.
        Assert.True(bed.View.Source.InsertKey(0, 0.5f, out TimelineKeyRef made));
        Assert.NotNull(bed.View.Sheet);
        bed.View.Sheet.SetSelection([made]);
        bed.View.Update(0.016f, false);

        FieldPropertySource? inspected = bed.View.Inspected;
        Assert.NotNull(inspected);
        inspected.BeginEdit("Muted");
        inspected.CommitEdit("Muted", new PropertyWrite(new Variant(true)));
        Assert.True(bed.SequenceNow.Tracks[0].Muted);
        bed.View.Undo();
        Assert.False(bed.SequenceNow.Tracks[0].Muted);
        bed.View.Redo();
        Assert.True(bed.SequenceNow.Tracks[0].Muted);
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < 1e-3f;

    private static Node? LoadMarkup(string relative)
    {
        string data = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, data);

        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(CorePath.Join(data, relative), bytes).IsOk);

        ElementTypes.RegisterGuiElements();
        Toolkit.RegisterToolkitElements();
        MarkupLoader loader = new MarkupLoader(ElementSet.All());
        return loader.LoadFromString(System.Text.Encoding.UTF8.GetString([.. bytes]));
    }

    /// A scratch project with one sequence, "Arrival", and a scene with one entity, "Hero", at
    /// (1, 2, 3); the panel in a root.
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_sequence_panel_project";

        internal Bed()
        {
            SequenceResources.RegisterAll();
            SequencePipeline.RegisterAll();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);

            Instance? instance = SequenceCreators.CreateSequence(Project.SourceDb.RootGroup,
                "Arrival");
            Assert.NotNull(instance);
            SequenceId = instance.Id;

            Hero = Level.CreateEntity("Hero");
            Level.SetLocalPosition(Hero, new Float3(1.0f, 2.0f, 3.0f));

            Root = new SceneRoot(new GUIContext())
            {
                Size = new Float2(1400.0f, 500.0f),
            };

            Node? content = LoadMarkup(SequencePanel.MarkupPath);
            Assert.NotNull(content);
            _ = Root.AddChild(content);
            View = new SequencePanel(Context, Level, content, null);

            Guid heroId = Level.GetEntityId(Hero);
            View.SelectedEntity = () => heroId;
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal Scene Level { get; } = new Scene("Level");

        internal EntityHandle Hero { get; }

        internal Guid SequenceId { get; }

        internal SceneRoot Root { get; }

        internal SequencePanel View { get; }

        internal Float3 Position => Level.GetLocalTransform(Hero).Position;

        internal SequenceData SequenceNow => View.Document.Sequence;

        /// The offer labelled `label`; null when there is none.
        internal SequenceTrackOffer? Offer(string label)
        {
            List<SequenceTrackOffer> offers = [];
            View.OfferedTracks(offers);
            foreach (SequenceTrackOffer offer in offers)
            {
                if (offer.Label == label)
                {
                    return offer.Clone();
                }
            }

            return null;
        }

        internal T? Find<T>(string id)
            where T : Node =>
            View.Content!.FindElement(id) as T;

        public void Dispose()
        {
            View.Close();
            Level.Dispose();
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
