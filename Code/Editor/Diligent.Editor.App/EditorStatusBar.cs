using System;
using System.Globalization;
using System.Text;
using Diligent.Editor.Project;
using Diligent.GUI;

namespace Diligent.Editor.App;

// EditorStatusBar: what the frame's status bar says, over its items by id: the message
// (`status-message`: the context's status line), the job at the end (`status-job`: its name, a
// progress bar, its count; a sweep when its length is unknown, as a cook's; hidden when none runs)
// and the MCP host (`status-agent`, always shown: a dot lit while it listens, its port or "off", the
// tool of a call still running beside it; clicked, it shows the MCP panel).

public sealed class EditorStatusBar
{
    // The frame's: the tree holds them, and the window lets this go before the frame.
    private readonly Label? m_message;
    private readonly Node? m_job;
    private readonly Label? m_jobName;
    private readonly ProgressBar? m_jobProgress;
    private readonly Label? m_jobCount;
    private readonly Node? m_agentItem;
    private readonly Button? m_agent;
    private readonly UIWidget? m_agentDot;
    private readonly Label? m_agentCall;
    private readonly Label? m_build;

    /// Over `frame`'s items; one it lacks is skipped.
    public EditorStatusBar(Node frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        m_message = frame.FindElement("status-message") as Label;
        m_job = frame.FindElement("status-job");
        m_jobName = frame.FindElement("status-job-name") as Label;
        m_jobProgress = frame.FindElement("status-job-progress") as ProgressBar;
        m_jobCount = frame.FindElement("status-job-count") as Label;
        m_agentItem = frame.FindElement("status-agent");
        m_agent = frame.FindElement("status-agent-text") as Button;
        m_agentDot = frame.FindElement("status-agent-dot") as UIWidget;
        m_agentCall = frame.FindElement("status-agent-call") as Label;
        m_build = frame.FindElement("status-build") as Label;
        ClearJob();
        SetAgent(false, "MCP off", string.Empty,
            "MCP: stopped. Show the MCP panel to start it");
    }

    /// What the editor runs on (AboutBox.BuildLine); empty with no build item.
    public string BuildText => (m_build != null) ? m_build.Text : string.Empty;

    /// What the editor runs on: its configuration, the graphics API and the adapter.
    public void SetBuild(string text)
    {
        if (m_build != null)
        {
            m_build.Text = text;
            m_build.Tooltip = "This build's configuration, its graphics API and its adapter";
        }
    }

    /// The message shown; empty with no message item. The label's.
    public string Message => (m_message != null) ? m_message.Text : string.Empty;

    public bool ShowsJob => (m_job != null) && m_job.Displayed;

    public bool ShowsAgent => (m_agentItem != null) && m_agentItem.Displayed;

    /// The item's text; empty with no item.
    public string AgentText => (m_agent != null) ? m_agent.Text : string.Empty;

    /// Whether the dot is lit.
    public bool AgentListening => (m_agentDot != null) && m_agentDot.HasClass("on");

    /// The tool of the call still running; empty with none.
    public string AgentCall =>
        ((m_agentCall != null) && m_agentCall.Displayed) ? m_agentCall.Text : string.Empty;

    public void SetMessage(string text)
    {
        if (m_message != null)
        {
            m_message.Text = text;
        }
    }

    /// A job running: its name, how far (0 to 1; below 0 when its length is unknown) and its count
    /// ("12 of 40"; empty: none).
    public void SetJob(string name, float fraction, string count)
    {
        if (m_job != null)
        {
            m_job.Displayed = true;
        }

        if (m_jobName != null)
        {
            m_jobName.Text = name;
        }

        if (m_jobProgress != null)
        {
            m_jobProgress.Indeterminate = fraction < 0.0f;
            if (fraction >= 0.0f)
            {
                m_jobProgress.Value = System.Math.Clamp(fraction, 0.0f, 1.0f);
            }
        }

        if (m_jobCount != null)
        {
            m_jobCount.Text = count;
            m_jobCount.Displayed = count.Length > 0;
        }
    }

    /// No job running.
    public void ClearJob()
    {
        if (m_job != null)
        {
            m_job.Displayed = false;
        }

        if (m_jobProgress != null)
        {
            // No sweep animates unseen.
            m_jobProgress.Indeterminate = false;
        }
    }

    /// The job item from the editor's work: a running job (its title and step, how far, its step of
    /// how many), else a cook (its length unknown: a sweep), else none.
    public void ShowWork(JobProgress job, bool cooking)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (job.Active)
        {
            StringBuilder name = new StringBuilder(job.Title);
            if (job.Step.Length > 0)
            {
                _ = name.Append(CultureInfo.InvariantCulture, $": {job.Step}");
            }

            string count = (job.StepCount > 0)
                ? string.Create(CultureInfo.InvariantCulture,
                    $"{job.StepIndex + 1} of {job.StepCount}")
                : string.Empty;
            SetJob(name.ToString(), job.Fraction, count);
        }
        else if (cooking)
        {
            SetJob("Cooking", -1.0f, string.Empty);
        }
        else if (ShowsJob)
        {
            ClearJob();
        }
    }

    /// The MCP host's item: whether it listens (the dot lit), its text ("MCP 7405", "MCP off"), the
    /// tool of a call still running (empty: none) and the item's tooltip.
    public void SetAgent(bool listening, string text, string runningCall, string tooltip)
    {
        if (m_agent != null)
        {
            if (m_agent.Text != text)
            {
                m_agent.Text = text;
            }

            if (m_agent.Tooltip != tooltip)
            {
                m_agent.Tooltip = tooltip;
            }
        }

        if ((m_agentDot != null) && (m_agentDot.HasClass("on") != listening))
        {
            if (listening)
            {
                m_agentDot.AddClass("on");
            }
            else
            {
                m_agentDot.RemoveClass("on");
            }
        }

        if (m_agentCall != null)
        {
            if (m_agentCall.Text != runningCall)
            {
                m_agentCall.Text = runningCall;
            }

            m_agentCall.Displayed = runningCall.Length > 0;
        }
    }

    /// What a click on the MCP item does (shows the MCP panel).
    public void SetOnAgentClicked(System.Action? clicked) => m_agent?.SetOnClick(clicked);
}
