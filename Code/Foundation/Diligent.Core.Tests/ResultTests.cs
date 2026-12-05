using System;
using Diligent.Core;
using Xunit;

namespace Diligent.Core.Tests;

/// Result: the type that carries Beef's Result&lt;T&gt; over, since C# has none. It has no
/// counterpart in either source tree, so it has tests of its own rather than translated ones.
public class ResultTests
{
    [Fact]
    public void AStatusIsEitherOkOrAReason()
    {
        Result ok = Result.Ok;
        Assert.True(ok.IsOk);
        Assert.False(ok.IsError);
        Assert.False(ok.TryGetError(out _));

        Result failed = Result.Fail(ErrorCode.NotFound);
        Assert.False(failed.IsOk);
        Assert.True(failed.TryGetError(out ErrorCode error));
        Assert.Equal(ErrorCode.NotFound, error);
    }

    /// The conversion is what lets a method body say `return ErrorCode.NotFound;`, which is the
    /// nearest C# gets to what the Beef wrote.
    [Fact]
    public void AnErrorCodeConvertsToAFailedResult()
    {
        Result status = ErrorCode.OutOfMemory;
        Assert.True(status.IsError);
        Assert.Equal(ErrorCode.OutOfMemory, status.Error);

        Result<int> value = ErrorCode.Cancelled;
        Assert.True(value.IsError);
        Assert.Equal(ErrorCode.Cancelled, value.Error);
    }

    [Fact]
    public void AValueConvertsToAnOkResult()
    {
        Result<int> result = 7;

        Assert.True(result.IsOk);
        Assert.Equal(7, result.Value);
        Assert.True(result.TryGetValue(out int value));
        Assert.Equal(7, value);
    }

    /// Reading the value of a failed Result is a defect in the caller, not a condition to handle,
    /// so it throws rather than handing back a default that would travel.
    [Fact]
    public void ReadingTheValueOfAFailedResultThrows()
    {
        Result<string> failed = ErrorCode.Unavailable;

        Assert.Throws<InvalidOperationException>(() => failed.Value);
        Assert.False(failed.TryGetValue(out _));
        Assert.Equal("fallback", failed.ValueOr("fallback"));
    }

    [Fact]
    public void ADefaultResultIsAFailureWithNoReasonGiven()
    {
        // The Beef's bare Result<void> gave no reason, and that is what Unknown stands in for. A
        // default constructed Result must therefore not read as success.
        Assert.False(default(Result).IsOk);
        Assert.Equal(ErrorCode.Unknown, default(Result).Error);
        Assert.False(default(Result<int>).IsOk);
    }

    [Fact]
    public void AStatusDropsTheValueButKeepsTheReason()
    {
        Assert.True(Result<int>.Ok(3).AsStatus().IsOk);
        Assert.Equal(ErrorCode.OutOfRange, Result<int>.Fail(ErrorCode.OutOfRange).AsStatus().Error);
    }
}
