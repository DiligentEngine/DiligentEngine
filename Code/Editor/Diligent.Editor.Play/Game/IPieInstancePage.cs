using System;
using System.Collections.Generic;
using Diligent.Behavior;
using Diligent.Editor.Scene;
using Diligent.Input;

namespace Diligent.Editor.Play;

/// Where a PIE instance's run behavior stands.
public enum PieRunBehaviorState
{
    /// The project has no run behavior, or the run has not started one.
    None,

    Running,

    /// It stopped on its own: a fault in one of its calls, or it did not instantiate.
    /// IPieInstancePage.RunBehaviorFault says which.
    Faulted,
}

/// What one play-in-editor instance, a Game tab, lets the PIE tools act through: beyond what the
/// scene tools read (IGameScenePage: its id, whether it runs and its scene), its run's start and
/// stop, the state of the run, a capture of what it renders, scripted input in place of the
/// viewport's, and the resolution it draws at. The Game page implements it; a module reaches it
/// with `page as IPieInstancePage`.
public interface IPieInstancePage : IGameScenePage
{
    /// Play was asked for and the run waits on the cook.
    bool IsStarting { get; }

    /// The scene the run is in, empty when it has none (a behaviour that owns boot, between
    /// levels).
    string SceneName { get; }

    /// Seconds of frames since the run started, unscaled: it keeps going while the game has its
    /// scene paused at time scale 0 (behind a menu, which still works). Scripted input is timed by
    /// it.
    double RunTime { get; }

    /// Frames rendered since the run started.
    ulong FrameCount { get; }

    /// The run behavior's state, and the reason a faulted one stopped.
    PieRunBehaviorState RunBehaviorState { get; }

    string RunBehaviorFault { get; }

    /// The latest capture request's state, as it advances frame by frame. BORROWED.
    ViewportCapture LastViewportCapture { get; }

    /// A script is installed (until the viewport's input is back).
    bool IsScripted { get; }

    /// The chosen resolution entry's key.
    string ResolutionKey { get; }

    /// The tab previews a phone held upright (its Phone toggle).
    bool PhonePreview { get; }

    /// The chosen quality entry's key.
    string QualityKey { get; }

    /// Asks for a cook and starts the run once the cook is idle; nothing while running.
    void Play();

    /// Stops the run; the tab stays open.
    ///
    /// NOT `Stop`, which the Beef called it: CA1716 refuses a virtual or interface member named for
    /// a reserved word in another language, VB's Stop here, and the rule is a build error in this
    /// solution (the thumbnail stage's StopPlayback is the precedent). The page's own method keeps
    /// the name.
    void StopRun();

    /// Asks for the viewport's next rendered frame, after the game's own UI and overlays, as a PNG
    /// at `path` (its directory must exist), replacing a pending request.
    void RequestViewportCapture(string path);

    /// Reads a tunable of the run behavior; false without one, or with no such tunable.
    ///
    /// THE BEEF READ A SCRIPT VALUE through the script object model. A behaviour's tunables are
    /// declared here (BehaviorProperties), so the value is a BehaviorValue and the read goes
    /// through the run.
    bool TryGetRunBehaviorProperty(string name, out BehaviorValue value);

    /// Reads a tunable of the running scene's behaviour; false without one or with no such
    /// tunable.
    bool TryGetLevelProperty(string name, out BehaviorValue value);

    /// Plays `source` into this instance in place of the viewport's input, its time zero now: the
    /// page advances it each frame by the run's time. A script already playing is dropped.
    void BeginScriptedInput(ScriptedInputSource source);

    /// Ends the script: one frame letting go of everything it holds, then the viewport's input
    /// returns. A stop ends it at once.
    void EndScriptedInput();

    /// The resolutions the tab's dropdown offers, in its order, fresh (an export preset or a
    /// preview resolution added since shows). BORROWED: the page's own list.
    List<GameResolutionChoice> ResolutionChoices();

    /// Chooses the entry with this key as the dropdown does: shown there, kept for the project,
    /// applied at once. False when no entry has it.
    bool SelectResolution(string key);

    /// Sets the Phone toggle as a click does: shown, kept for the project, applied at once.
    /// `shown` rather than the Beef's `on`, which CA1716 refuses on an interface member.
    void SelectPhonePreview(bool shown);

    /// The quality levels the tab's quality dropdown offers, in its order: the previewed preset's
    /// level first, then the project's levels. BORROWED: the page's own list.
    List<GameQualityChoice> QualityChoices();

    /// Chooses the entry with this key as the dropdown does, for the session; applied at once.
    /// False when no entry has the key.
    bool SelectQuality(string key);
}
