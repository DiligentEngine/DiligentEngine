using System.Collections.Generic;
using System.Text;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Xunit;

namespace Diligent.Editor.App.Tests;

/// A file that is no asset as plain text: it shows what the file holds; an edit marks the page
/// unsaved and Save writes it; Discard Changes reads it again; a line shown moves the cursor
/// there; a file that does not read is read-only and never written.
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
}
