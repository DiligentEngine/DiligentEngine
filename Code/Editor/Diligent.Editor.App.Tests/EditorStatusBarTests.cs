using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Xunit;

namespace Diligent.Editor.App.Tests;

/// EditorStatusBar over the editor's own frame (Data/Editor/Shell.xml): the message line; the job
/// with its name, progress and count, a sweep when its length is unknown, hidden when none runs;
/// the MCP item, always shown, lit while the host listens, naming a call still running and
/// showing the MCP panel when clicked; a frame without the items skipped. And the toasts: over
/// the frame's dock, the same message again counted on the one shown, an error staying until it
/// is dismissed while the rest go.
public class EditorStatusBarTests
{
    [Fact]
    public void TheMessageAJobWithItsProgressAndCountOrASweepTheMcpItemAJobHiddenWhenNoneRuns()
    {
        Node? frame = LoadFrame();
        Assert.NotNull(frame);

        EditorStatusBar status = new EditorStatusBar(frame);
        Node? job = frame.FindElement("status-job");
        Node? agent = frame.FindElement("status-agent");
        ProgressBar? progress = frame.FindElement("status-job-progress") as ProgressBar;
        Label? count = frame.FindElement("status-job-count") as Label;
        Assert.NotNull(job);
        Assert.NotNull(agent);
        Assert.NotNull(progress);
        Assert.NotNull(count);

        // Nothing running; the MCP item, off.
        Assert.False(job.Displayed);
        Assert.True(agent.Displayed);
        Assert.Equal("MCP off", status.AgentText);
        Assert.False(status.AgentListening);
        Assert.Equal(string.Empty, status.AgentCall);

        status.SetMessage("Saved 'Level 1'.");
        Assert.Equal("Saved 'Level 1'.", status.Message);

        // What the editor runs on.
        status.SetBuild("Debug, Vulkan, NVIDIA GeForce RTX 2060");
        Assert.Equal("Debug, Vulkan, NVIDIA GeForce RTX 2060", status.BuildText);

        status.SetJob("Export: Linux", 0.25f, "3 of 12");
        Assert.True(status.ShowsJob);
        Assert.True(job.Displayed);
        Assert.Equal("Export: Linux",
            ((Label)frame.FindElement("status-job-name")!).Text);
        Assert.False(progress.Indeterminate);
        Assert.True(System.Math.Abs(progress.Value - 0.25) < 1e-6);
        Assert.Equal("3 of 12", count.Text);
        Assert.True(count.Displayed);

        // Its length unknown: a sweep, no count.
        status.SetJob("Cooking", -1.0f, string.Empty);
        Assert.True(progress.Indeterminate);
        Assert.False(count.Displayed);

        status.ClearJob();
        Assert.False(status.ShowsJob);
        Assert.False(job.Displayed);
        Assert.False(progress.Indeterminate);

        status.SetAgent(true, "MCP 7405", "asset_cook", "MCP: listening on 127.0.0.1:7405");
        Assert.True(status.ShowsAgent);
        Assert.True(status.AgentListening);
        Assert.True(((UIWidget)frame.FindElement("status-agent-dot")!).HasClass("on"));
        Assert.Equal("MCP 7405", status.AgentText);
        Assert.Equal("asset_cook", status.AgentCall);

        Button? button = frame.FindElement("status-agent-text") as Button;
        Assert.NotNull(button);
        Assert.Equal("MCP: listening on 127.0.0.1:7405", button.Tooltip);

        status.SetAgent(true, "MCP 7405", string.Empty, "MCP: listening on 127.0.0.1:7405");
        Assert.Equal(string.Empty, status.AgentCall);
        Assert.False(((Label)frame.FindElement("status-agent-call")!).Displayed);

        status.SetAgent(false, "MCP off", string.Empty, "MCP: stopped");
        Assert.True(status.ShowsAgent);
        Assert.True(agent.Displayed);
        Assert.False(status.AgentListening);
        Assert.Equal("MCP: stopped", button.Tooltip);

        int clicks = 0;
        status.SetOnAgentClicked(() => clicks++);
        Assert.True(button.HandleActivate());
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void AFrameWithoutItsItemsIsSkippedNotAFault()
    {
        Panel bare = new Panel();
        EditorStatusBar status = new EditorStatusBar(bare);
        status.SetMessage("nothing to show it on");
        status.SetJob("Cooking", -1.0f, string.Empty);
        status.SetAgent(true, "MCP 7405", string.Empty, string.Empty);

        // Nothing to click.
        status.SetOnAgentClicked(() => { });
        Assert.Equal(string.Empty, status.Message);
        Assert.Equal(string.Empty, status.AgentText);
        Assert.False(status.AgentListening);
        Assert.False(status.ShowsJob);
        Assert.False(status.ShowsAgent);
    }

    /// The editor's work on the job item: a running job by its title and step, how far and its
    /// step of how many, ahead of a cook; a cook alone a sweep with no count; neither, no item.
    [Fact]
    public void TheWorkShownAJobAheadOfACookACookASweepNeitherNothing()
    {
        Node? frame = LoadFrame();
        Assert.NotNull(frame);

        EditorStatusBar status = new EditorStatusBar(frame);
        Label name = (Label)frame.FindElement("status-job-name")!;
        ProgressBar progress = (ProgressBar)frame.FindElement("status-job-progress")!;
        Label count = (Label)frame.FindElement("status-job-count")!;

        JobProgress work = new JobProgress
        {
            Active = true,
            Title = "Export",
            Step = "Linux",
            Fraction = 0.5f,
            StepIndex = 2,
            StepCount = 12,
        };

        // A cook beside it: the job is shown.
        status.ShowWork(work, true);
        Assert.True(status.ShowsJob);
        Assert.Equal("Export: Linux", name.Text);
        Assert.False(progress.Indeterminate);
        Assert.True(System.Math.Abs(progress.Value - 0.5) < 1e-6);
        Assert.Equal("3 of 12", count.Text);
        Assert.True(count.Displayed);

        // No steps: the title alone, no count.
        work.Step = string.Empty;
        work.StepCount = 0;
        status.ShowWork(work, false);
        Assert.Equal("Export", name.Text);
        Assert.False(count.Displayed);

        work.Active = false;
        status.ShowWork(work, true);
        Assert.True(status.ShowsJob);
        Assert.Equal("Cooking", name.Text);
        Assert.True(progress.Indeterminate);
        Assert.False(count.Displayed);

        status.ShowWork(work, false);
        Assert.False(status.ShowsJob);
        Assert.False(progress.Indeterminate);
    }

    /// The toasts stack over the frame's dock (above the status bar), else over the frame.
    [Fact]
    public void TheToastsGoOverTheDockElseTheFrame()
    {
        Node? frame = LoadFrame();
        Assert.NotNull(frame);

        Node into = EditorWindow.ToastsInto(frame);
        Assert.Same(frame.FindElement("frame-dock"), into);
        Assert.NotSame(frame, into);

        Panel bare = new Panel();
        Assert.Same(bare, EditorWindow.ToastsInto(bare));
    }

    [Fact]
    public void TheSameNoticeAgainCountsOnTheOneShownAnotherStacks()
    {
        ToastBed bed = new ToastBed();
        ulong first = EditorWindow.PostNotice(bed.Host, NoticeKind.Warning, "Cook: 1 failed");
        ulong again = EditorWindow.PostNotice(bed.Host, NoticeKind.Warning, "Cook: 1 failed");
        Assert.NotEqual(first, again);
        Assert.Equal(1, bed.Host.ShownCount);

        ToastCard? card = bed.Host.GetCard(first);
        Assert.NotNull(card);
        Assert.Equal(2u, card.Count);
        Assert.Equal(ToastSeverity.Warning, card.Severity);
        Assert.Equal("Cook: 1 failed", card.TitlePart!.Text);

        _ = EditorWindow.PostNotice(bed.Host, NoticeKind.Info, "Saved");
        Assert.Equal(2, bed.Host.ShownCount);
        Assert.Equal(2u, bed.Host.GetCard(first)!.Count);
    }

    [Fact]
    public void AnErrorStaysUntilDismissedTheRestGo()
    {
        ToastBed bed = new ToastBed();
        ulong error = EditorWindow.PostNotice(bed.Host, NoticeKind.Error, "Export failed");
        ulong info = EditorWindow.PostNotice(bed.Host, NoticeKind.Info, "Saved");
        Assert.Equal(ToastSeverity.Error, bed.Host.GetCard(error)!.Severity);

        // A notice stays its five seconds, then goes.
        bed.Host.Tick(4.5f);
        Assert.True(bed.Host.IsShown(info));
        bed.Host.Tick(1.0f);
        Assert.False(bed.Host.IsShown(info));

        // An error stays.
        bed.Host.Tick(600.0f);
        Assert.True(bed.Host.IsShown(error));
        Assert.True(bed.Host.Dismiss(error));
        Assert.False(bed.Host.IsShown(error));
    }

    /// The editor's frame, read from the repository's Data with every element the window
    /// registers.
    private static Node? LoadFrame() => MarkupFixtures.LoadMarkup(EditorWindow.FramePath);

    /// A host in a root of a GUI of its own; its clock advanced by hand.
    private sealed class ToastBed
    {
        internal ToastBed()
        {
            Root = GuiFixtures.NewScene(800.0f, 600.0f);
            Root.AddChild(Host);
        }

        internal SceneRoot Root { get; }

        internal ToastHost Host { get; } = new ToastHost();
    }
}
