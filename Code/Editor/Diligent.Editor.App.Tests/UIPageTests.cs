using System.Diagnostics.CodeAnalysis;
using Diligent.Core;
using Diligent.GUI;
using Xunit;

namespace Diligent.Editor.App.Tests;

/// UIEditorPage: a page's content is a GUI node the shell docks, the same node each time it is
/// asked; its frame hooks do nothing unless the page has work of its own.
public class UIPageTests
{
    [Fact]
    public void ItsContentIsAGuiNodeTheSameEachTimeTheDockAsks()
    {
        NotePage page = new NotePage();
        Node first = page.Content;
        Assert.NotNull(first);
        Assert.Same(first, page.Content);

        // Nothing of its own to release. The Beef released a reference here; the tree owns its
        // nodes in the port, so closing a page with no resources of its own does nothing.
        page.OnClose();
    }

    [SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
        Justification = "A page hands its content to the dock, which owns the node from then "
            + "on, as every page in the editor does; the Beef released a reference here.")]
    private sealed class NotePage : UIEditorPage
    {
        private readonly Panel m_content = new Panel();

        public override string Title => "Notes";

        public override Node Content => m_content;

        public override Result Save() => Result.Ok;
    }
}
