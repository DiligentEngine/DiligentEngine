using System;
using System.Collections.Generic;
using System.Text;
using Diligent.GUI;
using Xunit;

namespace Diligent.GUI.CodeTests;

/// The language builders and run checks the language and unit suites share. They sit here rather
/// than on a test class because xUnit refuses public methods there that are not cases.
internal static class LanguageFixtures
{
    public static CodeRule Rule(CodeMatch match, string text, CodeToken token,
        string enter = "", byte leave = 0) =>
        new CodeRule
        {
            Match = match,
            Text = text,
            Token = token,
            Enter = enter,
            Leave = leave,
        };

    public static CodeContext Context(string name, CodeToken token) =>
        new CodeContext
        {
            Name = name,
            Token = token,
        };

    /// A small C-like language: comments, strings with escapes, `#` lines, keywords and types.
    public static CodeLanguage CLike()
    {
        CodeLanguage lang = new CodeLanguage
        {
            Id = "clike",
        };

        lang.Words.Add(new CodeWords(CodeToken.Keyword, "if else return for"));
        lang.Words.Add(new CodeWords(CodeToken.Type, "int float"));
        CodeContext root = Context("code", CodeToken.Text);
        CodeRule pound = Rule(CodeMatch.Literal, "#", CodeToken.Preprocessor, "directive");
        pound.LineStart = true;
        root.Rules.Add(pound);
        root.Rules.Add(Rule(CodeMatch.Literal, "//", CodeToken.Comment, "line-comment"));
        root.Rules.Add(Rule(CodeMatch.Literal, "/*", CodeToken.Comment, "block-comment"));
        root.Rules.Add(Rule(CodeMatch.Literal, "\"", CodeToken.String, "string"));
        root.Rules.Add(Rule(CodeMatch.Identifier, string.Empty, CodeToken.Text));
        root.Rules.Add(Rule(CodeMatch.Number, string.Empty, CodeToken.Number));
        root.Rules.Add(Rule(CodeMatch.AnyOf, "+-*/=<>!&|", CodeToken.Operator));
        root.Rules.Add(Rule(CodeMatch.AnyOf, "(){}[];,.", CodeToken.Punctuation));
        lang.Contexts.Add(root);
        CodeContext line = Context("line-comment", CodeToken.Comment);
        line.EndsAtLineEnd = true;
        lang.Contexts.Add(line);
        CodeContext block = Context("block-comment", CodeToken.Comment);
        block.Rules.Add(Rule(CodeMatch.Literal, "*/", CodeToken.Comment, string.Empty, 1));
        lang.Contexts.Add(block);
        CodeContext text = Context("string", CodeToken.String);
        text.Escape = "\\";
        text.EndsAtLineEnd = true;
        text.Rules.Add(Rule(CodeMatch.Literal, "\"", CodeToken.String, string.Empty, 1));
        lang.Contexts.Add(text);
        CodeContext directive = Context("directive", CodeToken.Preprocessor);
        directive.EndsAtLineEnd = true;
        lang.Contexts.Add(directive);
        lang.Prepare();
        return lang;
    }

    /// "token:text" for each run, space-separated: what a line tokenized to.
    public static string Runs(CodeLanguage lang, string line, ref CodeLexState state)
    {
        List<CodeSpan> spans = [];
        lang.Tokenize(line, ref state, spans);
        StringBuilder outText = new StringBuilder();
        void Add(string token, ReadOnlySpan<char> text)
        {
            if (outText.Length != 0)
            {
                _ = outText.Append(' ');
            }

            _ = outText.Append(token).Append(':').Append(text);
        }

        foreach (CodeSpan span in spans)
        {
            ReadOnlySpan<char> text = line.AsSpan(
                (int)span.Start, (int)span.End - (int)span.Start);
            if (span.Token != CodeToken.Text)
            {
                Add(Coding.CodeTokenName(span.Token), text);
                continue;
            }

            // Plain text's runs join (the spaces between names too): each word apart here.
            int at = 0;
            while (at < text.Length)
            {
                while ((at < text.Length) && (text[at] == ' '))
                {
                    at++;
                }

                int end = at;
                while ((end < text.Length) && (text[end] != ' '))
                {
                    end++;
                }

                if (end > at)
                {
                    Add("text", text[at..end]);
                }

                at = end;
            }
        }

        return outText.ToString();
    }

    /// Asserts `line` tokenizes from `state` to `expected`, saying what it gave when it does not.
    public static void CheckRuns(CodeLanguage lang, string line, ref CodeLexState state,
        string expected)
    {
        string runs = Runs(lang, line, ref state);
        Assert.True(
            string.Equals(runs, expected, StringComparison.Ordinal), $"the runs: {runs}");
    }
}
