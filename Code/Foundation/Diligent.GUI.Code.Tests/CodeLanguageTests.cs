using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core.Serialization;
using Diligent.GUI;
using Xunit;
using static Diligent.GUI.CodeTests.CodeFixtures;
using static Diligent.GUI.CodeTests.LanguageFixtures;
using static Diligent.Xml.Serialization.XmlFormat;
using MemoryStream = Diligent.Core.IO.MemoryStream;

namespace Diligent.GUI.CodeTests;

/// A language's definition and its tokenizer: rules in contexts give runs their tokens, words name
/// identifiers, a state carries a block comment and a long bracket from line to line; a definition
/// read back from the engine's XML tokenizes alike; the editor keeps each line's tokens, tokenizing
/// again only what changed or what a change reaches.
public class CodeLanguageTests
{
    [Fact]
    public void RulesGiveRunsTheirTokensWordsNameIdentifiersNumbersStringsAndEscapes()
    {
        CodeLanguage lang = CLike();
        CodeLexState state = default;
        CheckRuns(
            lang,
            "int x = 0x1F + 2.5f;",
            ref state,
            "type:int text:x operator:= number:0x1F operator:+ number:2.5f punctuation:;");
        Assert.Equal(0, state.Depth);
        CheckRuns(
            lang,
            "return \"a\\\"b\"; // done",
            ref state,
            "keyword:return string:\"a escape:\\\" string:b\" punctuation:; comment:// done");

        // The line comment ends with its line.
        Assert.Equal(0, state.Depth);
        CheckRuns(lang, "  #include <x>", ref state, "preprocessor:#include <x>");

        // Not first on its line.
        CheckRuns(lang, "a # b", ref state, "text:a text:# text:b");
        CheckRuns(lang, "x2 = élan", ref state, "text:x2 operator:= text:élan");
    }

    [Fact]
    public void ABlockCommentCarriesToTheNextLinesTheStateSayingSo()
    {
        CodeLanguage lang = CLike();
        CodeLexState state = default;
        CheckRuns(
            lang,
            "int a; /* start",
            ref state,
            "type:int text:a punctuation:; comment:/* start");
        Assert.Equal(1, state.Depth);
        CodeLexState inside = state;
        CheckRuns(lang, "still", ref state, "comment:still");
        Assert.Equal(inside, state);
        CheckRuns(lang, "end */ if", ref state, "comment:end */ keyword:if");
        Assert.Equal(0, state.Depth);
    }

    [Fact]
    public void ALongBracketClosesAtItsOwnLevel()
    {
        CodeLanguage lang = new CodeLanguage();
        CodeContext root = Context("code", CodeToken.Text);
        root.Rules.Add(Rule(CodeMatch.LongOpen, "[", CodeToken.String, "long"));
        root.Rules.Add(Rule(CodeMatch.Identifier, string.Empty, CodeToken.Text));
        lang.Contexts.Add(root);
        CodeContext longString = Context("long", CodeToken.String);
        longString.Rules.Add(
            Rule(CodeMatch.LongClose, "]", CodeToken.String, string.Empty, 1));
        lang.Contexts.Add(longString);
        lang.Prepare();
        CodeLexState state = default;
        CheckRuns(lang, "x [==[ a ]=] b", ref state, "text:x string:[==[ a ]=] b");
        Assert.Equal(1, state.Depth);
        Assert.Equal(2, state.Level);
        CheckRuns(lang, "c ]==] y", ref state, "string:c ]==] text:y");
        Assert.Equal(0, state.Depth);
    }

    [Fact]
    public void ADefinitionWrittenByTheEnginesXmlAndReadBackTokenizesAlike()
    {
        CodeLanguage lang = CLike();
        MemoryStream buffer = new MemoryStream();
        SerializerContext writing = XmlSerializerFactory()(buffer, SerializeMode.Write);
        ((ISerializable)lang).Serialize(writing.Serializer);
        Assert.True(writing.Serializer.Status.IsOk);
        writing.Flush(buffer);
        byte[] text = buffer.Bytes.ToArray();

        MemoryStream back = new MemoryStream();
        _ = back.Write(text);
        _ = back.Seek(0, System.IO.SeekOrigin.Begin);
        SerializerContext reading = XmlSerializerFactory()(back, SerializeMode.Read);
        CodeLanguage read = new CodeLanguage();
        ((ISerializable)read).Serialize(reading.Serializer);
        Assert.True(reading.Serializer.Status.IsOk);
        Assert.Equal("clike", read.Id);
        Assert.Equal(lang.Contexts.Count, read.Contexts.Count);
        CodeLexState a = default;
        CodeLexState b = default;
        const string line = "float y = 1; /* c */ \"s\\n\"";
        Assert.Equal(Runs(lang, line, ref b), Runs(read, line, ref a));
        Assert.Equal(b, a);
    }

    [Fact]
    public void TheEditorKeepsEachLinesTokensTokenizingAgainOnlyWhatChangedOrWhatAChangeReaches()
    {
        CodeLanguage lang = CLike();
        CodeEditor editor = new CodeEditor();
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < 50; i++)
        {
            _ = text.Append("int a = 1;\n");
        }

        editor.SetText(text.ToString());
        editor.SetLanguage(lang);
        Assert.True(editor.TokensOf(10).Length > 0);
        Assert.Equal(CodeToken.Type, editor.TokensOf(10)[0].Token);
        ulong first = editor.TokenizedCount;

        // Lines 0 to 10, as far as asked.
        Assert.Equal(11UL, first);

        // An edit that leaves the state as it was: that line alone.
        _ = editor.Document!.Replace(
            new CodeRange(At(3, 8), At(3, 9)), "2");
        _ = editor.TokensOf(10);
        Assert.Equal(first + 1, editor.TokenizedCount);

        // Opening a block comment: the lines after it, as they are asked for, change their tokens.
        _ = editor.Document.Insert(At(5, 0), "/*");
        Assert.Equal(CodeToken.Comment, editor.TokensOf(8)[0].Token);

        // 5 to 8.
        Assert.Equal(first + 1 + 4, editor.TokenizedCount);

        // Closing it: back as they were.
        _ = editor.Document.Insert(At(5, 2), "*/");
        Assert.Equal(CodeToken.Type, editor.TokensOf(8)[0].Token);
    }

    [Fact]
    public void TheSandboxsDefinitionsReadEachTokenizingItsLanguage()
    {
        CodeLanguage angel = new CodeLanguage();
        CodeLanguage luau = new CodeLanguage();
        CodeLanguage hlsl = new CodeLanguage();
        CodeLanguage markup = new CodeLanguage();
        CodeLanguage css = new CodeLanguage();
        Assert.True(LoadSandboxLanguage("angelscript", angel));
        Assert.True(LoadSandboxLanguage("luau", luau));
        Assert.True(LoadSandboxLanguage("hlsl", hlsl));
        Assert.True(LoadSandboxLanguage("xml", markup));
        Assert.True(LoadSandboxLanguage("css", css));
        Assert.Equal("AngelScript", angel.Name);
        Assert.Equal(2, luau.Extensions.Count);

        CodeLexState state = default;
        CheckRuns(
            angel,
            "int x = 3; // set",
            ref state,
            "type:int text:x operator:= number:3 punctuation:; comment:// set");
        CheckRuns(
            angel,
            "string s = \"a\\\"b\";",
            ref state,
            "type:string text:s operator:= string:\"a escape:\\\" string:b\" punctuation:;");
        CheckRuns(angel, "x = \"\"\"long", ref state, "text:x operator:= string:\"\"\"long");

        // A triple-quoted string goes on.
        Assert.Equal(1, state.Depth);
        CheckRuns(angel, "text\"\"\" + y", ref state, "string:text\"\"\" operator:+ text:y");

        state = default;
        CheckRuns(
            luau,
            "local t = {} -- note",
            ref state,
            "keyword:local text:t operator:= punctuation:{} comment:-- note");
        CheckRuns(luau, "--[[ a long", ref state, "comment:--[[ a long");
        Assert.Equal(1, state.Depth);
        CheckRuns(
            luau,
            "comment ]] print(1)",
            ref state,
            "comment:comment ]] builtin:print punctuation:( number:1 punctuation:)");
        CheckRuns(
            luau,
            "s = a .. [==[x]==]",
            ref state,
            "text:s operator:= text:a operator:.. string:[==[x]==]");

        state = default;
        CheckRuns(
            hlsl,
            "float4 main(float2 uv : TEXCOORD0) : SV_Target",
            ref state,
            "type:float4 text:main punctuation:( type:float2 text:uv punctuation:: "
                + "text:TEXCOORD0 punctuation:) punctuation:: builtin:SV_Target");
        CheckRuns(
            hlsl,
            "#include \"common.hlsl\"",
            ref state,
            "preprocessor:#include \"common.hlsl\"");
        CheckRuns(
            hlsl,
            "properties { Color tint; }",
            ref state,
            "keyword:properties punctuation:{ type:Color text:tint punctuation:; punctuation:}");

        state = default;
        CheckRuns(
            markup,
            "<Button id=\"go\" text='Go'/> <!-- c -->",
            ref state,
            "punctuation:< tag:Button attribute:id punctuation:= string:\"go\" attribute:text "
                + "punctuation:= string:'Go' punctuation:/> comment:<!-- c -->");
        CheckRuns(
            markup,
            "</Panel>&amp;",
            ref state,
            "punctuation:</ tag:Panel punctuation:> escape:&amp;");

        state = default;
        CheckRuns(
            css,
            ".btn:hover { color: #ff8000; width: 12px !important; }",
            ref state,
            "punctuation:. selector:btn punctuation:: selector:hover punctuation:{ "
                + "property:color punctuation:: constant:#ff8000 punctuation:; property:width "
                + "punctuation:: number:12px keyword:!important punctuation:; punctuation:}");
        Assert.Equal(0, state.Depth);
        CheckRuns(
            css,
            "toast { background: var(--toast-background, #222); }",
            ref state,
            "selector:toast punctuation:{ property:background punctuation:: builtin:var "
                + "punctuation:( text:--toast-background punctuation:, constant:#222 "
                + "punctuation:); punctuation:}");

        // The dialogue plugin's format: statements' words, a line's speaker and text, an answer, a
        // comment.
        CodeLanguage talk = new CodeLanguage();
        Assert.True(LoadSandboxLanguage("dialogue", talk));
        state = default;
        CheckRuns(
            talk,
            "conversation gate in village",
            ref state,
            "keyword:conversation text:gate keyword:in text:village");
        CheckRuns(
            talk,
            "@ keeper worried: Who goes there?",
            ref state,
            "punctuation:@ type: keeper worried punctuation:: string: Who goes there?");

        // The line's end leaves the text.
        Assert.Equal(0, state.Depth);
        CheckRuns(talk, "> A friend.", ref state, "punctuation:> string: A friend.");
        CheckRuns(talk, "wait 1.5 # a pause", ref state, "keyword:wait number:1.5 comment:# a pause");
        Assert.Equal(0, state.Depth);
    }
}
