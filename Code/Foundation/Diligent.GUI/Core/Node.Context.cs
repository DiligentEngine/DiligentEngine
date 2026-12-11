namespace Diligent.GUI;

// How a node reaches the GUI it is in: by walking to the root. Each of these is virtual, the base
// answering its parent's and SceneRoot answering its own, so a node not under a root answers null
// for every one of them.
//
// THIS IS WHY NODE CAN NAME THE DISPATCHER, THE CONTEXT AND THE ROOT EVERYWHERE AND CALL INTO
// THEM ALMOST NOWHERE, which is the single fact that let this port approach the module's cycle at
// all. A tree assembled before it joins a GUI reaches nothing through these, so the three places
// Node does call outward are all null-guarded by construction rather than by a check someone
// remembered to write.
//
// SCENEROOT IS THE BEEF'S GUICLUSTERIMPL EXTENSION, one line of it. The rest of that file, which
// is what a cluster of roots does, stays behind as a partial port with its .bf; this line comes
// now because NotifyCommandsChanged cannot be written without it.

public partial class Node
{
    /// Where children given to this node by markup go: the node itself, or, for a widget built of
    /// parts such as a scroller or a window, the part that holds its content.
    public virtual Node ChildHost => this;

    /// Where this node's bindings wait for the frame: its SceneRoot's scheduler, or none outside
    /// a scene, a binding then running at once.
    public virtual EffectScheduler? EffectScheduler => Parent?.EffectScheduler;

    public virtual ActionManager? ActionManager => Parent?.ActionManager;

    public virtual MutationQueue? MutationQueue => Parent?.MutationQueue;

    /// What the GUI this node is in may create, which is its SceneRoot's set, or null when
    /// detached.
    public virtual ElementSet? ElementSet => Parent?.ElementSet;

    /// The element table of the GUI this node is in, which is its SceneRoot's, or null when
    /// detached.
    public virtual ElementTable? ElementTable => Parent?.ElementTable;

    /// What the last frame of the GUI this node is in cost, or null when detached: the phases
    /// write it as they run.
    public virtual FrameStats? FrameStats => Parent?.FrameStats;

    /// The GUI this node is in, which is its root's context, or null outside one.
    public virtual GUIContext? GUIContext => Parent?.GUIContext;

    /// The dispatcher of the GUI this node is in, which is its SceneRoot's, or null outside one.
    public virtual EventDispatcher? EventDispatcher => Parent?.EventDispatcher;

    /// The root of the GUI this node is in, or null when its topmost ancestor is not one.
    public SceneRoot? SceneRoot => RootNode as SceneRoot;

    /// Whether access keys are underlined now: while Alt is held, or always as its GUI says.
    ///
    /// WIDGETS READ THIS AS A BARE NAME, which is worth knowing if it ever looks orphaned. Label
    /// and Menu both say `AreMnemonicsShown` with no qualifier, and the only other definition is
    /// EventDispatcher's own; this is the Node-level hop between them, and it lives in the Beef's
    /// GUIClusterImpl extension rather than in Node.bf.
    public bool AreMnemonicsShown
    {
        get
        {
            SceneRoot? root = SceneRoot;
            return (root?.EventDispatcher != null) && root.EventDispatcher.AreMnemonicsShown;
        }
    }

    /// The GUI this node is in, read as a binding's dependency: the binding reruns when the node
    /// joins or leaves one, as for a control bound to a command and made by markup before it is
    /// attached.
    public SceneRoot? ObserveSceneRoot()
    {
        m_sceneRootChanged.Track();
        return SceneRoot;
    }

    /// Focuses this node, through its GUI's dispatcher; nothing happens in no GUI.
    public void RequestFocus()
    {
        EventDispatcher? dispatcher = EventDispatcher;
        if (dispatcher != null)
        {
            dispatcher.FocusNode = this;
        }
    }

    /// Gives the focus up when this node has it.
    public void ReleaseFocus()
    {
        EventDispatcher? dispatcher = EventDispatcher;
        if ((dispatcher != null) && (dispatcher.FocusNode == this))
        {
            dispatcher.FocusNode = null;
        }
    }
}
