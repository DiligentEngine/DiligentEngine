using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.GUI;
using Diligent.Editor.Core;
using Xunit;

namespace Diligent.Editor.App.Tests;

/// A file that is no asset as plain text: it shows what the file holds; an edit marks the page
/// unsaved and Save writes it; Discard Changes reads it again; a line shown moves the cursor
/// there; a file that does not read is read-only and never written; under the editor's sheet its
/// editor fills the page.
public class TextFilePageTests
{
    [Fact]
    public void ShowsTheFileSavesAnEditReadsItAgainShowsALine()
    {
        const string File = "scratch_text_file_page.csproj";
        Assert.True(FileSystem.WriteFile(File,
            Encoding.UTF8.GetBytes("<Project>\n  <PropertyGroup/>\n</Project>\n")).IsOk);
        try
        {
            TextFilePage page = new TextFilePage(File);
            Assert.Equal(File, page.Title);

            // It publishes the line service.
            ICodePage shown = page;
            Assert.NotNull(shown);
            Assert.NotNull(page.Code);
            Assert.Equal("<Project>\n  <PropertyGroup/>\n</Project>\n", page.Code.GetText());
            Assert.False(page.Code.IsReadOnly);
            Assert.False(page.IsDirty);

            page.ShowLine(2, 3);
            Assert.Single(page.Code.Selections);
            Assert.Equal(1u, page.Code.Selections[0].Head.Line);
            Assert.Equal(2u, page.Code.Selections[0].Head.Column);

            page.Code.Type("x");
            Assert.True(page.IsDirty);
            Assert.True(page.Save().IsOk);
            Assert.False(page.IsDirty);
            Assert.Equal(page.Code.GetText(), ReadText(File));
            Assert.Contains("  x<PropertyGroup/>", ReadText(File), System.StringComparison.Ordinal);

            page.Code.Type("y");
            Assert.True(page.DiscardChanges());
            Assert.False(page.IsDirty);
            Assert.Equal(ReadText(File), page.Code.GetText());

            // Reading the file again is no edit.
            Assert.True(page.ReloadFromSource());
            Assert.False(page.IsDirty);

            page.OnClose();
        }
        finally
        {
            _ = FileSystem.DeleteFile(File);
        }
    }

    [Fact]
    public void AFileThatDoesNotReadIsReadOnlyAndNotWritten()
    {
        const string File = "scratch_text_file_page_missing.luaurc";
        _ = FileSystem.DeleteFile(File);

        TextFilePage page = new TextFilePage(File);
        Assert.True(page.Code.IsReadOnly);
        Assert.Equal(string.Empty, page.Code.GetText());
        Assert.True(page.Save().IsError);
        Assert.False(FileSystem.FileExists(File));

        page.OnClose();
    }

    private static string ReadText(string path)
    {
        List<byte> bytes = [];
        return FileSystem.ReadFile(path, bytes).IsOk
            ? Encoding.UTF8.GetString([.. bytes])
            : string.Empty;
    }

    /// The page's code editor is the page's only child and has no height of its own (it scrolls
    /// what it holds), so the sheet grows it to the page: without that it lays out a few pixels
    /// tall and the page shows nothing but a sliver of its scroll bar.
    [Fact]
    public void UnderTheEditorsSheetItsCodeEditorFillsThePage()
    {
        const string File = "scratch_text_file_page_layout.csproj";
        Assert.True(FileSystem.WriteFile(File, Encoding.UTF8.GetBytes("<Project>\n  <PropertyGroup/>\n</Project>\n")).IsOk);
        try
        {
            string data = TestPaths.DataRoot();
            Assert.False(string.IsNullOrEmpty(data));
            TextFilePage page = new TextFilePage(File);
            SceneRoot root = new SceneRoot(new GUIContext()) { Size = new Float2(800.0f, 400.0f) };
            root.AddChild(page.Content);
            StringBuilder css = new StringBuilder();
            foreach (string name in new[] { "Editor/editor.css", "Editor/density-default.css" })
            {
                string text = ReadText(Diligent.Core.IO.Path.Join(data, name));
                Assert.False(string.IsNullOrEmpty(text));
                css.Append(text).Append('\n');
            }
            StyleSheet sheet = new StyleSheet();
            CSSParser.Parse(css.ToString(), sheet);
            new StyleManager(sheet).ApplyTree(root);
            _ = root.UpdateLayout();
            Assert.Equal(400.0f, page.Content.Size.Y, 0.5f);
            Assert.Equal(page.Content.Size.Y, page.Code.Size.Y, 0.5f);
            page.OnClose();
        }
        finally
        {
            _ = FileSystem.DeleteFile(File);
        }
    }
}
