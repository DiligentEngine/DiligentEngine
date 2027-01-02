// The namespace is CodeTests, not Code.Tests: the module's own static class is Coding, but the
// namespace Diligent.GUI.Code would shadow the CodeEditor's own names the same way Docking's did.

namespace Diligent.GUI.CodeTests;

using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Fonts;
using Diligent.VFS;
using Xunit;
using static Diligent.Xml.Serialization.XmlFormat;
using MemoryStream = Diligent.Core.IO.MemoryStream;

/// A font of 6px advance per code unit, 12px line height (ascent 10, descent 2), no file and no
/// shaper: its pieces lay out unshaped.
internal sealed class SixFont : IFont
{
    public string FamilyName => "six";

    public Span<byte> SourceData => default;

    public FontMetrics Metrics => new FontMetrics(10.0f, -2.0f, 0.0f, 10.0f, 1.0f);

    public float PixelHeight => 10.0f;

    public GlyphInfo GetGlyphInfo(int codepoint) => new GlyphInfo
    {
        Codepoint = codepoint,
        AdvanceWidth = 6.0f,
    };

    public float GetKerning(int firstCodepoint, int secondCodepoint) => 0.0f;

    public bool HasGlyph(int codepoint) => true;

    public float MeasureString(ReadOnlySpan<char> text) => text.Length * 6.0f;

    public float MeasureString(ReadOnlySpan<char> text, List<GlyphPosition> outPositions) =>
        text.Length * 6.0f;
}

/// A clipboard in memory.
internal sealed class MemoryClipboard : IClipboard
{
    public string Text { get; set; } = string.Empty;

    public bool HasText => Text.Length != 0;

    public void GetText(StringBuilder outText) => outText.Append(Text);

    public void SetText(ReadOnlySpan<char> text) => Text = new string(text);
}

/// What the code editor's tests share.
internal static class CodeFixtures
{
    public static CodePosition At(uint line, uint column) => new CodePosition(line, column);

    /// doctest's Approx: within a relative epsilon (scaled by 1 plus the larger magnitude).
    public static bool Near(float a, float b, float epsilon = 1.2e-5f) =>
        System.Math.Abs(a - b)
            < epsilon * (1.0f + System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)));

    /// One of the shared definitions (Editor/Code: the engine's under the data root, a script
    /// language's in its plugin's package beside it), read as the editor and the sandbox read it,
    /// into `into`.
    public static bool LoadSandboxLanguage(string id, CodeLanguage into)
    {
        string root = DataRoot.FindDataRoot();
        string relative = $"Editor/Code/{id}.xml";
        List<string> folders = [root];
        string plugins = System.IO.Path.Join(System.IO.Path.GetDirectoryName(root), "Code",
            "Plugins");
        _ = Diligent.Core.IO.FileSystem.ListDirectory(plugins, (name, isDirectory) =>
        {
            if (isDirectory)
            {
                folders.Add(System.IO.Path.Join(plugins, name.ToString(), "Data"));
            }
        });

        string path = string.Empty;
        foreach (string folder in folders)
        {
            string candidate = System.IO.Path.Join(folder, relative);
            if (System.IO.File.Exists(candidate))
            {
                path = candidate;
                break;
            }
        }

        if (path.Length == 0)
        {
            return false;
        }

        byte[] bytes = System.IO.File.ReadAllBytes(path);
        MemoryStream buffer = new MemoryStream();
        _ = buffer.Write(bytes);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        SerializerContext context = XmlSerializerFactory()(buffer, SerializeMode.Read);
        ((ISerializable)into).Serialize(context.Serializer);
        return context.Serializer.Status.IsOk && (into.Contexts.Count != 0);
    }

    /// A press and its release at `at` (the root's space).
    public static void Click(EventDispatcher d, Float2 at, uint modifiers = 0)
    {
        _ = d.InjectMouseDown(at, MouseButton.Left, modifiers);
        _ = d.InjectMouseUp(at, MouseButton.Left, modifiers);
    }
}

/// An editor `height` tall and 400 across at the top-left of a root 800 by 600, in a GUI whose
/// keymap has the code editor's keys, focused, in the mock font (6px a code unit, 12px a line); in
/// the sandbox's `language` when one is named.
internal class CodeBed : IDisposable
{
    private readonly bool m_ownsClipboard;

    public CodeBed(string language, string text, float height = 240.0f, bool clipboard = false)
    {
        Root = new SceneRoot(new GUIContext());
        if (language.Length != 0)
        {
            Assert.True(
                CodeFixtures.LoadSandboxLanguage(language, Language),
                "the sandbox's definition reads");
        }

        // The host's, once for its GUI.
        Coding.BindCodeEditorKeys(Root.Context.Keymap);
        Root.Size = new Float2(800.0f, 600.0f);
        Root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        Editor.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(400.0f);
            s.Height = LayoutLength.Px(height);
        });

        Editor.Font = Font;
        Root.AddChild(Editor);
        if (clipboard)
        {
            D.Clipboard = Clipboard;
            m_ownsClipboard = true;
        }

        if (language.Length != 0)
        {
            Editor.SetLanguage(Language);
        }

        Editor.SetText(text);
        Frame();
        Editor.RequestFocus();
    }

    public CachedFont Font { get; } = new CachedFont(new SixFont(), null!);

    public CodeLanguage Language { get; } = new CodeLanguage();

    public MemoryClipboard Clipboard { get; } = new MemoryClipboard();

    public SceneRoot Root { get; }

    public CodeEditor Editor { get; } = new CodeEditor();

    public EventDispatcher D => Root.EventDispatcher!;

    public CodePosition Caret => Editor.Primary.Head;

    public void Frame(float seconds = 0.016f)
    {
        Root.Context.Update(
            TimeSpan.FromTicks((long)(seconds * (double)TimeSpan.TicksPerSecond)));
        _ = Root.UpdateLayout();
    }

    public void Pause() => Frame(1.0f);

    /// Its text.
    public string Text() => Editor.GetText();

    /// Asserts its text is `expected`, saying what it is when it is not.
    public void CheckText(string expected)
    {
        string text = Text();
        Assert.True(
            string.Equals(text, expected, StringComparison.Ordinal),
            $"the text: \"{text}\"");
    }

    /// Types `text` a grapheme at a time.
    public void Type(string text)
    {
        int at = 0;
        while (at < text.Length)
        {
            int next = TextSegmentation.NextGrapheme(text, at);
            Editor.Type(text[at..next]);
            at = next;
        }
    }

    public void Key(KeyCode key, uint modifiers = 0) =>
        _ = D.InjectKeyDown((uint)key, modifiers);

    public bool Run(TextEditCommand command) => Editor.Run(command);

    /// A point over a position: its caret's middle (the editor at the root's origin).
    public Float2 Over(CodePosition at)
    {
        Rect caret = Editor.CaretRect(at);
        return new Float2(caret.X + 1.0f, caret.Y + (caret.Height * 0.5f));
    }

    /// A press and its release at `at`, the pointer moved there first.
    public void Click(Float2 at, uint modifiers = 0)
    {
        _ = D.InjectMouseMove(at, modifiers);
        _ = D.InjectMouseDown(at, MouseButton.Left, modifiers);
        _ = D.InjectMouseUp(at, MouseButton.Left, modifiers);
    }

    public virtual void Dispose()
    {
        if (m_ownsClipboard)
        {
            D.Clipboard = null;
        }

        Root.Dispose();
    }
}

/// A script's few names; what it was last asked.
internal sealed class Service : ICodeLanguageService
{
    public CodeCompletionRequest Last { get; set; }

    public int Asked { get; set; }

    public int Hovered { get; set; }

    public string CompletionTriggers => ".";

    public void Complete(CodeDocument document, CodeCompletionRequest request,
        List<CodeCompletionItem> outItems)
    {
        Last = request;
        Asked++;
        void Add(string label, CodeCompletionKind kind, string detail) =>
            outItems.Add(new CodeCompletionItem
            {
                Label = label,
                Kind = kind,
                Detail = detail,
            });

        Add("position", CodeCompletionKind.Property, "Float3");
        Add("print", CodeCompletionKind.Function, "void print(const string &in)");
        Add("pow", CodeCompletionKind.Function, "float pow(float, float)");
        Add("Player", CodeCompletionKind.Type, "class");
    }

    public string? Hover(CodeDocument document, CodePosition at)
    {
        Hovered++;
        string line = document.LineText(at.Line);
        if ((at.Column > 8) || (line.Length < 8)
            || !line.AsSpan(0, 8).Equals("position", StringComparison.Ordinal))
        {
            return null;
        }

        return "Float3 position";
    }
}

/// A bed in the sandbox's AngelScript with the test's service.
internal sealed class CompletionBed : CodeBed
{
    public CompletionBed(string text = "")
        : base("angelscript", text) => Editor.LanguageService = Service;

    public Service Service { get; } = new Service();

    public CodeCompletionList List => Editor.CompletionList;

    public string Selected => Editor.CompletionList.SelectedItem?.Label ?? string.Empty;

    public string Shown(int i) => List.ShownItem(i).Label;

    public override void Dispose()
    {
        // The service goes first.
        Editor.LanguageService = null;
        base.Dispose();
    }
}
