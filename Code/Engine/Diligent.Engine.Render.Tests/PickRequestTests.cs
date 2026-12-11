using Diligent.Render;
using Diligent.RHI.Null;
using Xunit;

namespace Diligent.Engine.Render.Tests;

/// The subsystem's pick API: requests key on the viewport, a null key is refused up front,
/// and a closing viewport cancels its requests.
public sealed class PickRequestTests
{
    [Fact]
    public void RequestPickKeysOnTheViewportAndCancels()
    {
        using NullDevice device = new NullDevice();
        using RenderSubsystem subsystem = new RenderSubsystem(device, 2, null);

        // An OBJECT where the Beef took the address of a local: the key is an identity.
        object viewportKey = new object();

        // No key means no view could ever answer: refused up front, never pending.
        Assert.Equal(PickSystem.InvalidRequest, subsystem.RequestPick(null, 5, 5));
        Assert.False(subsystem.IsPickPending(PickSystem.InvalidRequest));

        uint id = subsystem.RequestPick(viewportKey, 5, 5);
        Assert.NotEqual(PickSystem.InvalidRequest, id);
        Assert.True(subsystem.IsPickPending(id));
        PickResult result = new PickResult();

        // Nothing rendered yet.
        Assert.False(subsystem.TryTakePickResult(id, result));

        // Distinct requests get distinct ids; a rect request is accepted as is, clamped at
        // render.
        uint rect = subsystem.RequestPick(viewportKey, -3, -3, 40, 40);
        Assert.NotEqual(id, rect);
        Assert.True(subsystem.IsPickPending(rect));

        // The viewport goes away: its requests vanish, never answered, never pending.
        subsystem.CancelPicks(viewportKey);
        Assert.False(subsystem.IsPickPending(id));
        Assert.False(subsystem.IsPickPending(rect));
        Assert.False(subsystem.TryTakePickResult(id, result));
    }
}
