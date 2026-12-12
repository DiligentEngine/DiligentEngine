using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.GUI;
using Diligent.Json;
using Diligent.Mcp;
using Xunit;
using static Diligent.Editor.App.Tests.McpCalls;

namespace Diligent.Editor.App.Tests;

/// The MCP action bridge over a real registry: action_list with every declaration's state over
/// the active page, action_state for one, action_execute through the funnel (a toggle flips, its
/// state comes back), the refusals (an unknown id, disabled over the active page), and the
/// unattended scope: an action that opens a modal window runs with the GUI dispatcher refusing
/// it, answered as cancelled and reported, the interceptor that was there put back after, and a
/// window opened outside the scope opening as it always does.
public class ActionToolsTests
{
    [Fact]
    public void ListStateAndExecuteThroughTheFunnelUnattended()
    {
        SceneRoot root = GuiFixtures.NewScene(800.0f, 600.0f);
        EventDispatcher dispatcher = root.EventDispatcher;

        EditorContext context = new EditorContext();
        EditorActionRegistry actions = context.Actions;
        int exits = 0;
        Assert.True(actions.Register(
            new EditorActionDeclaration("file.exit", "Exit", "Exit the editor", "File/Exit")
            {
                Execute = _ => exits++,
            }));

        Assert.True(actions.Register(
            new EditorActionDeclaration("page.flip", "Flip")
            {
                Kind = EditorActionKind.Toggle,
                Shortcut = EditorShortcut.Of("ctrl-f"),
                Enabled = page => page != null,
                DisabledReason = (page, outReason) => outReason.Append("Open a page to flip."),

                // Asked while disabled too.
                Checked = page => (page is TogglePage on) && on.On,
                Execute = page =>
                {
                    TogglePage toggling = (TogglePage)page!;
                    toggling.On = !toggling.On;
                },
            }));

        AskingFlow flow = new AskingFlow();
        flow.Register(actions, root);

        McpServer server = new McpServer();
        EditorActionTools.Register(server, new ActionToolSeams
        {
            Context = context,
            Dialogs = dispatcher,
        });

        Assert.Equal(EditorActionTools.ActionToolCount, server.ToolCount);

        // The list, with no page active: the page-bound toggle is disabled.
        Answer listed = Call(server, "action_list", "{}");
        Assert.True(listed.Ok);
        Assert.Equal(3.0, listed.Payload!.Get("count")!.AsNumber());

        JsonValue? flip = FindById(listed.Payload.Get("actions"), "page.flip");
        Assert.NotNull(flip);
        Assert.Equal("toggle", flip.Get("kind")!.AsString());
        Assert.Equal("Ctrl+F", flip.Get("shortcut")!.AsString());
        Assert.False(flip.Get("enabled")!.AsBool());

        // Said where it has one.
        Assert.Equal("Open a page to flip.", flip.Get("disabledReason")!.AsString());
        Assert.False(flip.Get("checked")!.AsBool());

        JsonValue? exit = FindById(listed.Payload.Get("actions"), "file.exit");
        Assert.NotNull(exit);
        Assert.Equal("File/Exit", exit.Get("menuPath")!.AsString());
        Assert.True(exit.Get("enabled")!.AsBool());

        // Execute: the editor-wide action runs; the disabled one is refused with the reason.
        Answer ran = Call(server, "action_execute", "{\"id\":\"file.exit\"}");
        Assert.True(ran.Ok);
        Assert.True(ran.Payload!.Get("executed")!.AsBool());
        Assert.Equal(0, ran.Payload.Get("suppressedDialogs")!.Count);
        Assert.False(ran.Payload.Has("note"));
        Assert.Equal(1, exits);

        Answer refused = Call(server, "action_execute", "{\"id\":\"page.flip\"}");
        Assert.False(refused.Ok);
        Assert.Equal(
            "action 'page.flip' is not enabled over the active page (no page is active): "
                + "Open a page to flip.",
            refused.Error);

        // An unknown id is the tool's error, from either tool.
        Answer unknown = Call(server, "action_execute", "{\"id\":\"nobody.home\"}");
        Assert.False(unknown.Ok);
        Assert.StartsWith("no action 'nobody.home'", unknown.Error, System.StringComparison.Ordinal);

        Answer stateUnknown = Call(server, "action_state", "{\"id\":\"nobody.home\"}");
        Assert.False(stateUnknown.Ok);
        Assert.StartsWith("no action 'nobody.home'", stateUnknown.Error,
            System.StringComparison.Ordinal);

        // A page active: the toggle flips and reports its state after, and action_state says the
        // same.
        TogglePage page = (TogglePage)context.AdoptPage(new TogglePage())!;

        Answer state = Call(server, "action_state", "{\"id\":\"page.flip\"}");
        Assert.True(state.Ok);
        Assert.Equal("page.flip", state.Payload!.Get("id")!.AsString());
        Assert.True(state.Payload.Get("enabled")!.AsBool());
        Assert.False(state.Payload.Get("checked")!.AsBool());

        Answer flipped = Call(server, "action_execute", "{\"id\":\"page.flip\"}");
        Assert.True(flipped.Ok);
        Assert.True(page.On);
        Assert.True(flipped.Payload!.Get("checked")!.AsBool());
        Assert.True(flipped.Payload.Get("enabled")!.AsBool());

        Answer after = Call(server, "action_state", "{\"id\":\"page.flip\"}");
        Assert.True(after.Ok);
        Assert.True(after.Payload!.Get("enabled")!.AsBool());
        Assert.True(after.Payload.Get("checked")!.AsBool());

        // Unattended: the dialog the action opens is refused and named; the flow heard a cancel,
        // so nothing happened; it was never shown, and the scope put the (empty) interceptor slot
        // back.
        Answer closed = Call(server, "action_execute", "{\"id\":\"project.close\"}");
        Assert.True(closed.Ok);
        Assert.Equal(1, closed.Payload!.Get("suppressedDialogs")!.Count);
        Assert.Equal("Unsaved changes",
            closed.Payload.Get("suppressedDialogs")!.At(0)!.AsString());
        Assert.True(closed.Payload.Has("note"));
        Assert.Equal(1, flow.Answers);
        Assert.False(flow.Accepted);
        Assert.False(flow.Last!.IsOpen);

        // Never shown.
        Assert.Equal(0, dispatcher.PopupCount);

        // The scope restored it.
        Assert.Null(dispatcher.TakeModalInterceptor());
    }

    /// The scope puts back the interceptor that was there (it stands aside while the call runs:
    /// the call's refusal is the scope's own), and outside the scope a modal window opens as it
    /// always does.
    [Fact]
    public void TheScopePutsBackTheInterceptorThereAndOutsideItAWindowOpens()
    {
        SceneRoot root = GuiFixtures.NewScene(800.0f, 600.0f);
        EventDispatcher dispatcher = root.EventDispatcher;

        EditorContext context = new EditorContext();
        EditorActionRegistry actions = context.Actions;
        AskingFlow flow = new AskingFlow();
        flow.Register(actions, root);

        McpServer server = new McpServer();
        EditorActionTools.Register(server, new ActionToolSeams
        {
            Context = context,
            Dialogs = dispatcher,
        });

        // Outside any scope: the question opens, modal, over the root.
        Assert.True(actions.Execute("project.close").IsOk);
        Assert.True(flow.Last!.IsOpen);
        Assert.True(flow.Last.IsModal);
        Assert.Equal(1, dispatcher.PopupCount);

        // Waiting for the user.
        Assert.Equal(0, flow.Answers);
        flow.Last.Close();
        Assert.Equal(0, dispatcher.PopupCount);

        // Another interceptor there, one that lets every window open.
        int priorAsked = 0;
        ModalInterceptor prior = _ =>
        {
            priorAsked++;
            return true;
        };

        dispatcher.SetModalInterceptor(prior);

        Answer closed = Call(server, "action_execute", "{\"id\":\"project.close\"}");
        Assert.True(closed.Ok);
        Assert.Equal(1, closed.Payload!.Get("suppressedDialogs")!.Count);
        Assert.Equal("Unsaved changes",
            closed.Payload.Get("suppressedDialogs")!.At(0)!.AsString());

        // The scope's own refused it.
        Assert.Equal(0, priorAsked);
        Assert.False(flow.Last.IsOpen);
        Assert.Equal(0, dispatcher.PopupCount);
        Assert.Equal(1, flow.Answers);
        Assert.False(flow.Accepted);

        // After the call the one that was there answers again: asked, it lets the window open.
        Assert.True(actions.Execute("project.close").IsOk);
        Assert.Equal(1, priorAsked);
        Assert.True(flow.Last.IsOpen);
        Assert.Equal(1, dispatcher.PopupCount);
        flow.Last.Close();

        // The same one, put back.
        Assert.Same(prior, dispatcher.TakeModalInterceptor());
    }

    /// An unattended scope over no dispatcher records nothing. The Beef's case was about its
    /// destructor returning early and leaking the list; there is no list to leak here, and the
    /// case stays because the scope must still be usable without a dispatcher.
    [Fact]
    public void AnUnattendedScopeWithoutAContextRecordsNothing()
    {
        using UnattendedDialogs unattended = new UnattendedDialogs(null);
        Assert.Empty(unattended.Suppressed);
    }

    private sealed class TogglePage : EditorPage
    {
        public bool On;

        public override string Title => "toggling";

        public override Result Save() => Result.Ok;
    }

    /// The flow that asks before it acts ("Unsaved changes", OK or Cancel): dismissed, it acts
    /// not. Registered as project.close.
    private sealed class AskingFlow
    {
        internal bool Accepted { get; private set; }

        internal int Answers { get; private set; }

        /// The last box the flow opened; the Beef held a reference of its own, a refused box
        /// being held by nothing else.
        internal MessageBox? Last { get; private set; }

        internal void Register(EditorActionRegistry actions, SceneRoot over)
        {
            Assert.True(actions.Register(
                new EditorActionDeclaration("project.close", "Close Project")
                {
                    Execute = _ => Ask(over),
                }));
        }

        private void Ask(SceneRoot over)
        {
            MessageBox question = new MessageBox();
            Last = question;
            question.Configure("Unsaved changes", "Close anyway?", MessageBox.Buttons.OkCancel);
            question.SetOnResult(result =>
            {
                Answers++;
                Accepted = result == MessageBox.Result.Ok;
            });

            question.OpenModal(over);
        }
    }
}
