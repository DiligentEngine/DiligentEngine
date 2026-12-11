using System;
using System.Text;
using Diligent.Core;
using Diligent.GUI;
using Diligent.Profiling.Tests;
using Xunit;

namespace Diligent.Profiling.GUI.Tests;

/// The scope table and the scope's detail: the call tree of the frames chosen (each thread a group,
/// the GPU's passes one, a scope's runs in one place one row, self time its children's taken out);
/// sorted by another heading a flat list of names; a filter showing the names holding its text and
/// the rows they hang from; a span cutting the scopes to it; a click choosing a row's name, a click
/// on an arrow folding it, on a heading sorting. The detail: the name's calls and times, its
/// callers, its children by name with its own time last, its calls' spread over every frame held
/// and its longest call in the frames chosen.
public class ScopeTableTests
{
    [Fact]
    public void TheCallTreeOfTheFramesChosenAScopesRunsInOnePlaceOneRow()
    {
        Bed bed = new Bed();
        Assert.Equal("Main Frame Update Physics Render Worker Job GPU Shadows", bed.Labels());
        Assert.True(bed.RowOf("Frame", out ScopeTable.Row frame));
        Assert.Equal(2u, frame.Calls);
        Assert.Equal(1u, frame.Depth);
        Assert.Equal("30.00", bed.Cell("Frame", ScopeColumn.Total));

        // 30 less Update's 22 and Render's 4.
        Assert.Equal("4.00", bed.Cell("Frame", ScopeColumn.Self));
        Assert.True(bed.RowOf("Physics", out ScopeTable.Row physics));
        Assert.Equal(3u, physics.Calls);
        Assert.Equal("15.00", bed.Cell("Physics", ScopeColumn.Total));
        Assert.Equal("5.00", bed.Cell("Physics", ScopeColumn.Mean));
        Assert.Equal("8.00", bed.Cell("Physics", ScopeColumn.Max));
        Assert.Equal("50.0%", bed.Cell("Physics", ScopeColumn.Share));

        // A group: no numbers.
        Assert.Empty(bed.Cell("Main", ScopeColumn.Total));
    }

    [Fact]
    public void AnotherHeadingSortsAFlatListOfNamesAgainTheOtherWay()
    {
        Bed bed = new Bed();
        bed.Table.SortBy(ScopeColumn.Total);
        Assert.Equal("Frame Update Physics Job Render Shadows", bed.Labels());
        bed.Table.SortBy(ScopeColumn.Total, false);
        Assert.Equal("Shadows Render Job Physics Update Frame", bed.Labels());
        bed.Table.SortBy(ScopeColumn.Calls);

        // Three calls.
        Assert.Equal("Physics", bed.Table.Rows[0].Label);

        // By a click on the headings: Self (from the end, the fourth), then again the other way.
        bed.Table.SortBy(ScopeColumn.Name);
        bed.Click(new Float2(350.0f, 12.0f));
        Assert.Equal(ScopeColumn.Self, bed.Table.SortColumn);
        Assert.True(bed.Table.SortsDescending);
        bed.Pause();
        bed.Click(new Float2(350.0f, 12.0f));
        Assert.False(bed.Table.SortsDescending);
        bed.Pause();
        bed.Click(new Float2(60.0f, 12.0f));
        Assert.Equal(ScopeColumn.Name, bed.Table.SortColumn);
    }

    [Fact]
    public void AFilterShowsTheNamesHoldingItsTextInTheTreeWithTheRowsTheyHangFrom()
    {
        Bed bed = new Bed();
        bed.Table.SetFilter("PHYS");
        Assert.Equal("Main Frame Update Physics", bed.Labels());
        bed.Table.SortBy(ScopeColumn.Total);
        Assert.Equal("Physics", bed.Labels());
    }

    [Fact]
    public void ASpanCutsTheScopesToItOneThatRanOnlyOutsideItGoes()
    {
        Bed bed = new Bed();
        bed.Focus.SetSpan(1002, 1006);
        Assert.False(bed.RowOf("Render", out _));
        Assert.True(bed.RowOf("Physics", out ScopeTable.Row physics));
        Assert.Equal(1u, physics.Calls);
        Assert.Equal("4.00", bed.Cell("Physics", ScopeColumn.Total));
        Assert.Equal("100.0%", bed.Cell("Physics", ScopeColumn.Share));
        Assert.Equal("3.00", bed.Cell("Shadows", ScopeColumn.Total));
        bed.Focus.ClearSpan();
        Assert.True(bed.RowOf("Render", out _));
    }

    [Fact]
    public void AClickOnARowChoosesItsNameOnItsArrowFoldsIt()
    {
        Bed bed = new Bed();

        // Physics.
        bed.Click(Bed.RowAt(3));
        Assert.True(bed.Focus.Name.Is(bed.Physics, false));
        bed.Pause();

        // Shadows, the GPU's.
        bed.Click(Bed.RowAt(8));
        Assert.True(bed.Focus.Name.Is(bed.Shadows, true));
        bed.Pause();

        // Frame's arrow.
        bed.Click(Bed.RowAt(1, 30.0f));
        Assert.Equal("Main Frame Worker Job GPU Shadows", bed.Labels());

        // Folding chooses nothing.
        Assert.True(bed.Focus.Name.Is(bed.Shadows, true));
        bed.Pause();
        bed.Click(Bed.RowAt(1, 30.0f));
        Assert.Equal(9, bed.Table.Rows.Count);
    }

    [Fact]
    public void TheNameChosensCallsCallersChildrenAndSpreadItsLongestCall()
    {
        Bed bed = new Bed();
        Assert.False(bed.Detail.Describe.Any);
        bed.Focus.ChooseName(bed.Update, false);
        ScopeDetail.Summary update = bed.Detail.Describe;
        Assert.True(update.Any);
        Assert.Equal(2u, update.Calls);
        Assert.Equal(22, update.TotalTicks);
        Assert.Equal(14, update.MaxTicks);
        Assert.Equal("Main", update.Lanes);
        Assert.Single(update.Callers);
        Assert.Equal("Frame (Main)", update.Callers[0]);
        Assert.Equal(2, update.Children.Count);
        Assert.Equal("Physics", update.Children[0].Name);
        Assert.Equal(15, update.Children[0].Ticks);
        Assert.True(update.Children[1].IsSelf);
        Assert.Equal(7, update.Children[1].Ticks);
        Assert.Equal(2u, update.HeldFrames);
        Assert.Equal(2u, update.HeldCalls);
        Assert.True(bed.Detail.LongestCall(out long begin, out long end));
        Assert.Equal(1001, begin);
        Assert.Equal(1015, end);

        bed.Focus.ChooseName(bed.Job, false);
        ScopeDetail.Summary job = bed.Detail.Describe;
        Assert.Single(job.Callers);
        Assert.Equal("The top of Worker", job.Callers[0]);
        Assert.Equal("Worker", job.Lanes);

        // Its spread covers every frame held; only the frames chosen's calls are lit.
        bed.Focus.ChooseName(bed.Physics, false);
        bed.Focus.SetFrame(1);
        ScopeDetail.Summary physics = bed.Detail.Describe;
        Assert.Equal(1u, physics.Calls);
        Assert.Equal(3u, physics.HeldCalls);
        uint lit = 0;
        uint counted = 0;
        for (int b = 0; b < physics.BinCounts.Count; b++)
        {
            counted += physics.BinCounts[b];
            if (physics.Lit[b])
            {
                lit++;
            }
        }

        Assert.Equal(3u, counted);
        Assert.Equal(1u, lit);
        Assert.True(bed.Detail.LongestCall(out begin, out end));
        Assert.Equal(1021, begin);
    }

    /// A table 600 by 300 (headings 24 high, rows 22; the six number columns 72 wide from the end)
    /// and a detail beside it, over frames 0 (20 ms) and 1 (10 ms), both chosen.
    private sealed class Bed
    {
        public Bed()
        {
            Frame = Source.Name("Frame");
            Update = Source.Name("Update");
            Physics = Source.Name("Physics");
            Render = Source.Name("Render");
            Job = Source.Name("Job");
            Shadows = Source.Name("Shadows");
            uint worker = Source.Thread("Worker");

            // Ticks 1000 to 1020.
            FrameRecord f0 = Source.AddFrame(20);
            KnownSource.AddScope(f0, Physics, 2, 2, 10);
            KnownSource.AddScope(f0, Physics, 2, 11, 14);
            KnownSource.AddScope(f0, Update, 1, 1, 15);
            KnownSource.AddScope(f0, Render, 1, 15, 19);
            KnownSource.AddScope(f0, Frame, 0, 0, 20);
            KnownSource.AddScopeOn(f0, worker, Job, 0, 2, 9);
            KnownSource.AddPass(f0, Shadows, 3, 6);

            // Ticks 1020 to 1030.
            FrameRecord f1 = Source.AddFrame(10);
            KnownSource.AddScope(f1, Physics, 2, 1, 5);
            KnownSource.AddScope(f1, Update, 1, 0, 8);
            KnownSource.AddScope(f1, Frame, 0, 0, 10);

            Root = new SceneRoot(new GUIContext())
            {
                Size = new Float2(1000.0f, 400.0f),
            };

            Root.EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Row;
                s.AlignItems = Align.Start;
            });

            Table.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(600.0f);
                s.Height = LayoutLength.Px(300.0f);
            });

            Detail.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(380.0f);
                s.Height = LayoutLength.Px(300.0f);
            });

            _ = Root.AddChild(Table);
            _ = Root.AddChild(Detail);
            Table.Focus = Focus;
            Detail.Focus = Focus;
            Focus.SetSource(Source);
            FrameRange both = new FrameRange
            {
                First = 0,
                Last = 1,
                Empty = false,
            };

            Focus.SetFrames(both);
            Root.UpdateLayout();
        }

        public KnownSource Source { get; } = new KnownSource();

        public SceneRoot Root { get; }

        public ProfileFocus Focus { get; } = new ProfileFocus();

        public ScopeTable Table { get; } = new ScopeTable();

        public ScopeDetail Detail { get; } = new ScopeDetail();

        public uint Frame { get; }

        public uint Update { get; }

        public uint Physics { get; }

        public uint Render { get; }

        public uint Job { get; }

        public uint Shadows { get; }

        public EventDispatcher D => Root.EventDispatcher!;

        public static Float2 RowAt(int row, float x = 100.0f) =>
            new Float2(x, 24.0f + (22.0f * row) + 11.0f);

        public void Click(Float2 at)
        {
            _ = D.InjectMouseMove(at);
            _ = D.InjectMouseDown(at, MouseButton.Left);
            _ = D.InjectMouseUp(at, MouseButton.Left);
        }

        public void Pause() => Click(new Float2(990.0f, 390.0f));

        public string Labels()
        {
            StringBuilder text = new StringBuilder();
            foreach (ScopeTable.Row row in Table.Rows)
            {
                if (text.Length != 0)
                {
                    _ = text.Append(' ');
                }

                _ = text.Append(row.Label);
            }

            return text.ToString();
        }

        /// The row labelled `label`; false: none.
        public bool RowOf(string label, out ScopeTable.Row outRow)
        {
            outRow = new ScopeTable.Row();
            foreach (ScopeTable.Row row in Table.Rows)
            {
                if (string.Equals(row.Label, label, StringComparison.Ordinal))
                {
                    outRow = row;
                    return true;
                }
            }

            return false;
        }

        public string Cell(string label, ScopeColumn column)
        {
            Assert.True(RowOf(label, out ScopeTable.Row row));
            return Table.CellText(row, column);
        }
    }
}
