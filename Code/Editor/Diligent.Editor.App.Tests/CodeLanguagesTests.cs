using System.Collections.Generic;
using System.Text;
using Diligent.Core.IO;
using Diligent.GUI;
using Diligent.Runtime;
using Xunit;

namespace Diligent.Editor.App.Tests;

/// The code languages: each of the shared definitions (Editor/Code, under the data root or in a
/// script plugin's package) read by its id the first time it is asked for and kept, one with no
/// file none (and not read again).
public class CodeLanguagesTests
{
    [Fact]
    public void EachSharedDefinitionReadByItsIdOnceAnUnknownOneNone()
    {
        string data = TestPaths.DataRoot();
        Assert.NotEqual(string.Empty, data);

        int reads = 0;
        CodeLanguages languages = new CodeLanguages((string path, out string outText) =>
        {
            reads++;

            // In Data/, or in a script plugin's package, as the editor's data mount reads it.
            string file = PluginPackages.FindSourceDataFile(
                System.IO.Path.GetDirectoryName(data) ?? string.Empty, path);
            outText = string.Empty;
            return (file.Length != 0) && ReadText(file, out outText);
        });

        // The definitions the data tree holds, the dropped script languages among them: a
        // language is a data file, and nothing in the editor lists them.
        foreach (string id in new[] { "angelscript", "luau", "hlsl", "xml", "css" })
        {
            CodeLanguage? language = languages.Find(id);
            Assert.NotNull(language);
            Assert.NotEmpty(language.Contexts);
            Assert.Same(language, languages.Find(id));
        }

        Assert.Equal(5, reads);
        Assert.Null(languages.Find("cobol"));
        Assert.Null(languages.Find("cobol"));
        Assert.Equal(6, reads);
        Assert.Null(languages.Find(string.Empty));
    }

    private static bool ReadText(string path, out string outText)
    {
        List<byte> bytes = [];
        if (FileSystem.ReadFile(path, bytes).IsError)
        {
            outText = string.Empty;
            return false;
        }

        outText = Encoding.UTF8.GetString([.. bytes]);
        return true;
    }
}
