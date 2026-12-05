using Diligent.Core;
using Xunit;

namespace Diligent.Core.Tests;

/// Base's ordering helpers. The Beef had no tests of its own for these; they are here because
/// the C# versions are constrained differently, on the comparison operators rather than on
/// Beef's operator constraints, and that constraint is the thing worth pinning.
public class BaseTests
{
    [Fact]
    public void MinAndMaxOrderAnyComparableValue()
    {
        Assert.Equal(2, Base.Min(2, 5));
        Assert.Equal(5, Base.Max(2, 5));
        Assert.Equal(-1.5f, Base.Min(-1.5f, 0.0f));
        Assert.Equal(7UL, Base.Max(1UL, 7UL));
    }

    [Fact]
    public void ClampHoldsAValueInsideItsBounds()
    {
        Assert.Equal(0, Base.Clamp(-4, 0, 10));
        Assert.Equal(10, Base.Clamp(14, 0, 10));
        Assert.Equal(4, Base.Clamp(4, 0, 10));
    }
}
