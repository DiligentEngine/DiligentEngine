using Diligent.Behavior;
using Diligent.Engine.Behavior;
using Diligent.Input;

namespace Diligent.Editor.Play;

/// Scripted input (pie_run): a timeline source in place of the viewport's, on this tab's game
/// instance and, while this tab holds it, the input subsystem, so the other tabs keep their own.
/// Advanced in OnUpdate by the run's time; the input subsystem, which drives every run's input as
/// the embedded runtime's frame begins, before the pages, reads it on the next frame.
public sealed partial class GameEditorPage
{
    /// The source while a run scripts this tab.
    private ScriptedInputSource? m_scripted;

    /// The run time the script's zero is.
    private double m_scriptedStart;

    /// End asked: one frame letting go of everything held, then the viewport source returns.
    private bool m_scriptedEnding;
    private bool m_scriptedReleased;

    public bool IsScripted => m_scripted != null;

    /// What this tab's game reads: the script while one runs, else the viewport.
    private IInputSourceProvider ActiveSource => m_scripted ?? (IInputSourceProvider)m_viewportSource;

    public void BeginScriptedInput(ScriptedInputSource source)
    {
        DropScriptedInput();
        m_scripted = source;
        m_scripted.PointerArea = m_viewportSource.PointerArea;
        m_scriptedStart = RunTime;
        m_scriptedEnding = false;
        m_scriptedReleased = false;
        if ((m_input != null) && ReferenceEquals(m_input.ActiveSource, m_viewportSource))
        {
            m_input.SetSourceProvider(m_scripted, RunningSceneKey);
        }

        m_applicationRun?.SetInputSource(m_scripted);
    }

    public void EndScriptedInput()
    {
        if (m_scripted != null)
        {
            m_scriptedEnding = true;
        }
    }

    public bool TryGetRunBehaviorProperty(string name, out BehaviorValue value)
    {
        if (m_applicationRun == null)
        {
            value = BehaviorValue.None;
            return false;
        }

        return m_applicationRun.TryGetRunBehaviorProperty(name, out value);
    }

    public bool TryGetLevelProperty(string name, out BehaviorValue value)
    {
        value = BehaviorValue.None;
        if (!m_running || (m_scene == null))
        {
            return false;
        }

        BehaviorSystem? level = m_scene.GetSystem<BehaviorSystem>();
        return (level != null) && level.TryGetLevelProperty(name, out value);
    }

    /// Once per frame from OnUpdate.
    private void AdvanceScriptedInput()
    {
        if (m_scripted == null)
        {
            return;
        }

        // The script stands in for the viewport, so its pointer moves over the same area: the
        // game's content, in the render resolution's pixels its mouse moves are given in, which
        // follows the tab's resolution as it changes.
        m_scripted.PointerArea = m_viewportSource.PointerArea;
        if (!m_scriptedEnding)
        {
            m_scripted.Advance(RunTime - m_scriptedStart);
            return;
        }

        if (!m_scriptedReleased)
        {
            // The game reads the let-go next frame.
            m_scripted.ReleaseAll();
            m_scriptedReleased = true;
            return;
        }

        DropScriptedInput();
    }

    /// The viewport source back, where the script was installed, and the script gone.
    private void DropScriptedInput()
    {
        if (m_scripted == null)
        {
            return;
        }

        if ((m_input != null) && ReferenceEquals(m_input.ActiveSource, m_scripted))
        {
            m_input.SetSourceProvider(m_viewportSource, RunningSceneKey);
        }

        m_applicationRun?.SetInputSource(m_viewportSource);
        m_scripted = null;
        m_scriptedEnding = false;
        m_scriptedReleased = false;
    }
}
