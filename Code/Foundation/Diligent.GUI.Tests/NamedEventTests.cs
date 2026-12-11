using Xunit;

namespace Diligent.GUI.Tests;

/// Named events: an event a library names for itself (a gamekit screen's `screenenter`), sent to a
/// node with a detail, heard by name and by no other.
///
/// THE ONE CASE OF THE BEEF SUITE.
public class NamedEventTests
{
    [Fact]
    public void NamedEventsAreHeardByTheirNameOnlyWithTheirDetailATokenRemovesTheListener()
    {
        UIWidget node = new UIWidget();
        string heard = string.Empty;
        int others = 0;
        uint token = node.AddNamedListener(
            "screenenter", e => heard = ((NamedEvent)e).Detail);

        _ = node.AddNamedListener("screenleave", e => others++);
        node.SendNamedEvent("screenenter", "title");
        Assert.Equal("title", heard);
        Assert.Equal(0, others);
        Assert.True(node.RemoveEventListener(token));
        node.SendNamedEvent("screenenter", "again");
        Assert.Equal("title", heard);
    }
}
