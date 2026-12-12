using System.Collections.Generic;
using System.Text;
using Diligent.Core.IO;
using Diligent.GUI;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.App.Tests;

/// The editor's own markup, read from the repository's Data as the window reads it.
///
/// The Beef's PagesBed held this; it is its own file here because a dozen suites want it and
/// none of them wants the pages' bed.
internal static class MarkupFixtures
{
    /// The markup at `relative` under the data root, with every element the editor's window
    /// registers; null when it does not load.
    internal static Node? LoadMarkup(string relative)
    {
        string data = TestPaths.DataRoot();
        Assert.NotEqual(string.Empty, data);

        List<byte> bytes = [];
        if (FileSystem.ReadFile(CorePath.Join(data, relative), bytes).IsError)
        {
            return null;
        }

        ElementTypes.RegisterGuiElements();
        Toolkit.RegisterToolkitElements();
        MarkupLoader loader = new MarkupLoader(ElementSet.All());
        return loader.LoadFromString(Encoding.UTF8.GetString([.. bytes]));
    }
}
