using System;
using System.Collections.Generic;
using Xunit;

namespace Diligent.GUI.Tests;

/// A stand-in for a platform's screen reader: it listens (while Listening), and keeps a copy of
/// every update and announcement it is given.
internal sealed class AccessRecorder : IAccessibilityBridge
{
    public bool Listening { get; set; } = true;

    public List<AccessTreeUpdate> Updates { get; } = [];

    public List<string> Spoken { get; } = [];

    public bool IsListening => Listening;

    public void Update(AccessTreeUpdate update)
    {
        AccessTreeUpdate copy = new AccessTreeUpdate();
        copy.Set(update);
        Updates.Add(copy);
    }

    public void Announce(ReadOnlySpan<char> text, AnnouncePriority priority) =>
        Spoken.Add(text.ToString());

    /// The node as the bridge last heard it (null: never).
    public AccessNode? Last(ulong id)
    {
        for (int u = Updates.Count - 1; u >= 0; u--)
        {
            AccessNode? n = Updates[u].Find(id);
            if (n != null)
            {
                return n;
            }
        }

        return null;
    }
}

/// The accessibility tree: roles from the widget types, names, values, ranges and states from
/// their reflected properties and selector states; a node with no role passes what it holds up, a
/// leaf's parts are none; markup's role and aria attributes override; a bridge that listens gets
/// the whole tree, then only what changed and the focus; a platform's requests run through the
/// paths input takes, and one a node does not advertise is refused.
///
/// ALL SIX CASES OF THE BEEF'S AccessibilityTests, which needed a scene of real widgets.
/// [AccessibilityTests] holds the model's own cases, which need none, and they must not be ported
/// again from here.
public class AccessibilityTreeTests
{
    private const string Form =
        """
        <Panel>
            <Label id="title" text="Settings"/>
            <Button id="save" text="Save"/>
            <CheckBox id="music" text="Music" checked="true"/>
            <Slider id="volume" min="0" max="10" step="1" value="4"/>
            <TextField id="name" placeholder="Your name"/>
            <TextField id="secret" password="true" text="hunter2"/>
        </Panel>
        """;

    private static bool Near(double a, double b) =>
        System.Math.Abs(a - b) < 1e-5 * (1.0 + System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)));

    private static TimeSpan Frame => SceneFixtures.Seconds(1.0 / 60.0);

    /// A page from markup in a root 400 by 300, styled once (inline styles, the aria attributes
    /// among them, apply in the style pass) and stepped one frame.
    private sealed class Bed
    {
        public Bed(string markup)
        {
            Root = SceneFixtures.NewScene(400.0f, 300.0f);
            Node? page = MarkupFixtures.Load(markup);
            Assert.NotNull(page);
            Page = page;
            Root.AddChild(Page);
            StyleManager styles = new StyleManager();
            WidgetFixtures.UseSheet(styles, "");
            styles.ApplyTree(Root);
            Step();
        }

        public SceneRoot Root { get; }

        public Node Page { get; }

        public GUIContext Context => Root.Context;

        public void Step() => Context.Update(Frame);

        public Node Find(string id) => MarkupFixtures.Find(Root, id)!;

        public ulong IdOf(string id)
        {
            AccessTreeUpdate tree = Context.BuildAccessTree(Root);
            Node node = Find(id);
            foreach (AccessNode n in tree.Nodes)
            {
                if (ReferenceEquals(Context.ResolveAccessId(n.Id), node))
                {
                    return n.Id;
                }
            }

            return 0;
        }

        public AccessNode? Described(AccessTreeUpdate tree, string id)
        {
            Node node = Find(id);
            foreach (AccessNode n in tree.Nodes)
            {
                if (ReferenceEquals(Context.ResolveAccessId(n.Id), node))
                {
                    return n;
                }
            }

            return null;
        }
    }

    /// Runs a request of `action` on `target` now.
    private static bool Run(
        GUIContext gui, ulong target, AccessAction action, string text = "",
        bool hasNumber = false, double number = 0.0)
    {
        AccessActionRequest request = new AccessActionRequest
        {
            Target = target,
            Action = action,
            Text = text,
            HasNumber = hasNumber,
            Number = number,
        };

        return gui.RunAccessAction(request);
    }

    [Fact]
    public void RolesFromTheWidgetTypesAPanelPassesWhatItHoldsUpALeafsPartsAreNone()
    {
        Bed bed = new Bed(Form);
        AccessTreeUpdate tree = bed.Context.BuildAccessTree(bed.Root);
        Assert.True(tree.Full);
        AccessNode? root = tree.Find(tree.Root);
        Assert.NotNull(root);
        Assert.Equal(AccessRole.Window, root.Role);

        // The panel has no role: its widgets are the window's.
        Assert.Equal(6, root.Children.Count);
        AccessNode? save = bed.Described(tree, "save");
        Assert.NotNull(save);
        Assert.Equal(AccessRole.Button, save.Role);
        Assert.Equal("Save", save.Name);

        // Its label part reads as the button.
        Assert.Empty(save.Children);
        Assert.True(save.Takes(AccessAction.Activate));
        Assert.True(save.Has(Accessibility.AccessFocusable));
        Assert.Equal(AccessRole.Label, bed.Described(tree, "title")!.Role);
        Assert.Equal("Settings", bed.Described(tree, "title")!.Name);
        Assert.False(bed.Described(tree, "title")!.Takes(AccessAction.Activate));
        AccessNode? music = bed.Described(tree, "music");
        Assert.NotNull(music);
        Assert.Equal(AccessRole.CheckBox, music.Role);
        Assert.True(music.Has(Accessibility.AccessChecked));
        AccessNode? volume = bed.Described(tree, "volume");
        Assert.NotNull(volume);
        Assert.Equal(AccessRole.Slider, volume.Role);
        Assert.True(volume.HasNumber);
        Assert.True(Near(volume.Number, 4.0));
        Assert.True(Near(volume.Max, 10.0));
        Assert.True(Near(volume.Step, 1.0));
        Assert.True(volume.Takes(AccessAction.Increment));
        AccessNode? name = bed.Described(tree, "name");
        Assert.NotNull(name);
        Assert.Equal(AccessRole.TextInput, name.Role);

        // Its placeholder.
        Assert.Equal("Your name", name.Description);
        Assert.True(name.Has(Accessibility.AccessEditable));
        Assert.True(name.Takes(AccessAction.SetValue));

        // A password is not read out.
        Assert.Equal(0, bed.Described(tree, "secret")!.Value.Length);
    }

    [Fact]
    public void MarkupsRoleAndAriaAttributesOverrideWhatTheTypeSays()
    {
        Bed bed = new Bed(
            "<Panel>\n"
            + "    <Label id=\"caption\" text=\"Volume\"/>\n"
            + "    <Panel id=\"box\" role=\"group\" aria-label=\"Sound\">\n"
            + "        <Slider id=\"level\" aria-labelledby=\"caption\""
            + " aria-describedby=\"hint\"/>\n"
            + "        <Label id=\"hint\" text=\"From quiet to loud\"/>\n"
            + "    </Panel>\n"
            + "    <Label id=\"deco\" text=\"*\" aria-hidden=\"true\"/>\n"
            + "</Panel>");

        AccessTreeUpdate tree = bed.Context.BuildAccessTree(bed.Root);
        AccessNode? box = bed.Described(tree, "box");
        Assert.NotNull(box);
        Assert.Equal(AccessRole.Group, box.Role);
        Assert.Equal("Sound", box.Name);
        Assert.Equal(2, box.Children.Count);
        AccessNode? level = bed.Described(tree, "level");
        Assert.NotNull(level);

        // The label that names it.
        Assert.Equal("Volume", level.Name);
        Assert.Equal("From quiet to loud", level.Description);
        Assert.Single(level.LabelledBy);

        // Hidden from screen readers.
        Assert.Null(bed.Described(tree, "deco"));
    }

    [Fact]
    public void AListeningBridgeGetsTheWholeTreeThenWhatChangedAndTheFocus()
    {
        Bed bed = new Bed(Form);
        AccessRecorder bridge = new AccessRecorder();
        bed.Context.AccessibilityBridge = bridge;
        try
        {
            bed.Step();
            Assert.Single(bridge.Updates);
            Assert.True(bridge.Updates[0].Full);

            // The window and its six.
            Assert.Equal(7, bridge.Updates[0].Nodes.Count);
            bed.Step();

            // Nothing changed: nothing sent.
            Assert.Single(bridge.Updates);

            ((Button)bed.Find("save")).Text = "Save all";
            bed.Step();
            Assert.Equal(2, bridge.Updates.Count);
            Assert.False(bridge.Updates[1].Full);
            AccessNode? save = bed.Described(bridge.Updates[1], "save");
            Assert.NotNull(save);
            Assert.Equal("Save all", save.Name);

            // The button and what holds it.
            Assert.True(bridge.Updates[1].Nodes.Count <= 3);

            bed.Find("name").RequestFocus();
            bed.Step();
            Assert.Equal(3, bridge.Updates.Count);
            Assert.Equal(bed.IdOf("name"), bridge.Updates[2].Focus);

            bridge.Listening = false;
            ((Button)bed.Find("save")).Text = "Save";
            bed.Step();

            // No one listens: nothing built.
            Assert.Equal(3, bridge.Updates.Count);
            bridge.Listening = true;
            bed.Step();
            Assert.Equal(4, bridge.Updates.Count);

            // Listening again: from the whole tree.
            Assert.True(bridge.Updates[3].Full);
        }
        finally
        {
            bed.Context.AccessibilityBridge = null;
        }
    }

    [Fact]
    public void APlatformsRequestsRunAsInputDoesWhatANodeDoesNotTakeIsRefused()
    {
        Bed bed = new Bed(Form);
        int clicks = 0;
        ((Button)bed.Find("save")).SetOnClick(() => ++clicks);
        GUIContext gui = bed.Context;
        Assert.True(Run(gui, bed.IdOf("save"), AccessAction.Activate));
        Assert.Equal(1, clicks);
        Assert.False(Run(gui, bed.IdOf("title"), AccessAction.Activate));

        Slider volume = (Slider)bed.Find("volume");
        Assert.True(Run(gui, bed.IdOf("volume"), AccessAction.Increment));
        Assert.True(Near(volume.Value, 5.0));
        Assert.True(Run(gui, bed.IdOf("volume"), AccessAction.SetValue, "", true, 8.0));
        Assert.True(Near(volume.Value, 8.0));

        TextField name = (TextField)bed.Find("name");
        Assert.True(Run(gui, bed.IdOf("name"), AccessAction.SetValue, "Ana"));
        Assert.Equal("Ana", name.Text);
        Assert.True(Run(gui, bed.IdOf("name"), AccessAction.Focus));
        Assert.True(name.IsFocused);

        // Queued from elsewhere, run in the next frame.
        AccessActionRequest queued = new AccessActionRequest
        {
            Target = bed.IdOf("save"),
            Action = AccessAction.Activate,
        };

        gui.RequestAccessAction(queued);
        Assert.Equal(1, clicks);
        bed.Step();
        Assert.Equal(2, clicks);

        // No such node.
        Assert.False(Run(gui, 0xFFFFFFFF, AccessAction.Focus));
    }

    [Fact]
    public void AnExpanderReadsExpandedOrCollapsedAndTakesTheOtherAnnouncementsReachAListener()
    {
        Bed bed = new Bed("<Panel><Expander id=\"more\" title=\"More\" open=\"false\"/></Panel>");
        AccessTreeUpdate tree = bed.Context.BuildAccessTree(bed.Root);
        AccessNode? more = bed.Described(tree, "more");
        Assert.NotNull(more);
        Assert.Equal("More", more.Name);
        Assert.True(more.Has(Accessibility.AccessCollapsed));
        Assert.True(more.Takes(AccessAction.Expand));
        Assert.True(Run(bed.Context, more.Id, AccessAction.Expand));
        Assert.True(((Expander)bed.Find("more")).Open);
        tree = bed.Context.BuildAccessTree(bed.Root);
        Assert.True(bed.Described(tree, "more")!.Has(Accessibility.AccessExpanded));

        AccessRecorder bridge = new AccessRecorder();
        bed.Context.Announce("unheard");
        bed.Context.AccessibilityBridge = bridge;
        try
        {
            bed.Context.Announce("Level 2", AnnouncePriority.Assertive);
            Assert.Single(bridge.Spoken);
            Assert.Equal("Level 2", bridge.Spoken[0]);
        }
        finally
        {
            bed.Context.AccessibilityBridge = null;
        }
    }

    [Fact]
    public void ANodeMarkedAgainButReadingTheSameAnAnimationsFramesIsNotSentAgain()
    {
        Bed bed = new Bed(Form);
        AccessRecorder bridge = new AccessRecorder();
        bed.Context.AccessibilityBridge = bridge;
        try
        {
            bed.Step();
            Assert.Single(bridge.Updates);

            // Drawn differently, read the same.
            bed.Find("save").Alpha = 0.5f;
            bed.Step();
            Assert.Single(bridge.Updates);
            ((Button)bed.Find("save")).Text = "Save now";
            bed.Step();
            Assert.Equal(2, bridge.Updates.Count);
        }
        finally
        {
            bed.Context.AccessibilityBridge = null;
        }
    }
}
