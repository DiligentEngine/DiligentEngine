using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Diligent.Core.Logging;
using Xunit;

namespace Diligent.Editor.Project.Tests;

/// The log capture: full text, the category off the prefix, incremental polling by sequence, an
/// honest dropped count when the ring overflows, the references a line carries, and the
/// recognizers that find more in its text.
///
/// THE CASES WRITE FINISHED LINES, as every logger in this port does: `Log`'s formatting frontend
/// is gone, the level check having moved into the interpolated handler.
[Collection("EditorProjectLogging")]
public sealed class EditorLogBufferTests
{
    [Fact]
    public void EntriesKeepTheirTextAndCategoryAndPollIncrementally()
    {
        EditorLogBuffer buffer = new EditorLogBuffer(8);
        buffer.Write(LogLevel.Information, "Cook: cooked 3 of 4");
        buffer.Write(LogLevel.Warning,
            "a line with no prefix, and a very long path /some/where/deep/inside/the/project/tree/file.png");
        buffer.Write(LogLevel.Error, "Scene.Loader: not: a category");

        List<EditorLogEntry> all = [];
        ulong high = buffer.CollectSince(0, all);
        Assert.Equal(3, all.Count);
        Assert.Equal(3UL, high);
        Assert.Equal("Cook", all[0].Category);
        Assert.Equal("cooked 3 of 4", all[0].Message);
        Assert.Equal(1UL, all[0].Sequence);
        Assert.Empty(all[1].Category);
        Assert.EndsWith("file.png", all[1].Message, StringComparison.Ordinal);
        Assert.Equal("Scene.Loader", all[2].Category);
        Assert.Equal("not: a category", all[2].Message);
        Assert.Equal(LogLevel.Error, all[2].Level);
        Assert.Equal(3UL, buffer.LatestSequence);

        // Each stamped with its time since the buffer was made, in order, and the copies carry it.
        Assert.True(all[0].Time >= TimeSpan.Zero);
        Assert.True((all[1].Time >= all[0].Time) && (all[2].Time >= all[1].Time));
        {
            // The clock moves: a line written later is stamped later, and the copy says so.
            EditorLogBuffer timed = new EditorLogBuffer();
            timed.Write(LogLevel.Information, "early");
            Thread.Sleep(20);
            timed.Write(LogLevel.Information, "late");
            List<EditorLogEntry> stamped = [];
            _ = timed.CollectSince(0, stamped);
            Assert.Equal(2, stamped.Count);
            Assert.True((stamped[1].Time - stamped[0].Time) >= TimeSpan.FromMilliseconds(15));
        }

        List<EditorLogEntry> newer = [];
        Assert.Equal(high, buffer.CollectSince(high, newer));
        Assert.Empty(newer);
        buffer.Write(LogLevel.Information, "Agent: marker");
        Assert.Equal(4UL, buffer.CollectSince(high, newer));
        Assert.Single(newer);
        Assert.Equal("Agent", newer[0].Category);
    }

    [Fact]
    public void OverflowDropsTheOldestAndSaysSo()
    {
        EditorLogBuffer buffer = new EditorLogBuffer(3);
        for (int i = 0; i < 5; i++)
        {
            buffer.Write(LogLevel.Information,
                string.Format(CultureInfo.InvariantCulture, "line {0}", i));
        }

        Assert.Equal(3, buffer.Count);
        Assert.Equal(2UL, buffer.DroppedCount);
        List<EditorLogEntry> kept = [];
        Assert.Equal(5UL, buffer.CollectSince(0, kept));
        Assert.Equal(3, kept.Count);
        Assert.Equal("line 2", kept[0].Message);
        Assert.Equal("line 4", kept[2].Message);
        Assert.Equal(3UL, kept[0].Sequence);
    }

    /// Added to the global composite, it captures what the engine logs.
    [Fact]
    public void OnTheGlobalLoggerItCapturesLogOutput()
    {
        EditorLogBuffer buffer = new EditorLogBuffer(16);
        CompositeLogger composite = new CompositeLogger(LogLevel.Trace, "test");
        composite.Add(buffer);
        GlobalLogger.Init(composite);
        try
        {
            GlobalLogger.Log(LogLevel.Warning, $"Cook: something happened");
            List<EditorLogEntry> entries = [];
            Assert.Equal(1UL, buffer.CollectSince(0, entries));
            Assert.Single(entries);
            Assert.Equal("Cook", entries[0].Category);
            Assert.Equal("something happened", entries[0].Message);
        }
        finally
        {
            GlobalLogger.Shutdown();
        }
    }

    /// Writers on several threads lose nothing and corrupt nothing: every sequence is present once
    /// and every message is whole.
    [Fact]
    public void ConcurrentWritersLoseNothing()
    {
        const int Writers = 4;
        const int PerWriter = 100;
        EditorLogBuffer buffer = new EditorLogBuffer(1024);
        List<Thread> writers = [];
        for (int t = 0; t < Writers; t++)
        {
            int index = t;
            Thread writer = new Thread(() =>
            {
                for (int i = 0; i < PerWriter; i++)
                {
                    buffer.Write(LogLevel.Information, string.Format(CultureInfo.InvariantCulture,
                        "T{0}: line {1} of a message long enough to notice a tear", index, i));
                }
            });
            writers.Add(writer);
            writer.Start();
        }

        foreach (Thread writer in writers)
        {
            writer.Join();
        }
        List<EditorLogEntry> entries = [];
        Assert.Equal((ulong)(Writers * PerWriter), buffer.CollectSince(0, entries));
        Assert.Equal(Writers * PerWriter, entries.Count);
        Assert.Equal(0UL, buffer.DroppedCount);
        for (int i = 0; i < entries.Count; i++)
        {
            Assert.Equal((ulong)(i + 1), entries[i].Sequence);
            Assert.StartsWith("T", entries[i].Category, StringComparison.Ordinal);
            Assert.EndsWith("a tear", entries[i].Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AnEntryKeepsTheReferencesItsLogCallAttached()
    {
        EditorLogBuffer buffer = new EditorLogBuffer(8);
        LogReference source = LogReference.ForSource("/p/Code/A.cs", 3);
        buffer.WriteReferenced(LogLevel.Warning, [source], "Script: a problem");
        buffer.Write(LogLevel.Warning, "Script: no reference");

        List<EditorLogEntry> entries = [];
        _ = buffer.CollectSince(0, entries);
        Assert.Equal(2, entries.Count);
        Assert.Single(entries[0].References);
        Assert.Equal("/p/Code/A.cs", entries[0].References[0].Field(0));
        Assert.NotSame(source, entries[0].References[0]);
        Assert.Empty(entries[1].References);
    }

    [Fact]
    public void PathsInTheProjectBecomeSourceReferencesWithTheirLineAndColumn()
    {
        LogReferenceRecognizers recognizers = new LogReferenceRecognizers();
        _ = recognizers.Add(LogReferenceRecognizers.SourcePath("/home/me/Game/"));

        // A compiler's file(line,col), with the part taking in the numbers.
        const string Build = "/home/me/Game/Code/Player.cs(12,5): error: no 'speed'";
        List<LogReference> found = [];
        recognizers.Recognize(Build, found);
        Assert.Single(found);
        Assert.Equal(LogReference.Source, found[0].Kind);
        Assert.Equal("/home/me/Game/Code/Player.cs", found[0].Field(0));
        Assert.Equal("12", found[0].Field(1));
        Assert.Equal("5", found[0].Field(2));
        Assert.Equal("/home/me/Game/Code/Player.cs(12,5)",
            Build.Substring(found[0].Start, found[0].Length));

        // file:line:col, a path in the Code folder read under the project, a Windows path, and a
        // path that ends a sentence.
        found.Clear();
        recognizers.Recognize(
            "see Code/Enemies/Boss.cs:7 and \\home\\me\\Game\\Sources\\a.png. Also /home/me/Game/x.cs:3:9.",
            found);
        Assert.Equal(3, found.Count);
        Assert.Equal("/home/me/Game/Code/Enemies/Boss.cs", found[0].Field(0));
        Assert.Equal("7", found[0].Field(1));
        Assert.Empty(found[0].Field(2));
        Assert.Equal("/home/me/Game/Sources/a.png", found[1].Field(0));
        Assert.Empty(found[1].Field(1));
        Assert.Equal("/home/me/Game/x.cs", found[2].Field(0));
        Assert.Equal("9", found[2].Field(2));

        // A path outside the project, and a word that only contains "Code/", are not.
        found.Clear();
        recognizers.Recognize("/home/other/Game/Code/A.cs:1 and MyCode/x.cs", found);
        Assert.Empty(found);
    }

    [Fact]
    public void TheIdsOfKnownAssetsBecomeAssetReferencesOverlapsKeepTheFirst()
    {
        Guid known = Guid.Parse("0e9b3a52-1c1f-4c2e-9d3b-5a7f1e2d3c4b");
        LogReferenceRecognizers recognizers = new LogReferenceRecognizers();
        _ = recognizers.Add(LogReferenceRecognizers.AssetId(id => id == known));
        _ = recognizers.Add(LogReferenceRecognizers.SourcePath("/p"));

        const string Message =
            "{0e9b3a52-1c1f-4c2e-9d3b-5a7f1e2d3c4b} reads /p/Code/a.cs; 11111111-2222-3333-4444-555555555555 is unknown";
        List<LogReference> found = [];
        recognizers.Recognize(Message, found);
        Assert.Equal(2, found.Count);
        Assert.Equal(LogReference.Asset, found[0].Kind);
        Assert.Equal(0, found[0].Start);

        // The braces too.
        Assert.Equal(38, found[0].Length);
        Assert.Equal(LogReference.Source, found[1].Kind);

        // A line's references: the attached first, then the recognized.
        LogReference attached = LogReference.ForSource("/p/Code/b.cs");
        List<LogReference> all = [];
        recognizers.Of(Message, [attached], all);
        Assert.Equal(3, all.Count);
        Assert.Equal("/p/Code/b.cs", all[0].Field(0));
        Assert.Equal(LogReference.Asset, all[1].Kind);

        // A path that a longer one already covers is dropped: the first, else the longer, is kept.
        LogReferenceRecognizers overlapping = new LogReferenceRecognizers();
        _ = overlapping.Add(LogReferenceRecognizers.SourcePath("/p"));
        _ = overlapping.Add(LogReferenceRecognizers.SourcePath("/p/Code"));
        List<LogReference> one = [];
        overlapping.Recognize("at /p/Code/a.cs:4", one);
        Assert.Single(one);
        Assert.Equal("/p/Code/a.cs", one[0].Field(0));
        Assert.Equal("4", one[0].Field(1));
    }

    /// A behaviour's problems name their file by its source path under Code/: a compile error's
    /// place, and each frame of a fault's stack, link to the file at the line. A recognized place
    /// over an attached reference's part links once.
    [Fact]
    public void ABehavioursProblemsLinkToTheFileAtTheLine()
    {
        LogReferenceRecognizers recognizers = new LogReferenceRecognizers();
        _ = recognizers.Add(LogReferenceRecognizers.SourcePath("/home/me/Game"));
        List<LogReference> found = [];

        recognizers.Recognize("Code/Scripts/Player.cs(12,4): error: 'speed' is not declared",
            found);
        Assert.Single(found);
        Assert.Equal("/home/me/Game/Code/Scripts/Player.cs", found[0].Field(0));
        Assert.Equal("12", found[0].Field(1));
        Assert.Equal("4", found[0].Field(2));

        found.Clear();
        recognizers.Recognize(
            "Code/Scripts/Player.cs(7,1): exception: Null pointer access\n  at void Player::onUpdate(float) (Code/Scripts/Player.cs:7)\n  at void Base::tick() (Code/Scripts/Base.cs:30)",
            found);
        Assert.Equal(3, found.Count);
        Assert.Equal("/home/me/Game/Code/Scripts/Player.cs", found[1].Field(0));
        Assert.Equal("7", found[1].Field(1));
        Assert.Equal("/home/me/Game/Code/Scripts/Base.cs", found[2].Field(0));
        Assert.Equal("30", found[2].Field(1));

        // An attached reference over a part: the recognized one there is dropped.
        const string Message = "Code/Scripts/Player.cs:12: bad";
        LogReference attached = LogReference.ForSource("Code/Scripts/Player.cs", 12);
        attached.Length = 25;
        List<LogReference> all = [];
        recognizers.Of(Message, [attached], all);
        Assert.Single(all);
        Assert.Equal("Code/Scripts/Player.cs", all[0].Field(0));
    }
}

/// THE GLOBAL LOGGER IS PROCESS WIDE, so the case that installs one cannot run beside another that
/// reads it. The suite's other cases are in this collection too, since they share the buffer type's
/// clock and nothing else: keeping them together costs nothing and keeps the install serialised.
[CollectionDefinition("EditorProjectLogging", DisableParallelization = true)]
public sealed class EditorProjectLoggingCollection;
