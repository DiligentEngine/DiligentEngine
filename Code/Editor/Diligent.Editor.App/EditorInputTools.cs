using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Mcp;
using Diligent.GUI;
using Diligent.GUI.Testing;
using Diligent.Json;
using Diligent.Mcp;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.App;

// The user's hands over MCP: editor_find, editor_click, editor_hover, editor_scroll, editor_type,
// editor_key and editor_drop drive the editor's own GUI as a user would, so an agent checks what a
// page does (a row chosen, a group opened, a key captured, files dropped for import) and then looks
// with editor_screenshot. editor_drop hands its files to what the window does with a file dropped
// from the operating system, so the import it opens is the one a user's drop opens. The input goes to
// the editor's GUI dispatcher, never the operating system: it reaches only this editor, with its
// window hidden or the user at work beside it. A target is named as the GUI's tests name one
// (GUI.Testing's Finder: a CSS selector, "text=Jump", "text~=Jum"), or by a point in the screenshot's
// pixels; a click aims at the middle of what it names, and is refused when something else lies
// there. Each acting tool answers a frame later, so what it reports (the focus) is what the frame
// after it shows. The main window only: a floating window's GUI is not reached.

/// The live editor the input tools drive: the main window's GUI (null: none now, the tools say so).
public sealed class InputToolSeams
{
    public Func<SceneRoot?>? Root { get; set; }

    /// Drops files on the main window as the operating system would; false with `error` when they
    /// cannot be taken (no project open). Null: this editor takes no drops.
    public DropPaths? Drop { get; set; }

    /// The root, when it has a dispatcher to drive.
    public SceneRoot? Live
    {
        get
        {
            SceneRoot? root = Root?.Invoke();
            return ((root != null) && (root.EventDispatcher != null)) ? root : null;
        }
    }

    /// Drops `paths` as the operating system would; false with `error` when they cannot be taken.
    public delegate bool DropPaths(ReadOnlySpan<string> paths, StringBuilder error);
}

public static class EditorInputTools
{
    /// How many tools Register registers (editor_find, editor_click, editor_hover, editor_scroll,
    /// editor_type, editor_key, editor_drop); a tripwire like PageToolCount.
    public const int InputToolCount = 7;

    /// Nodes editor_find lists; the count says how many there were.
    private const int FindLimit = 50;

    /// Nodes a refusal names when a target finds several.
    private const int NamedLimit = 10;

    private const string TargetHelp =
        "`target` names a node as the GUI's tests do: a CSS selector (\"#input-tree\", \"button.primary\", \"treeitem\"), \"text=Jump\" (shows exactly that) or \"text~=Jum\" (shows it in part); `within` narrows it to under what that finds; `index` picks one when it finds several (in document order, from 0). Or `x` and `y`, a point in editor_screenshot's pixels.";

    private static readonly string[] Buttons = ["left", "right", "middle"];

    /// An acting tool's act: true with `answer` filled, or false with `error`.
    private delegate bool Act(SceneRoot root, JsonValue arguments, JsonValue answer,
        StringBuilder error);

    public static void Register(McpServer server, InputToolSeams seams)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(seams);
        SchemaBuilder findSchema = new SchemaBuilder();
        _ = findSchema.Str("target", "a selector, text=..., or text~=...", true);
        _ = findSchema.Str("within", "only under what this finds");
        server.RegisterTool("editor_find",
            string.Create(CultureInfo.InvariantCulture,
                $"The nodes of the editor's GUI a target names, shown ones only: {{node, text, x, y, width, height}} each in document order (x, y, width and height in editor_screenshot's pixels), at most {FindLimit}; `count` says how many there were. What to aim editor_click at. {TargetHelp}"),
            findSchema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Find(seams, arguments, outResult, out outError)));

        SchemaBuilder clickSchema = new SchemaBuilder();
        AimFields(clickSchema);
        _ = clickSchema.Enum("button", Buttons, "left (default), right or middle");
        _ = clickSchema.Integer("clicks", "1 (default), 2 for a double click");
        _ = clickSchema.Str("modifiers",
            "held while clicking: ctrl, shift, alt, super, joined by -");
        server.RegisterTool("editor_click",
            string.Create(CultureInfo.InvariantCulture,
                $"Clicks in the editor's GUI as a user would (the pointer moved there, pressed and released), through the editor's own input: nothing outside this editor is touched. {TargetHelp} Refused when the target finds no node or several, or something else lies over its middle. `button` left (default), right (a context menu) or middle; `clicks` 2 for a double click; `modifiers` held (\"ctrl\", \"shift\", \"ctrl-shift\"). Answers a frame later with {{clicked, at, focus}}; then editor_screenshot to see it."),
            clickSchema.Build(), ToolAnnotations.Creates, Acting(seams, Click));

        SchemaBuilder hoverSchema = new SchemaBuilder();
        AimFields(hoverSchema);
        server.RegisterTool("editor_hover",
            string.Create(CultureInfo.InvariantCulture,
                $"Moves the editor's pointer over a target or a point, pressing nothing: a hover's look, or a tooltip after its delay (screenshot a moment later). {TargetHelp} Answers a frame later with {{over, at, focus}}."),
            hoverSchema.Build(), ToolAnnotations.Adjusts, Acting(seams, Hover));

        SchemaBuilder scrollSchema = new SchemaBuilder();
        AimFields(scrollSchema);
        _ = scrollSchema.Number("dy", "notches: negative down, positive up", true);
        _ = scrollSchema.Number("dx", "notches sideways");
        server.RegisterTool("editor_scroll",
            string.Create(CultureInfo.InvariantCulture,
                $"Turns the wheel over a target or a point in the editor's GUI. `dy` in notches as the platform reports them: negative scrolls down (the wheel toward the user), positive up; `dx` sideways. {TargetHelp} Answers a frame later with {{over, at, focus}}."),
            scrollSchema.Build(), ToolAnnotations.Adjusts, Acting(seams, Scroll));

        SchemaBuilder typeSchema = new SchemaBuilder();
        _ = typeSchema.Str("text", "the text to type", true);
        server.RegisterTool("editor_type",
            "Types text into what has the focus in the editor's GUI (editor_click a field first), as the keyboard's text would arrive. A key that does something (Enter, Escape, Tab, a shortcut) is editor_key's. Refused when nothing has the focus. Answers a frame later with {focus}.",
            typeSchema.Build(), ToolAnnotations.Creates, Acting(seams, TypeText));

        SchemaBuilder keySchema = new SchemaBuilder();
        _ = keySchema.Str("chord", "the key or chord, as a keymap binding writes it", true);
        server.RegisterTool("editor_key",
            "Presses and releases a key or a chord in the editor's GUI, as the keyboard would: to what has the focus first, then the editor's shortcuts (\"return\", \"escape\", \"tab\", \"down\", \"ctrl-s\", \"ctrl-shift-z\", \"f2\"; the keymap's names). Answers a frame later with {handled, focus}.",
            keySchema.Build(), ToolAnnotations.Creates, Acting(seams, PressKey));

        SchemaBuilder dropSchema = new SchemaBuilder();
        _ = dropSchema.Arr("paths", "string", "absolute paths of the files to drop", true);
        server.RegisterTool("editor_drop",
            "Drops files on the editor's window as the operating system would when a user drags them in from a file manager: they are imported into the group the Assets panel shows, at once when nothing needs deciding, else through the import window (editor_screenshot to see it, editor_click to work it). `paths` are absolute paths of files that exist. Refused when one is missing or no project is open. Answers a frame later with {dropped, focus}.",
            dropSchema.Build(), ToolAnnotations.Creates,
            Acting(seams, (root, arguments, answer, error) =>
                DropFiles(seams, arguments, answer, error)));
    }

    private static JsonValue NodeJson(Node node)
    {
        Rect box = node.ScreenBounds;
        JsonValue json = JsonValue.MakeObject();
        json.Set("node", JsonValue.MakeString(GUI.Inspector.Queries.Label(node)));
        string text = Aiming.TextOf(node);
        if (text.Length > 0)
        {
            json.Set("text", JsonValue.MakeString(text));
        }

        json.Set("x", JsonValue.MakeNumber(box.X));
        json.Set("y", JsonValue.MakeNumber(box.Y));
        json.Set("width", JsonValue.MakeNumber(box.Width));
        json.Set("height", JsonValue.MakeNumber(box.Height));
        return json;
    }

    private static JsonValue PointJson(Float2 at)
    {
        JsonValue json = JsonValue.MakeObject();
        json.Set("x", JsonValue.MakeNumber(at.X));
        json.Set("y", JsonValue.MakeNumber(at.Y));
        return json;
    }

    // What `arguments` names: a finder from `target` and `within`, all it finds.
    private static bool FindAll(SceneRoot root, JsonValue arguments, List<Node> outFound,
        StringBuilder outError)
    {
        string target = McpTools.ArgString(arguments, "target");
        if (target.Length == 0)
        {
            _ = outError.Append("name a `target` (a selector, text=..., text~=...)");
            return false;
        }

        Finder finder = Finder.Parse(target);
        string within = McpTools.ArgString(arguments, "within");
        if (within.Length > 0)
        {
            finder = finder.Within(Finder.Parse(within));
        }

        finder.All(root, outFound);
        return true;
    }

    // Where `arguments` aims: the middle of the one node it names (refused when something else lies
    // there), or its point. `outNode` is what the pointer reaches there.
    private static bool Aim(SceneRoot root, JsonValue arguments, out Float2 outAt,
        out Node? outNode, StringBuilder outError)
    {
        outAt = new Float2(0.0f, 0.0f);
        outNode = null;
        if (!arguments.Has("target"))
        {
            if (!arguments.Has("x") || !arguments.Has("y"))
            {
                _ = outError.Append("name a `target`, or give `x` and `y`");
                return false;
            }

            outAt = new Float2((float)McpTools.ArgNumber(arguments, "x"),
                (float)McpTools.ArgNumber(arguments, "y"));
            EventDispatcher? dispatcher = root.EventDispatcher;

            // A popup's first, as input.
            outNode = (dispatcher != null) ? dispatcher.NodeAt(outAt) : root.OverFind(outAt);
            return true;
        }

        List<Node> found = [];
        if (!FindAll(root, arguments, found, outError))
        {
            return false;
        }

        int index = (int)McpTools.ArgNumber(arguments, "index", -1);
        if ((found.Count == 0) || ((index < 0) && (found.Count > 1))
            || (index >= found.Count))
        {
            _ = outError.Append(CultureInfo.InvariantCulture,
                $"{found.Count} shown node(s) match");
            if (found.Count > 1)
            {
                _ = outError.Append("; pass `index` or narrow it with `within`");
            }

            for (int i = 0; (i < found.Count) && (i < NamedLimit); i++)
            {
                _ = outError.Append(CultureInfo.InvariantCulture,
                    $"\n  [{i}] {GUI.Inspector.Queries.Label(found[i])} \"{Aiming.TextOf(found[i])}\"");
            }

            if (found.Count == 0)
            {
                _ = outError.Append(" (editor_find lists what a target finds)");
            }

            return false;
        }

        outNode = found[(index < 0) ? 0 : index];
        if (!Aiming.AimAt(root, outNode, out outAt, out Node? over))
        {
            _ = outError.Append(CultureInfo.InvariantCulture,
                $"{GUI.Inspector.Queries.Label(outNode)} is covered at its middle by {((over != null) ? GUI.Inspector.Queries.Label(over) : "nothing")} (a popup or a dialog over it?)");
            return false;
        }

        return true;
    }

    // "ctrl-shift" as the dispatcher's modifier bits; false for a word it does not know.
    private static bool ParseModifiers(string text, out uint outModifiers)
    {
        outModifiers = 0;
        foreach (string part in text.Split('-', '+'))
        {
            if (part.Length == 0)
            {
                continue;
            }

            if (part.Equals("ctrl", StringComparison.OrdinalIgnoreCase)
                || part.Equals("control", StringComparison.OrdinalIgnoreCase))
            {
                outModifiers |= Events.KeyModCtrl;
            }
            else if (part.Equals("shift", StringComparison.OrdinalIgnoreCase))
            {
                outModifiers |= Events.KeyModShift;
            }
            else if (part.Equals("alt", StringComparison.OrdinalIgnoreCase))
            {
                outModifiers |= Events.KeyModAlt;
            }
            else if (part.Equals("super", StringComparison.OrdinalIgnoreCase)
                || part.Equals("meta", StringComparison.OrdinalIgnoreCase)
                || part.Equals("cmd", StringComparison.OrdinalIgnoreCase))
            {
                outModifiers |= Events.KeyModSuper;
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    // The focus, as the frame after an act shows it.
    private static void AddAfter(SceneRoot root, JsonValue answer)
    {
        Node? focus = root.EventDispatcher?.FocusNode;
        answer.Set("focus", (focus != null) ? NodeJson(focus) : JsonValue.MakeNull());
    }

    // An acting tool's handler: `act` on its first entry (an answer, or an error), the answer a
    // frame later.
    private static Tool.CallHandler Acting(InputToolSeams seams, Act act)
    {
        return (ToolCall call, JsonValue arguments, JsonValue outResult,
            out string outError) =>
        {
            outError = string.Empty;
            SceneRoot? root = seams.Live;
            if (root == null)
            {
                outError = "the editor has no window GUI now";
                return ToolOutcome.Failed;
            }

            if (call.IsReentry)
            {
                if (call.State is JsonValue waiting)
                {
                    for (int i = 0; i < waiting.Count; i++)
                    {
                        string key = new string(waiting.KeyAt(i));
                        JsonValue? value = waiting.Get(key);
                        if (value != null)
                        {
                            outResult.Set(key, value.Clone());
                        }
                    }
                }

                AddAfter(root, outResult);
                return ToolOutcome.Answered;
            }

            JsonValue answer = JsonValue.MakeObject();
            StringBuilder error = new StringBuilder();
            if (!act(root, arguments, answer, error))
            {
                outError = error.ToString();
                return ToolOutcome.Failed;
            }

            call.State = answer;
            return ToolOutcome.NotFinished;
        };
    }

    private static bool Find(InputToolSeams seams, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        SceneRoot? root = seams.Live;
        if (root == null)
        {
            outError = "the editor has no window GUI now";
            return false;
        }

        List<Node> found = [];
        StringBuilder error = new StringBuilder();
        if (!FindAll(root, arguments, found, error))
        {
            outError = error.ToString();
            return false;
        }

        JsonValue list = JsonValue.MakeArray();
        for (int i = 0; (i < found.Count) && (i < FindLimit); i++)
        {
            list.Add(NodeJson(found[i]));
        }

        outResult.Set("count", JsonValue.MakeNumber(found.Count));
        outResult.Set("nodes", list);
        return true;
    }

    private static bool Click(SceneRoot root, JsonValue arguments, JsonValue answer,
        StringBuilder error)
    {
        if (!Aim(root, arguments, out Float2 at, out Node? node, error))
        {
            return false;
        }

        if (!ParseModifiers(McpTools.ArgString(arguments, "modifiers"), out uint modifiers))
        {
            _ = error.Append("`modifiers` takes ctrl, shift, alt and super, joined by -");
            return false;
        }

        string name = McpTools.ArgString(arguments, "button");
        MouseButton button = (name == "right")
            ? MouseButton.Right
            : ((name == "middle") ? MouseButton.Middle : MouseButton.Left);
        int clicks = System.Math.Clamp((int)McpTools.ArgNumber(arguments, "clicks", 1), 1, 3);
        EventDispatcher d = root.EventDispatcher!;
        _ = d.InjectMouseMove(at, modifiers);
        for (int i = 0; i < clicks; i++)
        {
            _ = d.InjectMouseDown(at, button, modifiers);
            _ = d.InjectMouseUp(at, button, modifiers);
        }

        answer.Set("clicked", (node != null) ? NodeJson(node) : JsonValue.MakeNull());
        answer.Set("at", PointJson(at));
        return true;
    }

    private static bool Hover(SceneRoot root, JsonValue arguments, JsonValue answer,
        StringBuilder error)
    {
        if (!Aim(root, arguments, out Float2 at, out Node? node, error))
        {
            return false;
        }

        _ = root.EventDispatcher!.InjectMouseMove(at);
        answer.Set("over", (node != null) ? NodeJson(node) : JsonValue.MakeNull());
        answer.Set("at", PointJson(at));
        return true;
    }

    private static bool Scroll(SceneRoot root, JsonValue arguments, JsonValue answer,
        StringBuilder error)
    {
        if (!Aim(root, arguments, out Float2 at, out Node? node, error))
        {
            return false;
        }

        Float2 delta = new Float2((float)McpTools.ArgNumber(arguments, "dx"),
            (float)McpTools.ArgNumber(arguments, "dy"));
        EventDispatcher d = root.EventDispatcher!;
        _ = d.InjectMouseMove(at);
        _ = d.InjectMouseWheel(at, delta);
        answer.Set("over", (node != null) ? NodeJson(node) : JsonValue.MakeNull());
        answer.Set("at", PointJson(at));
        return true;
    }

    private static bool TypeText(SceneRoot root, JsonValue arguments, JsonValue answer,
        StringBuilder error)
    {
        EventDispatcher d = root.EventDispatcher!;
        if (d.FocusNode == null)
        {
            _ = error.Append("nothing has the focus: editor_click the field first");
            return false;
        }

        _ = d.InjectText(McpTools.ArgString(arguments, "text"));
        return true;
    }

    private static bool PressKey(SceneRoot root, JsonValue arguments, JsonValue answer,
        StringBuilder error)
    {
        string chord = McpTools.ArgString(arguments, "chord");
        Keystroke? stroke = Keys.ParseKeystroke(chord);
        if ((stroke == null) || stroke.Value.Pad)
        {
            _ = error.Append(CultureInfo.InvariantCulture,
                $"no such key or chord: \"{chord}\" (the keymap's names: ctrl-s, return, f2)");
            return false;
        }

        EventDispatcher d = root.EventDispatcher!;
        bool taken = d.InjectKeyDown(stroke.Value.Code, stroke.Value.Modifiers);
        _ = d.InjectKeyUp(stroke.Value.Code, stroke.Value.Modifiers);
        answer.Set("handled", JsonValue.MakeBool(taken));
        return true;
    }

    private static bool DropFiles(InputToolSeams seams, JsonValue arguments, JsonValue answer,
        StringBuilder error)
    {
        JsonValue? list = arguments.Get("paths");
        if ((list == null) || !list.IsArray || (list.Count == 0))
        {
            _ = error.Append("give `paths`: one or more absolute file paths");
            return false;
        }

        List<string> paths = [];
        for (int i = 0; i < list.Count; i++)
        {
            string path = list.At(i)?.AsString() ?? string.Empty;
            if (!CorePath.IsAbsolute(path) || !FileSystem.FileExists(path))
            {
                _ = error.Append(CultureInfo.InvariantCulture,
                    $"no file at \"{path}\" (an absolute path to a file that exists)");
                return false;
            }

            paths.Add(path);
        }

        if ((seams.Drop == null)
            || !seams.Drop(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(paths),
                error))
        {
            if (error.Length == 0)
            {
                _ = error.Append("this editor takes no dropped files");
            }

            return false;
        }

        JsonValue dropped = JsonValue.MakeArray();
        foreach (string path in paths)
        {
            dropped.Add(JsonValue.MakeString(path));
        }

        answer.Set("dropped", dropped);
        return true;
    }

    // The fields every aimed tool takes.
    private static void AimFields(SchemaBuilder schema)
    {
        _ = schema.Str("target", "a selector, text=..., or text~=...");
        _ = schema.Str("within", "only under what this finds");
        _ = schema.Integer("index", "which of several matches, from 0");
        _ = schema.Number("x", "a point in the screenshot's pixels, in place of a target");
        _ = schema.Number("y", "a point in the screenshot's pixels, in place of a target");
    }
}
