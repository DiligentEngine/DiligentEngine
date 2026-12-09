using Xunit;

namespace Diligent.GUI.Tests;

/// Thickness: a box's padding, margins and borders, per side.
public class ThicknessTests
{
    [Fact]
    public void DefaultsAndConstructors()
    {
        Assert.True(new Thickness().IsZero);

        Thickness all = new Thickness(4.0f);
        Assert.Equal(4.0f, all.Left);
        Assert.Equal(4.0f, all.Bottom);
        Assert.Equal(8.0f, all.TotalHorizontal);
        Assert.Equal(8.0f, all.TotalVertical);

        Thickness hv = new Thickness(2.0f, 6.0f);
        Assert.Equal(2.0f, hv.Left);
        Assert.Equal(2.0f, hv.Right);
        Assert.Equal(6.0f, hv.Top);
        Assert.Equal(6.0f, hv.Bottom);

        Thickness each = new Thickness(1.0f, 2.0f, 3.0f, 4.0f);
        Assert.Equal(1.0f, each.Left);
        Assert.Equal(2.0f, each.Top);
        Assert.Equal(3.0f, each.Right);
        Assert.Equal(4.0f, each.Bottom);
        Assert.False(each.IsZero);
        Assert.Equal(new Thickness(1.0f, 2.0f, 3.0f, 4.0f), each);
    }
}
